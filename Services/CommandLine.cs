using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.ViewModels;

namespace JediEdit.Services;

internal static partial class CommandLine
{
    private const string Usage = "Usage: --check <files or folder> --game <ja|mb2|swgl> [--json], --list <profile name or ID> [--json], " +
        "--model-report <profile or pk3> <model path> [--binary-only] [--game ja|mb2|swgl] [--renderer classic|rend2|vulkan] or --player-notes <run notes...>\n" + StatisticsHelp;

    private sealed record Entry(string Path, string Source, string Name, int? ArchiveIndex, string Status);
    private sealed record Issue(string Source, string Code, string Severity, string Location, string Message);

    internal static int Run(string[] args, TextWriter output, string? profileStore = null, FileSizeLimits? limits = null)
    {
        bool json = args.Contains("--json");
        var failures = new List<string>();
        var entries = new List<Entry>();
        var issues = new List<Issue>();
        var blockers = new List<string>();
        int checkedFiles = 0;
        try
        {
            var options = args.Where(a => a != "--json").ToArray();
            if (args.Length - options.Length > 1) throw new ArgumentException(Usage);
            if (!json && options is ["--help"] or ["--stats", "--help"])
            {
                output.WriteLine(options.Length == 1 ? Usage : StatisticsHelp);
                return 0;
            }
            if (options is ["--stats", ..]) return RunStatistics(options, json, output, profileStore, limits);
            if (options is ["--player-notes", _, ..])
            {
                json = true;
                if (options.Length > 33) throw new ArgumentException("Choose at most 32 run notes.");
                using var buffer = new MemoryStream();
                bool complete = true;
                using (var writer = new Utf8JsonWriter(buffer))
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("version", 1);
                    writer.WriteStartArray("runs");
                    foreach (string path in options.Skip(1))
                    {
                        var note = PlayerNotes.Read(path);
                        complete &= note.Complete;
                        JsonSerializer.Serialize(writer, note, JsonSerializerOptions.Web);
                        if (writer.BytesCommitted + writer.BytesPending + 2 > 4 * 1024 * 1024)
                            throw new InvalidDataException("Run note output exceeds 4 MiB. Check fewer or smaller notes.");
                    }
                    writer.WriteEndArray();
                    writer.WriteEndObject();
                }
                output.WriteLine(System.Text.Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length));
                return complete ? 0 : 1;
            }
            if (options is ["--model-report", var source, var model, ..])
            {
                json = true;
                bool binaryOnly = false;
                GameKind? game = null;
                GameRenderer? renderer = null;
                for (int i = 3; i < options.Length; i++)
                {
                    if (options[i] == "--binary-only" && !binaryOnly) binaryOnly = true;
                    else if (options[i] == "--game" && game == null && i + 1 < options.Length &&
                        Enum.GetNames<GameKind>().Contains(options[i + 1], StringComparer.OrdinalIgnoreCase))
                        game = Enum.Parse<GameKind>(options[++i], true);
                    else if (options[i] == "--renderer" && renderer == null && i + 1 < options.Length &&
                        Enum.GetNames<GameRenderer>().Contains(options[i + 1], StringComparer.OrdinalIgnoreCase))
                        renderer = Enum.Parse<GameRenderer>(options[++i], true);
                    else throw new ArgumentException(Usage);
                }
                bool archive = source.EndsWith(".pk3", StringComparison.OrdinalIgnoreCase);
                if (archive && !File.Exists(source)) throw new FileNotFoundException($"PK3 not found: {source}");
                model = model.Replace('\\', '/').TrimStart('/');
                while (model.StartsWith("./", StringComparison.Ordinal)) model = model[2..];
                if (AssetIndex.GamePath(model) == null) throw new ArgumentException("Expected a model game path.");
                var inputs = archive
                    ? new ProfileSettings { Pk3Paths = { Path.GetFullPath(source) },
                        Kind = game ?? GameKindDetector.Detect(Path.GetDirectoryName(Path.GetFullPath(source))) }
                    : Parse(["--list", source], profileStore);
                if (game.HasValue) inputs.Kind = game.Value;
                var catalog = new McpCatalog(inputs, limits);
                if (catalog.Failures.Count != 0)
                    throw new InvalidDataException($"Incomplete model profile. {catalog.Failures[0]}");
                var item = catalog.Items.FirstOrDefault(i => i.Winner && i.Member.GamePath.Equals(model, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ArgumentException("No winning model with this game path.");
                var report = catalog.ReadModel(item.Member, assets => Preview.PlayerReport.Read(
                    catalog.Profile, item.Member, binaryOnly, default, renderer ?? GameRenderer.Classic, assets));
                output.WriteLine(report.Json());
                return report.HasErrors ? 1 : 0;
            }
            var settings = Parse(options, profileStore);
            var templates = McpHost.LoadTemplates(Path.Combine(AppContext.BaseDirectory, "Templates"), settings.Kind);
            var profile = new GameProfile(settings);
            failures.AddRange(new ProfileLoader(limits).LoadSavedPaths(profile));
            var rows = profile.BuildEntries(templates);
            if (options[0] == "--list")
            {
                entries.AddRange(rows.Select(e => new Entry(e.File.EntryPath, e.File.SourceLocation,
                    e.DisplayName, e.File.ArchiveIndex, e.IsShadowed ? "shadowed" : e.IsDuplicateWinner ? "winner" : "unique")));
            }
            else
            {
                var byFile = rows.ToLookup(e => e.File);
                var enums = templates.Enums.ForGame(profile.Kind);
                var resolve = profile.Textures.CreateScanProbe();
                foreach (var file in profile.Files.Where(f => !f.IsUnloadedBinary))
                {
                    checkedFiles++;
                    blockers.AddRange(SavePreflight.FindBlockingProblems([file], templates));
                    IEnumerable<DiagnosticIssue> scan = [];
                    if (file.IsUnavailable)
                        scan = [FileService.UnavailableIssue(file)];
                    else if (templates.FindForFile(file.EntryPath, profile.Kind) is { } template)
                    {
                        var fileRows = byFile[file].Select(e => new EntryRowViewModel(e, profile.Textures,
                            profile.Vehicles, profile.WeaponItems, () => profile.Effects(templates)));
                        scan = EntryRowViewModel.ScanFileRows(file, template, enums, fileRows, resolve);
                    }
                    issues.AddRange(scan.Select(i => new Issue(file.SourceLocation, i.Code,
                        i.Severity.ToString(), i.Location, i.Message)));
                }
                if (checkedFiles == 0 && failures.Count == 0) failures.Add("No supported text files found.");
            }
        }
        catch (Exception ex)
        {
            failures.Add(ex.Message);
        }

        int exitCode = failures.Count > 0 ? 2 : blockers.Count > 0 || issues.Any(i => i.Severity == "Error") ? 1 : 0;
        if (json)
            output.WriteLine(JsonSerializer.Serialize(new { version = 1, exitCode, checkedFiles, issues, blockers,
                entries, failures }, JsonSerializerOptions.Web));
        else
        {
            foreach (var e in entries)
                output.WriteLine($"{e.Status}\t{e.Name}\t{e.Source}{(e.ArchiveIndex is int n ? $" [#{n}]" : "")}");
            foreach (var i in issues)
                output.WriteLine($"{i.Source}: {i.Severity} {i.Code} {i.Location}: {i.Message}");
            foreach (string problem in blockers) output.WriteLine($"Save blocked: {problem}");
            foreach (string failure in failures) output.WriteLine($"Error: {failure}");
            if (checkedFiles > 0) output.WriteLine($"Checked {checkedFiles} file(s).");
        }
        return exitCode;
    }

    private static ProfileSettings Parse(string[] options, string? profileStore)
    {
        if (options is ["--list", var name] && !name.StartsWith("--", StringComparison.Ordinal))
        {
            var matches = ProfileStore.ReadOnlyProfiles(profileStore).Where(p =>
                string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) ||
                p.Id.ToString().Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count != 1) throw new ArgumentException("Choose one unique profile name or ID.");
            return matches[0];
        }

        if (options is not ["--check", .., "--game", var id] || options.Length < 4 ||
            !Enum.GetNames<GameKind>().Contains(id, StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException(Usage);

        var settings = new ProfileSettings { Kind = Enum.Parse<GameKind>(id, true) };
        foreach (string input in options[1..^2])
        {
            if (input.StartsWith("--", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(input))
                throw new ArgumentException(Usage);
            string path = Path.GetFullPath(input);
            if (Directory.Exists(path))
            {
                var files = Directory.EnumerateFiles(path).Where(Supported).Order(StringComparer.Ordinal).ToList();
                if (files.Count == 0) throw new ArgumentException($"No supported files in {path}.");
                foreach (string file in files) Add(file);
            }
            else if (Supported(path)) Add(path);
            else throw new ArgumentException($"Unsupported input: {path}");
        }
        settings.NormalizePaths();
        return settings;

        static bool Archive(string path) => Path.GetExtension(path).Equals(".pk3", StringComparison.OrdinalIgnoreCase);
        static bool Supported(string path) => Archive(path) || KnownFormats.IsTextFormat(FileService.LooseEntryName(path));
        void Add(string path) => (Archive(path) ? settings.Pk3Paths : settings.LoosePaths).Add(path);
    }
}
