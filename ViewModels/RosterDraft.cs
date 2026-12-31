using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class EntryFormViewModel
{
    public bool ShowRoster => _file.Extension is ".mbtc" or ".team" && !_file.IsUnavailable;
}

public sealed partial class MainViewModel
{
    internal RosterDraft CreateRoster()
    {
        CommitPendingEditorEdits();
        return new(this, _activeProfile!, SelectedRow!.Entry.File);
    }

    internal Task<bool> ConfirmRosterAsync(GameFile[] files) => _saves.ConfirmRosterAsync(files);

    internal async Task OpenRosterAsync(GameFile[] files)
    {
        await OpenPathsAsync([], files.Select(f => f.LoosePath!).ToArray());
        var row = _allRows.FirstOrDefault(r => ProfileSettings.PathComparer.Equals(r.Entry.File.LoosePath, files[^1].LoosePath));
        if (row != null) await OpenEntryAsync(row);
        ShowTransientStatus($"Created roster in {Path.GetDirectoryName(files[^1].LoosePath)}");
    }
}

public sealed record RosterSource(string Label, GameFile File)
{
    public override string ToString() => Label;
}

public sealed record RosterPreset(string Label, GenerationPreset Value)
{
    public override string ToString() => Label;
}

public sealed class RosterSlot : ViewModelBase
{
    internal RosterSlot(RosterDraft owner, int index, string current, string name)
    {
        Index = index;
        Current = current;
        Name = name;
        Filename = name + owner.ClassExtension;
        Sources = owner.Sources;
        Presets = owner.Presets;
        Source = Sources[0];
        Preset = Presets[0];
        PropertyChanged += (_, _) => owner.Invalidate();
    }

    public int Index { get; }
    public string Current { get; }
    public string Key => $"class{Index}";
    public RosterSource[] Sources { get; }
    public RosterPreset[] Presets { get; }
    public bool Include { get; set => this.RaiseAndSetIfChanged(ref field, value); }
    public string Name { get; set => this.RaiseAndSetIfChanged(ref field, value); }
    public string Filename { get; set => this.RaiseAndSetIfChanged(ref field, value); }
    public string Cap { get; set => this.RaiseAndSetIfChanged(ref field, value); } = "";
    public RosterSource Source { get; set => this.RaiseAndSetIfChanged(ref field, value); }
    public RosterPreset Preset { get; set => this.RaiseAndSetIfChanged(ref field, value); }
    internal int Rerolls { get; set; }
    internal int Seed(int master) => unchecked(master * 1000003 + Index * 7919 + Rerolls * 104729);
}

public sealed class RosterDraft : ViewModelBase
{
    internal string ClassExtension => _team.Extension == ".team" ? ".scl" : ".mbch";
    private PowerProfile Power => _main.Settings.ForFormat(ClassExtension);
    private readonly MainViewModel _main;
    private readonly GameProfile _profile;
    private readonly GameFile _team;
    private readonly Dictionary<GameFile, int> _inputs = [];
    private GameFile[] _files = [];
    private GameFile[] _members = [];
    private string? _snapshot;
    private int _version;

    internal RosterDraft(MainViewModel main, GameProfile profile, GameFile team)
    {
        _main = main;
        _profile = profile;
        _team = team;
        Parent = Path.GetDirectoryName(team.LoosePath) ?? "";
        var taken = Aliases();
        string Suggest(string prefix)
        {
            string candidate = prefix;
            for (int i = 2; !taken.Add(candidate); i++) candidate = $"{prefix}_{i}";
            return candidate;
        }
        Folder = Suggest(Path.GetFileNameWithoutExtension(team.FileName) + "_new");
        while (Path.Exists(Path.Combine(Parent, Folder))) Folder = Suggest(Folder + "_new");
        var starter = new GameFile(ClassExtension == ".scl"
            ? "ClassInfo\n{\n name starter\n maxhealth 100\n maxarmor 0\n weapons WP_BLASTER\n uishader models/players/stormpilot/icon_default\n}\n"u8.ToArray()
            : "ClassInfo\n{\n name starter\n maxhealth 100\n maxarmor 0\n weapons WP_BLASTER\n}\n"u8.ToArray(),
            "starter" + ClassExtension, null, null, 0);
        Sources = [new("Starter class", starter), .. main.ProfileEntries.Where(e => e.File.Extension == ClassExtension && !e.File.IsUnavailable)
            .Select(e => new RosterSource((e.IsShadowed ? "Shadowed / " : e.IsDuplicateWinner ? "Winner / " : "") +
                e.File.SourceLocation + (e.File.HasPendingEdits ? " (edited)" : ""), e.File))];
        Presets = [.. Generator(starter).Starters().Select(p => new RosterPreset(p.Name, p)),
            .. main.SavedGenerators(null, ClassExtension[1..]).Select(p => new RosterPreset($"Global / {p.Name}", p)),
            .. main.SavedGenerators(profile.Settings.Id, ClassExtension[1..]).Select(p => new RosterPreset($"Profile / {p.Name}", p))];
        var classes = team.Document.FindBlock("Classes");
        Slots = Enumerable.Range(1, ClassExtension == ".scl" ? 16 : 6).Select(i => new RosterSlot(this, i,
            classes == null ? "" : FaDocument.FindEffective(classes.Children, $"class{i}", false)?.Value ?? "",
            Suggest($"{Folder}_{i}"))).ToArray();
        if (Slots.FirstOrDefault(s => s.Current.Length == 0) is { } free) free.Include = true;
        Invalidate();
    }

    public RosterSource[] Sources { get; }
    public RosterPreset[] Presets { get; }
    public RosterSlot[] Slots { get; }
    public string Parent { get; set { this.RaiseAndSetIfChanged(ref field, value); Invalidate(); } }
    public string Folder { get; set { this.RaiseAndSetIfChanged(ref field, value); Invalidate(); } }
    public string Master { get; set { this.RaiseAndSetIfChanged(ref field, value); Invalidate(); } } = "42";
    public string Result { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = "";
    public bool CanCreate { get; private set => this.RaiseAndSetIfChanged(ref field, value); }
    internal IReadOnlyList<GameFile> Files => _files;

    internal void BrowseFailed(string message)
    {
        Invalidate();
        Result = message;
    }

    internal void Invalidate()
    {
        _version++;
        _files = [];
        CanCreate = false;
        Result = "Select slots to replace in the new team. Preview before creating files.";
    }

    internal void Repeat(RosterSlot slot)
    {
        foreach (var other in Slots.Where(s => s.Include)) other.Preset = slot.Preset;
    }

    internal void Reroll(RosterSlot slot)
    {
        slot.Rerolls++;
        Preview();
    }

    private HashSet<string> Aliases() => _profile.Files.Where(f => f.Extension is ".mbtc" or ".team" or ".mbch" or ".scl")
        .SelectMany(f => f.IsUnavailable ? [Path.GetFileNameWithoutExtension(f.FileName)] : MapLink.FileAliases(f, f.Document))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private ClassRandomizer Generator(GameFile copy) => new EntryFormViewModel(copy,
        _main.Templates.FindForExtension(ClassExtension)!, _main.ReportEnums, _profile.Assets, () => { },
        profile: _profile, power: Power).CreateRandomizer();

    private string Snapshot() => JsonSerializer.Serialize(new { Power, _main.Settings.Generators });

    private void Validate()
    {
        if (_main.GridProfile != _profile || _main.SelectedRow?.Entry.File != _team ||
            _main.Form is { HasRejectedValue: true } or { HasPendingEdits: true } ||
            !_profile.Files.SequenceEqual(_members) || _inputs.Any(p => p.Key.Revision != p.Value) || _snapshot != Snapshot())
            throw new InvalidOperationException("Inputs changed. Check edits and preview again.");
        var aliases = Aliases();
        if (!aliases.Add(Folder)) throw new ArgumentException($"Team name '{Folder}' already exists.");
        foreach (var slot in Slots.Where(s => s.Include))
        {
            if (slot.Source == null || slot.Preset == null || slot.Source != Sources[0] && !_profile.Files.Contains(slot.Source.File))
                throw new ArgumentException($"Select a loaded source and preset for {slot.Key}.");
            string stem = Path.GetFileNameWithoutExtension(slot.Filename);
            RosterWriter.ValidateStem(stem);
            if (!slot.Filename.EndsWith(ClassExtension, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(slot.Filename) != slot.Filename)
                throw new ArgumentException($"Choose a local {ClassExtension} filename for {slot.Key}.");
            if (string.IsNullOrWhiteSpace(slot.Name) || slot.Name.Trim() != slot.Name || slot.Name.Contains('"') || slot.Name.Any(char.IsControl))
                throw new ArgumentException($"Check the name for {slot.Key}.");
            foreach (string alias in new[] { slot.Name, stem }.Distinct(StringComparer.OrdinalIgnoreCase))
                if (!aliases.Add(alias)) throw new ArgumentException($"Name or filename conflict for '{alias}'.");
        }
    }

    private GameFile Copy(GameFile source, string directory, string filename, string name)
    {
        _inputs[source] = source.Revision;
        var copy = new GameFile(source.RawBytes, filename, null, Path.Combine(directory, filename), 0);
        var doc = source.ParseCopy(source.EditedText);
        if (source != _team && doc.FindBlock("ClassInfo") is not { IsClosed: true })
            throw new ArgumentException($"{source.FileName} needs a complete ClassInfo block.");
        var scope = source == _team ? doc.Tokens : doc.FindBlock("ClassInfo")?.Children;
        var names = scope?.OfType<FaKeyValueToken>().Where(t => t.Key.Equals("name", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (names is not [var token] || token.IsValueQuoted && !token.HasClosingQuote)
            throw new ArgumentException($"{source.FileName} needs one complete name field.");
        token.SetValue(name, token.IsValueQuoted || FieldViewModel.RequiresQuoting(name));
        copy.ReplaceDocument(doc);
        return copy;
    }

    internal void Preview()
    {
        Invalidate();
        try
        {
            _inputs.Clear();
            _members = _profile.Files.ToArray();
            _snapshot = Snapshot();
            Validate();
            string directory = RosterWriter.Destination(Parent, Folder);
            if (!int.TryParse(Master, out int master)) throw new ArgumentException("Enter a whole master seed.");
            if (!Slots.Any(s => s.Include)) throw new ArgumentException("Select at least one slot.");
            var team = Copy(_team, directory, Folder + _team.Extension, Folder);
            var blocks = team.Document.Tokens.OfType<FaBlockToken>()
                .Where(b => b.Key.Equals("Classes", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (blocks.Length > 1 || blocks is [{ IsClosed: false }])
                throw new ArgumentException("Resolve duplicate or incomplete Classes blocks first.");
            var classes = blocks.FirstOrDefault() ?? team.Document.AddBlock("Classes");
            var files = new List<GameFile>();
            var lines = new List<string>();
            long total = 0;
            int unresolved = 0;
            var retained = _main.ProfileEntries.Where(e => !e.IsShadowed && !e.File.IsUnavailable && e.File.Extension == ClassExtension)
                .SelectMany(e => MapLink.FileAliases(e.File, e.File.Document).Select(alias => (alias, e.File)))
                .ToLookup(p => p.alias, p => p.File, StringComparer.OrdinalIgnoreCase);
            foreach (var slot in Slots)
            {
                var links = classes.Children.OfType<FaKeyValueToken>()
                    .Where(t => t.Key.Equals(slot.Key, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (links.Length > 1 || links is [{ IsValueQuoted: true, HasClosingQuote: false }])
                    throw new ArgumentException($"Resolve duplicate or incomplete {slot.Key} links first.");
                if (!slot.Include)
                {
                    if (links is not [{ Value.Length: > 0 } link]) continue;
                    var matches = retained[link.Value].Distinct().ToArray();
                    if (matches is [var existing] && PowerEstimate.Estimate(ClassExtension, existing.Document, Power) is int power)
                    {
                        _inputs[existing] = existing.Revision;
                        total += power;
                        lines.Add($"{slot.Key}   {link.Value} (kept)   ·   power {power}");
                    }
                    else
                    {
                        unresolved++;
                        lines.Add($"{slot.Key}   {link.Value} (kept)   ·   unknown power");
                    }
                    continue;
                }
                var copy = Copy(slot.Source.File, directory, slot.Filename, slot.Name);
                var generator = Generator(copy);
                var preset = slot.Preset.Value;
                generator.ValidatePreset(preset);
                generator.LoadPreset(preset);
                generator.Seed = slot.Seed(master).ToString();
                generator.Cap = string.IsNullOrWhiteSpace(slot.Cap) ? preset.Cap ?? int.MaxValue.ToString() : slot.Cap;
                generator.Preview(allowUnchanged: true);
                if (!generator.Apply()) throw new ArgumentException($"{slot.Key} — {generator.Result}");
                int score = PowerEstimate.Estimate(ClassExtension, copy.Document, Power)
                    ?? throw new ArgumentException($"Cannot estimate {slot.Key}. Check the ClassInfo block.");
                total += score;
                lines.Add($"{slot.Key}   {slot.Current} → {slot.Name}   ·   {slot.Filename}   ·   seed {generator.Seed}   ·   power {score}");
                team.Document.SetValue("Classes", slot.Key, slot.Name, true, classes);
                files.Add(copy);
            }
            if (ClassExtension == ".scl") CheckSiegeLinks(team, files);
            team.MarkEdited();
            files.Add(team);
            var problems = SavePreflight.FindBlockingProblems(files, _main.Templates);
            if (problems.Count > 0) throw new ArgumentException(SavePreflight.FormatBlockingProblems(problems));
            _files = files.ToArray();
            Result = $"{directory}   ·   Team total {total}{(unresolved == 0 ? "" : $" (partial, {unresolved} unresolved)")}\n" + string.Join("\n", lines) + "\n\n" +
                string.Join("\n\n", files.Select(f => $"{f.FileName}\n{f.CurrentText}"));
            CanCreate = true;
        }
        catch (Exception ex) { Result = ex.Message; }
    }

    private void CheckSiegeLinks(GameFile team, List<GameFile> files)
    {
        if (team.ToBytes().Length >= 2048 || files.Any(f => f.ToBytes().Length >= 4096))
            throw new ArgumentException("TEAM must be below 2048 bytes and each SCL below 4096 bytes.");
        var names = files.Select(f => new ClassInfoValues(f.ParseCopy(f.CurrentText))["name"])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var classes = team.ParseCopy(team.CurrentText).FindBlock("Classes")
            ?? throw new ArgumentException("Cannot read the generated Classes block.");
        foreach (var link in classes.Children.OfType<FaKeyValueToken>())
            if (link.Key.StartsWith("class", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(link.Key.AsSpan(5), out int index) && index is < 1 or > 16)
                throw new ArgumentException($"Invalid {link.Key}. TEAM supports slots 1–16.");

        // Siege stops reading at the first gap, even if later assignments are present.
        int last = Slots.Last(s => s.Include).Index;
        for (int i = 1; i <= last; i++)
        {
            var slot = Slots[i - 1];
            var name = FaDocument.FindEffective(classes.Children, slot.Key, false)?.Value;
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException($"Fill {slot.Key} before class{last}.");
            if (slot.Include && (name != slot.Name || !names.Contains(name)))
                throw new ArgumentException($"Cannot resolve {slot.Key} to a generated SCL.");
        }
    }

    internal async Task<bool> CreateAsync(Action<string, byte[]>? write = null)
    {
        if (!CanCreate) return false;
        CanCreate = false;
        int version = _version;
        var files = _files;
        try
        {
            Validate();
            if (!await _main.ConfirmRosterAsync(files))
            {
                if (version == _version) CanCreate = true;
                return false;
            }
            if (version != _version) return false;
            Validate();
            RosterWriter.Publish(Parent, Folder, files, write);
        }
        catch (Exception ex) { Result = ex.Message; return false; }
        try
        {
            await _main.OpenRosterAsync(files);
            return true;
        }
        catch (Exception ex)
        {
            Result = $"Saved in {Path.Combine(Parent, Folder)}. Could not reopen the roster. {ex.Message}";
            return false;
        }
    }
}
