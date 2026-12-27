using System.Collections.Concurrent;
using System.IO.Compression;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;
using JediEdit.Rendering;
using JediEdit.Services;
using JediEdit.Services.Preview;

namespace JediEdit.Tests;

/// <summary>Rules that must hold for any set of game files, however they are written. These scans run over
/// whatever <see cref="Corpus"/> finds and are skipped when there is nothing to scan. Expectations
/// about particular content belong in fixture tests.</summary>
public sealed class CorpusScanTests
{
    /// <summary>Formats that use the shared grammar. Excludes .menu, a script language, and code.</summary>
    private static readonly string[] TextExtensions =
    [
        ".mbch", ".mbtc", ".npc", ".veh", ".sab", ".jkb", ".scl", ".team", ".siege", ".wpn", ".itm",
        ".vwp", ".efx", ".shader", ".mtr", ".dat", ".txt", ".cfg", ".ent"
    ];

    private static readonly string[] FormExtensions =
        [".mbch", ".mbtc", ".npc", ".veh", ".sab", ".jkb", ".scl", ".team", ".siege", ".vwp", ".wpn", ".itm", ".efx"];

    /// <summary>Loose files that have a form, by format. The base game ships one items.dat and one
    /// weapons.dat, so those also come from archives and are grouped by file name.</summary>
    private static IEnumerable<IGrouping<string, (string Name, byte[] Bytes)>> FormFiles(TemplateService templates) =>
        Corpus.ReadLoose(FormExtensions).Concat(Corpus.Read(".dat").Where(f => templates.FindForFile(f.Name) != null))
            .GroupBy(f => (Path.GetExtension(f.Name) is var e && e.Equals(".dat", StringComparison.OrdinalIgnoreCase)
                ? Path.GetFileName(f.Name) : e).ToLowerInvariant());

    [CorpusFact]
    public void TextFiles_RoundTripByteIdentical() => Check(Corpus.Read(TextExtensions), (name, bytes) =>
    {
        var detected = EncodingDetector.Detect(bytes);
        string text = detected.Encoding.GetString(bytes, detected.BomLength, bytes.Length - detected.BomLength);
        if (FaParser.Parse(text).Serialize() != text) return "text changed";
        var file = new GameFile(bytes, name, null, null, 0);
        if (file.ParseText(file.CurrentText).Serialize() != file.CurrentText) return "document changed";
        return file.ToBytes().AsSpan().SequenceEqual(bytes) ? null : "bytes changed";
    });

    [CorpusFact]
    public void EditableFiles_OpenAndCommitWithoutChanges()
    {
        const int perFormat = 60, perFile = 12;
        var templates = TestApp.Templates();
        static IEnumerable<T> Sample<T>(IReadOnlyCollection<T> all, int count) =>
            all.Where((_, i) => i % Math.Max(1, all.Count / count) == 0);
        var sample = FormFiles(templates).SelectMany(format => Sample(format.ToList(), perFormat));
        Check(sample, (name, bytes) =>
        {
            var profile = new GameProfile(new ProfileSettings { Name = "t" });
            var file = new GameFile(bytes, Path.GetFileName(name), null, name, 0);
            profile.AddFile(file);
            var template = templates.FindForFile(file.EntryPath)!;
            var entries = profile.BuildEntries(templates).ToList();
            if (entries.Count == 0 && file.Document.Tokens.OfType<FaBlockToken>().Any(b => b.Key.Length > 0))
                return "blocks have no entries";
            foreach (var entry in Sample(entries, perFile))
            {
                new ViewModels.EntryFormViewModel(file, template, templates.Enums, profile.Assets, () => { },
                    targetBlock: entry.ResolveBlock(), blockPath: entry.BlockPath, blockIndex: entry.BlockIndex).Commit();
            }

            return !file.HasPendingEdits && file.ToBytes().AsSpan().SequenceEqual(bytes) ? null : "clean commit changed the file";
        }, parallel: false);
    }

    /// <summary>Real files contain mistakes, so any one of them may fail. When many files of a format
    /// fail, a template or a rule is rejecting content that the game accepts. Each block of a .dat
    /// file counts as a file, because there are few of those files.</summary>
    [CorpusFact]
    public void MostFiles_HaveNoErrors()
    {
        const int enoughFiles = 20;
        const double maxWithErrors = .5, maxWithLoadErrors = .1;
        var templates = TestApp.Templates();
        var problems = new List<string>();
        foreach (var format in FormFiles(templates))
        {
            var enums = ShippedKeysTests.EnumsFor(templates, format.Key);
            var template = templates.FindForFile(format.First().Name)!;
            bool perBlock = !format.Key.StartsWith('.');
            var errors = new List<string>();
            var loadErrors = new List<string>();
            int count = 0;
            foreach (var (name, document) in format.SelectMany(f =>
                     {
                         var whole = new GameFile(f.Bytes, f.Name, null, f.Name, 0).Document;
                         return perBlock
                             ? whole.Tokens.OfType<FaBlockToken>().Select(b => (f.Name, FaParser.Parse(FaSerializer.Serialize([b]))))
                             : [(f.Name, whole)];
                     }))
            {
                count++;
                if (FileDiagnosticsService.Scan(document, template, enums)
                        .FirstOrDefault(i => i.Severity == DiagnosticSeverity.Error) is { } issue)
                    errors.Add($"{name}: {issue.Location}: {issue.Message}");
                if (LoadErrorCheck.Find(document, template) is { Count: > 0 } found)
                    loadErrors.Add($"{name}: {found[0].Field}: {found[0].Message}");
            }

            void Limit(string kind, List<string> found, double share)
            {
                if (count >= enoughFiles && found.Count > count * share)
                    problems.Add($"{format.Key}: {found.Count} of {count} {(perBlock ? "blocks" : "files")} have {kind}, such as\n  " +
                        string.Join("\n  ", found.Take(3)));
            }

            Limit("errors", errors, maxWithErrors);
            Limit("load errors", loadErrors, maxWithLoadErrors);
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [CorpusFact]
    public void Models_DecodeOrAreRejectedCleanly()
    {
        const int perArchive = 40;
        var models = Corpus.ReadLoose(".md3", ".glm")
            .Concat(Corpus.Archives.SelectMany(a => Corpus.ReadArchive(a, ".md3", ".glm").Take(perArchive)));
        Check(models, (name, bytes) =>
        {
            try
            {
                if (name.EndsWith(".glm", StringComparison.OrdinalIgnoreCase)) GlmReader.Read(bytes);
                else Assert.All(Md3Reader.Read(bytes) is var model ? model.Surfaces : default,
                    s => Assert.Equal(model.Frames.Length, s.Frames.Length));
            }
            catch (InvalidDataException)
            {
            }
            return null;
        });
    }

    [CorpusFact]
    public void Effects_PlayToAnEmptyScene() => Check(Corpus.Read(".efx"), (name, bytes) =>
    {
        var effect = EffectReader.Read(new GameFile(bytes, name, null, null, 0).Document);
        var simulator = new EffectSimulator(effect);
        simulator.Seek(simulator.Duration);
        return simulator.Duration < EffectSimulator.MaxDuration && (simulator.Live.Length > 0 || simulator.PendingCount > 0)
            ? "copies left at the end" : null;
    });

    [CorpusFact]
    public void Effects_SampleToFiniteValues() => Check(Corpus.Read(".efx"), (name, bytes) =>
    {
        var effect = EffectReader.Read(new GameFile(bytes, name, null, null, 0).Document);
        var simulator = new EffectSimulator(effect);
        for (int i = 0; i <= 10; i++)
        {
            double time = simulator.Duration.TotalMilliseconds * i / 10;
            simulator.Seek(TimeSpan.FromMilliseconds(time));
            foreach (var copy in simulator.Live)
            {
                var s = EffectMotion.Sample(effect.Primitives[copy.Primitive], copy, time);
                float sum = s.Position.LengthSquared() + s.End.LengthSquared() + s.Normal.LengthSquared() +
                    s.Size + s.Rotation + s.Color.LengthSquared() + s.Alpha;
                if (!float.IsFinite(sum)) return $"{effect.Primitives[copy.Primitive].Label} is not finite at {time} ms";
            }
        }
        return float.IsFinite(EffectView.Find(effect).Center.LengthSquared()) ? null : "view is not finite";
    });

    /// <summary>With the effects they start and a floor, for a part of the effects that start others.</summary>
    [CorpusFact]
    public void Effects_StartOthersWithinTheLimits()
    {
        var errors = new List<string>();
        foreach (string archive in Corpus.Archives)
        {
            var profile = new GameProfile(new ProfileSettings { Name = "t" });
            foreach (var (name, bytes) in Corpus.ReadArchive(archive, ".efx"))
                profile.AddFile(new GameFile(bytes, name[(name.IndexOf('/') + 1)..], archive, null, 0));
            var starting = profile.Files.Where(f => EffectReader.Read(f.Document).Primitives.Any(p => !p.Starts.IsEmpty)).ToList();
            // Loading reads the shared documents, so only playing runs at the same time.
            var effects = starting.Where((_, i) => i % Math.Max(1, starting.Count / 60) == 0)
                .Select(f => EffectLoader.Load(profile, f)).ToList();
            Parallel.ForEach(effects, effect =>
            {
                var ground = new EffectGround(24);
                var simulator = new EffectSimulator(effect, ground: ground);
                simulator.Seek(simulator.Duration);
                bool left = simulator.Duration < EffectSimulator.MaxDuration && (simulator.PendingCount > 0 ||
                    simulator.Live.ToArray().Any(p => effect.AllPrimitives[p.Primitive].Type != EffectPrimitiveType.Decal));
                bool finite = float.IsFinite(EffectView.Find(effect, ground: ground).Center.LengthSquared());
                if (left || !finite) lock (errors) errors.Add($"{effect.Name}: {(left ? "copies left at the end" : "view is not finite")}");
            });
        }

        Assert.True(errors.Count == 0, string.Join('\n', errors.Take(10)));
    }

    [CorpusFact]
    public async Task ArchivedMaterials_RowsAgreeWithLookupAndStayUnchanged()
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        foreach (string archive in Corpus.Archives)
        {
            using (var zip = ZipFile.OpenRead(archive))
                foreach (var entry in zip.Entries) profile.Assets.AddFromArchiveEntry(entry.FullName, archive);
            foreach (var (name, bytes) in Corpus.ReadArchive(archive, ".shader", ".mtr"))
                profile.AddFile(new GameFile(bytes, name[(name.IndexOf('/') + 1)..], archive, null, 0));
        }
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        await vm.RebuildRowsAsync();
        var named = vm.Rows.Where(r => !r.IsShadowed && r.Entry.BlockPath != null).ToLookup(r => r.Extension);
        var active = named[".shader"].ToList();
        Assert.Equal(profile.Shaders.Names.Count(), active.Count);
        Assert.All(active, row => Assert.Same(row.Entry, profile.Shaders.Resolve(row.Entry.BlockPath!)));
        // Rend2 reads an .mtr file completely or not at all.
        Assert.All(named[".mtr"].GroupBy(r => r.Entry.File), file => Assert.Single(file.Select(r =>
            profile.Shaders.Resolve(r.Entry.BlockPath!, GameRenderer.Rend2) == r.Entry).Distinct()));
        Assert.DoesNotContain(profile.Files, f => f.HasPendingEdits);
    }

    private static void Check(IEnumerable<(string Name, byte[] Bytes)> files, Func<string, byte[], string?> problem,
        bool parallel = true)
    {
        const int shown = 10;
        var failures = new ConcurrentBag<string>();
        void Run((string Name, byte[] Bytes) file)
        {
            try
            {
                if (problem(file.Name, file.Bytes) is { } text) failures.Add($"{file.Name}: {text}");
            }
            catch (Exception ex)
            {
                failures.Add($"{file.Name}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        if (parallel) Parallel.ForEach(files, Run);
        else foreach (var file in files) Run(file);
        Assert.True(failures.IsEmpty, $"{failures.Count} files failed, first {shown}:\n" +
            string.Join("\n", failures.Order(StringComparer.Ordinal).Take(shown)));
    }
}
