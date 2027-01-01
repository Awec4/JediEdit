using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>One grid row (M1: entries are whole files; M2 adds template columns).</summary>
public sealed class EntryRowViewModel : ViewModelBase
{
    private readonly TextureLoader? _textures;
    private readonly VehicleDiagnostics? _vehicles;

    private readonly Func<EnumDataService, WeaponItems?>? _weaponItems;

    internal EntryRowViewModel(GameEntry entry, TextureLoader? textures, VehicleDiagnostics? vehicles,
        Func<EnumDataService, WeaponItems?>? weaponItems = null, Func<EffectDependencies>? effects = null)
    {
        _effects = effects;
        Entry = entry;
        _weaponItems = weaponItems;
        _vehicles = vehicles;
        _textures = textures;
        // _baseDisplayName holds the un-suffixed name; template entry names set it
        // later, and Refresh() must keep it instead of snapping back to the file name.
        _baseDisplayName = entry.DisplayName;
        _displayName = ComposeDisplayName(_baseDisplayName, entry);
        _extension = entry.Extension;
        _origin = entry.Origin;
        _duplicateDisplay = DuplicateLabel(entry);
        _isShadowed = entry.IsShadowed;
        _isModified = entry.File.HasPendingEdits;
    }

    private readonly Func<EffectDependencies>? _effects;

    public GameEntry Entry { get; }

    /// <summary>Tab id: the extension, or the file name for structured .dat
    /// files, whose templates and columns differ per file.</summary>
    public string FileTypeId => KnownFormats.IsBot(Entry.File.EntryPath) ? ".bot" : KnownFormats.HasStructuredDatForm(Entry.File.EntryPath)
        ? Entry.File.FileName.ToLowerInvariant()
        : Extension;

    private string _baseDisplayName;
    private string _displayName;
    public string DisplayName { get => _displayName; private set => this.RaiseAndSetIfChanged(ref _displayName, value); }

    private string _extension;
    public string Extension { get => _extension; private set => this.RaiseAndSetIfChanged(ref _extension, value); }

    private string _origin;
    public string Origin { get => _origin; private set => this.RaiseAndSetIfChanged(ref _origin, value); }

    private string _duplicateDisplay;
    public string DuplicateDisplay
    {
        get => SearchMatch?.Label ?? (_duplicateDisplay, Similarities.Count) switch
        {
            (_, 0) => _duplicateDisplay,
            ("", _) => $"{Similarities[0].Label} · {Similarities.Count}",
            _ => $"{_duplicateDisplay} · {Similarities[0].Label}"
        };
        private set => this.RaiseAndSetIfChanged(ref _duplicateDisplay, value);
    }

    internal SimilarityMatch? SearchMatch { get; private set; }
    internal IReadOnlyList<SimilarityMatch> Similarities { get; private set; } = [];

    internal void SetSimilarities(IReadOnlyList<SimilarityMatch> matches)
    {
        if (Similarities.SequenceEqual(matches)) return;
        Similarities = matches;
        this.RaisePropertyChanged(nameof(HasDuplicates));
        NotifyBadge();
    }

    internal void SetSearchMatch(SimilarityMatch? match)
    {
        SearchMatch = match;
        NotifyBadge();
    }

    private void NotifyBadge()
    {
        this.RaisePropertyChanged(nameof(DuplicateDisplay));
        this.RaisePropertyChanged(nameof(DuplicateTooltip));
        this.RaisePropertyChanged(nameof(ShowBadge));
        this.RaisePropertyChanged(nameof(AccessibleName));
    }

    public string DuplicateTooltip => SearchMatch?.Reason ?? string.Join("\n", Similarities.Take(5)
        .Select(m => $"{m.Entry.DisplayName} · {m.Reason}").Prepend(DuplicateDetails(Entry)).Where(s => s.Length > 0));
    public bool ShowBadge => HasDuplicates || SearchMatch != null;
    public bool HasDuplicates => Entry.HasDuplicates || Similarities.Count > 0;
    public bool HasConflict => Entry.HasConflict;
    public bool IsWinner => Entry.IsDuplicateWinner;

    private bool _isShadowed;
    public bool IsShadowed { get => _isShadowed; private set => this.RaiseAndSetIfChanged(ref _isShadowed, value); }

    private bool _isModified;
    public bool IsModified { get => _isModified; private set => this.RaiseAndSetIfChanged(ref _isModified, value); }

    // Template columns (populated when the entry format has a template).
    private string _classLabel = string.Empty;
    public string ClassLabel { get => _classLabel; private set => this.RaiseAndSetIfChanged(ref _classLabel, value); }

    private string _model = string.Empty;
    public string Model { get => _model; private set => this.RaiseAndSetIfChanged(ref _model, value); }

    private string _skin = string.Empty;
    public string Skin { get => _skin; private set => this.RaiseAndSetIfChanged(ref _skin, value); }

    private string _maxHealth = string.Empty;
    public string MaxHealth { get => _maxHealth; private set => this.RaiseAndSetIfChanged(ref _maxHealth, value); }

    private string _maxArmor = string.Empty;
    public string MaxArmor { get => _maxArmor; private set => this.RaiseAndSetIfChanged(ref _maxArmor, value); }

    private string _forcePool = string.Empty;
    public string ForcePool { get => _forcePool; private set => this.RaiseAndSetIfChanged(ref _forcePool, value); }

    private string _weaponsCount = string.Empty;
    public string WeaponsCount { get => _weaponsCount; private set => this.RaiseAndSetIfChanged(ref _weaponsCount, value); }

    private string _powerEstimate = string.Empty;
    public string PowerEstimate { get => _powerEstimate; private set => this.RaiseAndSetIfChanged(ref _powerEstimate, value); }

    /// <summary>
    /// All resolved template column values for the dynamic grid (M7); the
    /// dynamic DataGrid columns bind to GridValues[templateField].
    /// </summary>
    public EntryGridValues GridValues { get; } = new();

    private string _diagnosticsBadge = string.Empty;

    /// <summary>Diagnostics badge for the grid (M9): "N!" when the row has hard
    /// issues, "!" when warnings only, empty when clean.</summary>
    public string DiagnosticsBadge
    {
        get => _diagnosticsBadge;
        private set => this.RaiseAndSetIfChanged(ref _diagnosticsBadge, value);
    }

    /// <summary>The row as one phrase, including state the grid shows by color or badge.</summary>
    public string AccessibleName => string.Join(", ", new[]
    {
        DisplayName,
        Extension,
        IsModified ? "edited" : "",
        HasMajorIssue ? "major issue" : "",
        DiagnosticsBadge switch { "" => "", "!" => "warnings", "1!" => "1 error", var b => $"{b.TrimEnd('!')} errors" },
        DuplicateDisplay
    }.Where(part => part.Length > 0));

    public bool HasInformation { get; private set; }
    private bool _hasMajorIssue;

    /// <summary>True only when the entry would crash the game on load.</summary>
    public bool HasMajorIssue { get => _hasMajorIssue; private set => this.RaiseAndSetIfChanged(ref _hasMajorIssue, value); }

    private string _majorIssueTooltip = string.Empty;
    public string MajorIssueTooltip { get => _majorIssueTooltip; private set => this.RaiseAndSetIfChanged(ref _majorIssueTooltip, value); }

    /// <summary>Lower is worse, so the first click on Issues lists the worst rows first.</summary>
    public string IssueSortKey { get; private set; } = "0";

    /// <summary>Columns or issues still have to be computed by the background pass.</summary>
    internal bool NeedsColumns { get; set; }
    internal bool NeedsChecks { get; set; }
    internal bool IsPending => NeedsColumns || NeedsChecks;

    /// <summary><see cref="GameFile.Revision"/> the current values belong to.</summary>
    internal int Revision { get; private set; }

    // Material issues include being shadowed and renderer differences, which other files decide.
    private string? _checkedShadow;
    internal string? ShadowState => Entry.RendererNotes.Count > 0
        ? string.Join("\n", Entry.RendererNotes.Select(n => n.Message).Prepend(Entry.IsShadowed ? Entry.DuplicateSummary : ""))
        : Entry.IsShadowed ? Entry.DuplicateSummary : null;

    public static EntryRowViewModel Create(GameEntry entry, TemplateService templates, EnumDataService enums,
        PowerProfile? power = null, TextureLoader? textures = null, VehicleDiagnostics? vehicles = null)
    {
        var row = new EntryRowViewModel(entry, textures, vehicles);
        row.RefreshTemplateColumns(templates, enums, power);
        return row;
    }

    /// <summary>Takes over the values of the row this one replaces. The file must be unchanged.</summary>
    internal void CopyValues(EntryRowViewModel old, bool assetsChanged)
    {
        ApplyColumns(old._columns, old._entryName);
        ApplyIssues(old._issues);
        Revision = old.Revision;
        _checkedShadow = old._checkedShadow;
        _duplicates = old._duplicates;
        NeedsColumns = old.NeedsColumns;
        NeedsChecks = old.NeedsChecks || Extension switch
        {
            ".shader" or ".mtr" => assetsChanged || _checkedShadow != ShadowState,
            ".veh" or ".efx" => assetsChanged,
            // Items in other files decide about a warning. There are only a few weapons.
            ".wpn" => true,
            _ => false
        };
        this.RaisePropertyChanged(nameof(AccessibleName));
    }

    private IReadOnlyList<(string Field, string Value)> _duplicates = [];

    internal bool TryReuseBlock(LoadErrorCheck.BlockIndex index)
    {
        // A pending check will read the new revision on the next background pass.
        // Do not pull all unchecked siblings onto the UI thread during an edit.
        if (NeedsColumns || Revision != Entry.File.Revision - 1 || (!NeedsChecks && _checkedShadow != ShadowState) ||
            !_duplicates.SequenceEqual(index.Duplicates(Entry.ResolveBlock(index.Blocks)))) return false;
        Revision = Entry.File.Revision;
        if (IsModified != Entry.File.HasPendingEdits)
        {
            IsModified = Entry.File.HasPendingEdits;
            this.RaisePropertyChanged(nameof(AccessibleName));
        }
        return true;
    }

    /// <summary>Computes the row's values without changing the row, so a worker can call it. A worker
    /// has to pass <paramref name="weaponItems"/> and <paramref name="effects"/>.</summary>
    internal RowValues Compute(FaDocument document, LoadErrorCheck.BlockIndex index, FormatTemplate template,
        EnumDataService enums, PowerProfile? power, Func<string, AssetSource?>? resolveImage, bool columns, bool checks,
        WeaponItems? weaponItems = null, EffectDependencies? effects = null)
    {
        var block = template.IsBlockEntries ? Entry.ResolveBlock(index.Blocks) : null;
        string? shadow = ShadowState;
        return new RowValues(
            columns ? GridValueResolver.Resolve(document, template, enums, power, block, Entry.Weapons) : null,
            columns && (template.EntryNameField != null || template.EntryNameFields is { Count: > 0 })
                ? GridValueResolver.ResolveEntryName(document, template, block) : null,
            checks ? RowIssues.From(ScanDiagnostics(document, template, enums, block, resolveImage, weaponItems, effects, index)) : null,
            shadow, index.Duplicates(block));
    }

    internal void Apply(RowValues values, int revision)
    {
        if (values.Columns != null)
        {
            ApplyColumns(values.Columns, values.EntryName);
            NeedsColumns = false;
        }

        if (values.Issues != null)
        {
            ApplyIssues(values.Issues);
            _checkedShadow = values.Shadow;
            NeedsChecks = false;
        }

        _duplicates = values.Duplicates;
        Revision = revision;
        this.RaisePropertyChanged(nameof(AccessibleName));
    }

    private IReadOnlyDictionary<string, string> _columns = new Dictionary<string, string>();
    private string? _entryName;
    private RowIssues _issues = RowIssues.None;

    /// <summary>The issues of the last completed check (AUD-01). Worker checks
    /// scan a parsed copy, so their tokens are not usable in the live document;
    /// jumping or fixing re-scans the file first.</summary>
    internal IReadOnlyList<DiagnosticIssue> StoredIssues => _issues.Issues;
    internal LinkedFileDiagnostics? LinkedFiles { get; set; }
    internal IReadOnlyList<string>? ClassAliases { get; set; }

    private void ApplyColumns(IReadOnlyDictionary<string, string> values, string? entryName)
    {
        _columns = values;
        // Keep the well-known properties in sync (sorting/tests) AND publish
        // every template column through the dynamic value bag.
        ClassLabel = values.GetValueOrDefault("MBClass", string.Empty);
        Model = values.GetValueOrDefault("model", string.Empty);
        Skin = values.GetValueOrDefault("skin", string.Empty);
        MaxHealth = values.GetValueOrDefault("maxhealth", string.Empty);
        MaxArmor = values.GetValueOrDefault("maxarmor", string.Empty);
        ForcePool = values.GetValueOrDefault("forcepool", string.Empty);
        WeaponsCount = values.GetValueOrDefault("weapons", string.Empty);
        PowerEstimate = values.GetValueOrDefault("powerEstimate", string.Empty);
        GridValues.Replace(values);

        _entryName = entryName;
        _baseDisplayName = string.IsNullOrWhiteSpace(entryName) ? Entry.DisplayName : entryName;
        DisplayName = ComposeDisplayName(_baseDisplayName, Entry);
    }

    private void ApplyIssues(RowIssues issues)
    {
        _issues = issues;
        ShowIssues(issues);
    }

    // Profile diagnostics and batch fixes must only see the file's own stored issues.
    internal void RefreshLinkedIssues()
    {
        if (LinkedFiles is not { } links) return;
        var combined = StoredIssues.Concat(links.Missing).Concat(links.Sources.SelectMany(row =>
            row.StoredIssues.Select(issue => issue.IsMajor
                ? issue with { Location = $"{MainViewModel.DiagnosticFileLabel(row.Entry.File)} → {issue.Location}" }
                : issue))).ToList();
        var previous = DiagnosticsBadge;
        bool major = HasMajorIssue;
        ShowIssues(RowIssues.From(combined));
        if (previous != DiagnosticsBadge || major != HasMajorIssue)
            this.RaisePropertyChanged(nameof(AccessibleName));
    }

    private void ShowIssues(RowIssues issues)
    {
        HasInformation = issues.HasInformation;
        DiagnosticsBadge = issues.Badge;
        HasMajorIssue = issues.HasMajor;
        MajorIssueTooltip = issues.MajorTooltip;
        IssueSortKey = issues.SortKey;
    }

    /// <summary>Shows the one load failure of a placeholder whose format has no template
    /// to scan (AUD-07): there is nothing else to check, so the row is never pending.</summary>
    internal void ApplyUnavailableIssue()
    {
        ApplyIssues(RowIssues.From([FileService.UnavailableIssue(Entry.File)]));
        NeedsChecks = false;
        Revision = Entry.File.Revision;
        this.RaisePropertyChanged(nameof(AccessibleName));
    }

    /// <summary>Recomputes everything from the file's current document. Pass a scan probe
    /// as <paramref name="resolveImage"/> when refreshing many rows.</summary>
    public void RefreshTemplateColumns(TemplateService templates, EnumDataService enums, PowerProfile? power = null,
        Func<string, AssetSource?>? resolveImage = null)
    {
        var template = templates.FindForFile(Entry.File.EntryPath, enums.Game);
        if (template == null)
        {
            if (Entry.File.IsUnavailable) ApplyUnavailableIssue();
            return;
        }
        var document = Entry.File.Document;
        Apply(Compute(document, new LoadErrorCheck.BlockIndex(document, template), template, enums, power, resolveImage,
            columns: true, checks: true), Entry.File.Revision);
    }

    internal static IEnumerable<DiagnosticIssue> ScanFileRows(GameFile file, FormatTemplate template,
        EnumDataService enums, IEnumerable<EntryRowViewModel> rows, Func<string, AssetSource?>? resolveImage)
    {
        var index = template.IsBlockEntries ? new LoadErrorCheck.BlockIndex(file.Document, template) : null;
        // Entries of one file can report the same file-wide issue.
        return rows.SelectMany(r => r.ScanDiagnostics(template, enums,
            index != null ? r.Entry.ResolveBlock(index.Blocks) : null, resolveImage, index)).Distinct();
    }

    internal IReadOnlyList<DiagnosticIssue> ScanDiagnostics(FormatTemplate template, EnumDataService enums,
        FaBlockToken? block, Func<string, AssetSource?>? resolveImage = null, LoadErrorCheck.BlockIndex? index = null) =>
        ScanDiagnostics(Entry.File.Document, template, enums, block, resolveImage, index: index);

    private IReadOnlyList<DiagnosticIssue> ScanDiagnostics(FaDocument document, FormatTemplate template,
        EnumDataService enums, FaBlockToken? block, Func<string, AssetSource?>? resolveImage, WeaponItems? weaponItems = null,
        EffectDependencies? effects = null, LoadErrorCheck.BlockIndex? index = null)
    {
        // The placeholder document is empty; scanning it would report the missing
        // contents as file errors instead of the one load failure (AUD-07).
        if (Entry.File.IsUnavailable) return [FileService.UnavailableIssue(Entry.File)];

        if (template.Format == "holster" && Entry.File.IsRichText)
            return [new(DiagnosticSeverity.Warning, "Holster", "Rich text detected. Save as plain text to edit attachments.",
                "holster-rich-text", null, DiagnosticFixKind.None, null, null, null, null)];
        var issues = FileDiagnosticsService.Scan(document, template, enums, block, index);
        if (Entry.PlayerAssets is { } assets && template?.Format == "playerdef")
        {
            var diagnostics = issues.ToList();
            foreach (var field in template.Fields.Where(f => f.RefKind != null))
            {
                if (FaDocument.FindEffective(document.Tokens, field.Field, template.LastValueWinsFor(field)) is not { } token ||
                    AssetReferences.Parse(field, field.Field, token.Value).Count == 0) continue;
                var kind = field.RefKind switch { "weapon" => AssetKind.Weapon, "npc" => AssetKind.Npc, _ => AssetKind.Saber };
                if (!assets.GetNames(kind).Contains(token.Value, StringComparer.OrdinalIgnoreCase))
                    diagnostics.Add(new(DiagnosticSeverity.Warning, field.Label, $"Cannot resolve {token.Value}.",
                        "player-missing", null, DiagnosticFixKind.None, null, field.Field, null, null, Token: token));
            }
            return diagnostics;
        }
        if (Entry.ResolveBotField is { } bot && block != null)
        {
            var diagnostics = issues.ToList();
            foreach (string key in new[] { "name", "model", "saber1", "saber2", "personality" })
            {
                if (FaDocument.FindEffective(block.Children, key, true) is not { } token) continue;
                bool duplicate = key == "name";
                if (duplicate ? !document.Tokens.OfType<FaBlockToken>().Any(other => other != block &&
                    token.Value.Equals(FaDocument.FindEffective(other.Children, key, true)?.Value, StringComparison.OrdinalIgnoreCase))
                    : bot(key, token.Value)) continue;
                diagnostics.Add(new(DiagnosticSeverity.Warning, $"Bot / {key}",
                    duplicate ? $"Repeated bot name {token.Value}." : $"Cannot resolve {token.Value}.",
                    duplicate ? "bot-duplicate" : "bot-missing", null, DiagnosticFixKind.None, null, key, null, block, Token: token));
            }
            return diagnostics;
        }
        if (Entry.ResolveMap is { } resolve && block != null)
            return issues.Concat(ArenaIssues(document, block, resolve)).ToList();
        if (Entry.Extension == ".veh" && _vehicles != null && block != null)
            return issues.Concat(_vehicles.Scan(block)).ToList();
        if (Entry.Extension == ".wpn" && block != null && (weaponItems ?? _weaponItems?.Invoke(enums)) is { } items)
            return issues.Concat(items.Scan(block, enums)).ToList();
        if (EffectDependencies.IsSource(Entry.File) && (effects ?? _effects?.Invoke()) is { } dependencies)
            return issues.Concat(dependencies.Scan(Entry.File, document)).ToList();
        if (!Entry.File.IsMaterialFile || _textures == null) return issues;
        return issues.Concat(ShaderDiagnostics.Scan(Entry, block, resolveImage ?? _textures.Resolve)).ToList();
    }

    private static IEnumerable<DiagnosticIssue> ArenaIssues(FaDocument document, FaBlockToken block,
        Func<string?, GameFile?> resolve)
    {
        var token = FaDocument.FindEffective(block.Children, "map", true);
        string? name = token?.Value;
        DiagnosticIssue Warning(string message, string code) => new(DiagnosticSeverity.Warning,
            $"Arena {name} / map", message, code, null, DiagnosticFixKind.None, null, "map", null, block, Token: token);
        if (resolve(name) == null)
            yield return Warning(string.IsNullOrWhiteSpace(name) ? "Missing map name." : $"Cannot resolve maps/{name}.bsp.", "arena-missing");
        if (!string.IsNullOrWhiteSpace(name) && document.Tokens.OfType<FaBlockToken>().Any(other =>
            other != block && name.Equals(FaDocument.FindEffective(other.Children, "map", true)?.Value, StringComparison.OrdinalIgnoreCase)))
            yield return Warning($"Repeated map name {name}.", "arena-duplicate");
    }

    private static string ComposeDisplayName(string baseName, GameEntry entry)
    {
        if (entry.IsDuplicateWinner)
        {
            return baseName + " (winner)";
        }

        return entry.IsShadowed ? baseName + " (shadowed)" : baseName;
    }

    public void Refresh()
    {
        // Keep the template-derived name; only refresh the duplicate suffix and
        // mutable flags (the old code reset DisplayName to the file name).
        DisplayName = ComposeDisplayName(_baseDisplayName, Entry);
        Origin = Entry.Origin;
        DuplicateDisplay = DuplicateLabel(Entry);
        this.RaisePropertyChanged(nameof(DuplicateTooltip));
        this.RaisePropertyChanged(nameof(HasDuplicates));
        this.RaisePropertyChanged(nameof(ShowBadge));
        this.RaisePropertyChanged(nameof(HasConflict));
        this.RaisePropertyChanged(nameof(IsWinner));
        IsShadowed = Entry.IsShadowed;
        IsModified = Entry.File.HasPendingEdits;
        this.RaisePropertyChanged(nameof(AccessibleName));
    }

    private static string DuplicateDetails(GameEntry entry) =>
        entry.LocationSummary.Length == 0 ? entry.DuplicateSummary :
        entry.DuplicateSummary.Length == 0 ? entry.LocationSummary :
        $"{entry.DuplicateSummary}\n{entry.LocationSummary}";

    private static string DuplicateLabel(GameEntry entry)
    {
        string contents = entry.IdenticalFileCount > 1
            ? $"{entry.IdenticalFileCount} identical"
            : string.Empty;
        if (entry.DuplicateCount == 1) return contents;

        string role = entry.IsShadowed ? "shadowed" : "winner";
        string label = entry.HasConflict ? $"{role} ({entry.DuplicateCount}) · conflict" : $"{role} ({entry.DuplicateCount})";
        return contents.Length == 0 ? label : $"{label} · {contents}";
    }
}

/// <summary>Computed row values; a null part was not requested.</summary>
internal sealed record RowValues(
    IReadOnlyDictionary<string, string>? Columns, string? EntryName, RowIssues? Issues, string? Shadow,
    IReadOnlyList<(string Field, string Value)> Duplicates);

/// <summary>What the grid shows about a row's diagnostics, plus the issues
/// themselves so the whole-profile diagnostics list (AUD-01) can reuse the
/// background checks instead of scanning again.</summary>
internal sealed record RowIssues(string Badge, bool HasInformation, bool HasMajor, string MajorTooltip, string SortKey,
    IReadOnlyList<DiagnosticIssue> Issues)
{
    public static readonly RowIssues None = new(string.Empty, false, false, string.Empty, "0", []);

    public static RowIssues From(IReadOnlyList<DiagnosticIssue> diagnostics)
    {
        if (diagnostics.Count == 0) return None;
        var issues = diagnostics.Where(i => i.Severity != DiagnosticSeverity.Information).ToList();
        int errors = issues.Count(i => i.Severity == DiagnosticSeverity.Error);
        var major = issues.Where(i => i.IsMajor).ToList();
        return new RowIssues(
            errors > 0 ? $"{errors}!" : issues.Count > 0 ? "!" : string.Empty,
            issues.Count < diagnostics.Count,
            major.Count > 0,
            string.Join("\n", major.Select(i => $"{i.Location} ({i.Code}): {i.Message}")),
            (-(major.Count * 1_000_000_000L + errors * 100_000L + issues.Count - errors))
                .ToString(System.Globalization.CultureInfo.InvariantCulture),
            diagnostics);
    }
}
