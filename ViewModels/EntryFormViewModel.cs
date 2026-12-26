using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

/// <summary>
/// Template-driven form for one entry (plan §M2): sections become tabs, fields
/// get per-type editors, blockList templates (WeaponInfoN/ForceInfoN) become
/// instance lists. All edits commit through FaDocument so untouched tokens
/// round-trip byte-exactly. The raw-text editor stays available as a second tab.
/// </summary>
public sealed partial class EntryFormViewModel : ViewModelBase
{
    private readonly GameFile _file;
    private readonly FormatTemplate _template;
    private readonly EnumDataService _enums;
    private readonly AssetIndex _assets;
    private readonly Action _changed;
    private readonly MapLink? _mapLinks;
    private readonly GameProfile? _profile;
    private readonly Func<GameFile, Task>? _openFile;
    private readonly FaBlockToken? _targetBlock;

    public EntryFormViewModel(
        GameFile file,
        FormatTemplate template,
        EnumDataService enums,
        AssetIndex assets,
        Action changed,
        MapLink? mapLinks = null,
        GameProfile? profile = null,
        Func<GameFile, Task>? openFile = null,
        FaBlockToken? targetBlock = null,
        string? blockPath = null,
        int blockIndex = -1)
    {
        _file = file;
        _template = template;
        _enums = profile == null ? enums : enums.ForGame(profile.Kind);
        _assets = assets;
        _changed = changed;
        _mapLinks = mapLinks;
        _profile = profile;
        _openFile = openFile;
        if (targetBlock == null && template.IsBlockEntries)
        {
            targetBlock = ResolveBlock(file, blockPath, blockIndex);
        }

        _targetBlock = targetBlock;
        BlockPath = blockPath ?? (targetBlock is { Key.Length: > 0 } block ? block.Key : null);

        FileName = file.FileName;
        AllTabs = [];
        Sections = [];
        Blocks = [];
        BlockLists = [];
        RawBlockLists = [];

        var maps = mapLinks?.MapsUsingFile(file, file.Document)
                   ?? (IReadOnlyList<string>)Array.Empty<string>();
        UsedByMaps = string.Join(", ", maps);

        RebuildFromDocument();
    }

    private static FaBlockToken? ResolveBlock(GameFile file, string? blockPath, int blockIndex)
    {
        var blocks = file.Document.Tokens
            .OfType<FaBlockToken>()
            .ToList();
        if (blockPath != null)
        {
            if (blockIndex >= 0 && blockIndex < blocks.Count &&
                blocks[blockIndex].Key.Equals(blockPath, StringComparison.OrdinalIgnoreCase))
            {
                return blocks[blockIndex];
            }

            var match = blocks.FirstOrDefault(b => b.Key.Equals(blockPath, StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                return match;
            }
        }
        else if (blockIndex >= 0)
        {
            // Another block must never stand in for one that no longer exists.
            return blockIndex < blocks.Count ? blocks[blockIndex] : null;
        }

        return blocks.FirstOrDefault(b => b.Key.Length > 0) ?? blocks.FirstOrDefault();
    }

    public string FileName { get; }

    /// <summary>For block-entry templates (.npc): the top-level block key this
    /// form edits; null for whole-file entries.</summary>
    public string? BlockPath { get; }

    public FaBlockToken? TargetBlock => _targetBlock;

    /// <summary>Comma-separated maps whose .siege references this entry (directly
    /// for .mbtc/.team, or through a team for .mbch/.scl).</summary>
    public string UsedByMaps { get; }

    public bool HasUsedByMaps => UsedByMaps.Length > 0;

    public string UsedByMapsText => HasUsedByMaps ? $"Used by maps: {UsedByMaps}" : string.Empty;

    public bool ShowRegenerateDescription =>
        _template.Extensions.Contains(".mbch", StringComparer.OrdinalIgnoreCase);

    /// <summary>All form tabs: template sections, single block fields, and blockList instance lists.</summary>
    public ObservableCollection<object> AllTabs { get; }

    private object? _selectedTab;

    /// <summary>Currently displayed form tab (bound by the section strip).</summary>
    public object? SelectedTab
    {
        get => _selectedTab;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedTab, value);
            this.RaisePropertyChanged(nameof(HasSelectedStage));
            this.RaisePropertyChanged(nameof(CanMoveStageUp));
            this.RaisePropertyChanged(nameof(CanMoveStageDown));
        }
    }

    public ObservableCollection<FormSectionViewModel> Sections { get; }

    public ObservableCollection<FormBlockViewModel> Blocks { get; }

    public ObservableCollection<FormBlockListViewModel> BlockLists { get; }

    /// <summary>Raw-text editors for free-form blocks (for example .jkb chat groups).</summary>
    public ObservableCollection<FormRawBlockListViewModel> RawBlockLists { get; }

    /// <summary>Nested class/subclass list editor for classList fields (.mbtc).</summary>
    public FormClassListViewModel? ClassList { get; private set; }

    /// <summary>Icon grid tab derived from <see cref="ClassList"/>.</summary>
    public FormPreviewViewModel? Preview { get; private set; }

    private string _error = string.Empty;
    public string Error
    {
        get => _error;
        private set
        {
            this.RaiseAndSetIfChanged(ref _error, value);
            this.RaisePropertyChanged(nameof(HasFooterMessages));
        }
    }

    /// <summary>True when the footer has a field error or validation summary to show.</summary>
    public bool HasFooterMessages => _error.Length > 0 || _validationSummary.Length > 0;

    public string CharacterCount
    {
        get
        {
            int bytes = MbchValidator.ByteCount(_file.CurrentText);
            int? limit = _template.Extensions.Contains(".mbch", StringComparer.OrdinalIgnoreCase)
                ? MbchValidator.MbchCharacterLimit
                : _template.Extensions.Contains(".scl", StringComparer.OrdinalIgnoreCase)
                    ? MbchValidator.SclCharacterLimit
                    : _template.Extensions.Contains(".team", StringComparer.OrdinalIgnoreCase)
                        ? MbchValidator.TeamCharacterLimit
                        : _template.Extensions.Contains(".siege", StringComparer.OrdinalIgnoreCase)
                            ? MbchValidator.SiegeLimit(_enums)
                            : null;
            return limit.HasValue ? $"{bytes}/{limit.Value} bytes" : $"{bytes} bytes";
        }
    }

    private string _validationSummary = string.Empty;

    /// <summary>File-level validation results (M8): validator issues for the
    /// current document, errors first. Empty when the file is clean.</summary>
    public string ValidationSummary
    {
        get => _validationSummary;
        private set
        {
            bool changed = !string.Equals(_validationSummary, value, StringComparison.Ordinal);
            this.RaiseAndSetIfChanged(ref _validationSummary, value);
            this.RaisePropertyChanged(nameof(HasFooterMessages));
            if (changed)
            {
                this.RaisePropertyChanged(nameof(HasValidationIssuesWithoutErrors));
            }
        }
    }

    private bool _validationHasErrors;

    /// <summary>True when the validation summary contains hard errors.</summary>
    public bool ValidationHasErrors
    {
        get => _validationHasErrors;
        private set => this.RaiseAndSetIfChanged(ref _validationHasErrors, value);
    }

    /// <summary>True when there are validation warnings but no hard errors.</summary>
    public bool HasValidationIssuesWithoutErrors => ValidationSummary.Length > 0 && !ValidationHasErrors;

    /// <summary>Runs the template validator over the current document.</summary>
    private void RefreshValidation()
    {
        var issues = MbchValidator.Validate(
            _file.Document, _template, _enums, _file.Document.Serialize(), _targetBlock);
        var parts = issues
            .OrderByDescending(i => i.IsMajor).ThenByDescending(i => i.IsError)
            .Select(i => (i.IsMajor ? "MAJOR " : i.IsError ? "ERROR " : "warning ") + i.Field + ": " + i.Message);
        ValidationSummary = string.Join(Environment.NewLine, parts);
        ValidationHasErrors = issues.Any(i => i.IsError);
        this.RaisePropertyChanged(nameof(HasValidationIssuesWithoutErrors));
    }

    /// <summary>Applies every field editor's content into the document.</summary>
    public void Commit()
    {
        var document = _file.Document;
        // Raw edits can replace the document before a previous editor loses focus.
        if (_template.IsBlockEntries && _targetBlock != null && !document.Tokens.Contains(_targetBlock))
        {
            return;
        }

        string? blockKey = _template.IsBlockEntries
            ? _targetBlock?.Key
            : _template.HeaderBlock;
        RefreshVehicleFields();
        bool changed = false;
        string? firstError = null;

        foreach (var tab in AllTabs)
        {
            switch (tab)
            {
                case FormSectionViewModel section:
                    foreach (var field in section.Fields)
                    {
                        changed |= field.Commit(document, blockKey, _enums, _targetBlock);
                        if (firstError == null && field.Error.Length > 0)
                        {
                            firstError = $"{field.Label}: {field.Error}";
                        }
                    }

                    break;

                case FormBlockViewModel block:
                    changed |= block.Commit(document, _enums);
                    if (firstError == null)
                    {
                        firstError = FindBlockError(block);
                    }

                    break;

                case FormBlockListViewModel blockList:
                    changed |= blockList.Commit(document, _enums);
                    if (firstError == null)
                    {
                        firstError = FindBlockListError(string.Empty, blockList);
                    }

                    break;

                case FormRawBlockListViewModel rawBlockList:
                    changed |= rawBlockList.Commit(document);
                    break;

                case FormClassListViewModel classList:
                    changed |= classList.Commit(document, _enums);
                    foreach (var classItem in classList.Classes)
                    {
                        if (firstError == null && classItem.Error.Length > 0)
                        {
                            firstError = $"{classItem.Title}: {classItem.Error}";
                        }

                        foreach (var subclass in classItem.Subclasses)
                        {
                            if (firstError == null && subclass.Error.Length > 0)
                            {
                                firstError = $"{classItem.Title} / {subclass.Title}: {subclass.Error}";
                            }
                        }
                    }

                    break;
            }
        }

        if (changed)
        {
            _file.MarkEdited();
            _changed();
        }

        // The character readout is computed from CurrentText; commit may have
        // changed it without a rebuild.
        this.RaisePropertyChanged(nameof(CharacterCount));
        RefreshValidation();
        Error = firstError ?? string.Empty;
    }

    private static string? FindBlockError(FormBlockViewModel block)
    {
        foreach (var field in block.Fields)
        {
            if (field.Error.Length > 0)
            {
                return $"{block.Title} / {field.Label}: {field.Error}";
            }
        }

        foreach (var list in block.BlockLists)
        {
            if (FindBlockListError(block.Title, list) is { } error)
            {
                return error;
            }
        }

        return null;
    }

    private static string? FindBlockListError(string prefix, FormBlockListViewModel blockList)
    {
        foreach (var instance in blockList.Instances)
        {
            string location = prefix.Length == 0 ? instance.Title : $"{prefix} / {instance.Title}";
            foreach (var field in instance.Fields)
            {
                if (field.Error.Length > 0)
                {
                    return $"{location} / {field.Label}: {field.Error}";
                }
            }

            foreach (var child in instance.BlockLists)
            {
                if (FindBlockListError(location, child) is { } error)
                {
                    return error;
                }
            }
        }

        return null;
    }

    /// <summary>Re-applies the description generator (feature 15).</summary>
    public void RegenerateDescription()
    {
        if (!ShowRegenerateDescription)
        {
            return;
        }

        var document = _file.Document;
        string generated = DescriptionGenerator.Generate(document, _enums);
        document.SetValue(null, "description", generated, quoted: true);
        _file.MarkEdited();
        _changed();
        RebuildFromDocument();
    }

    /// <summary>Rebuilds all editors from the document (after raw edits or block changes).</summary>
    public void RebuildFromDocument()
    {
        Sections.Clear();
        Blocks.Clear();
        BlockLists.Clear();
        RawBlockLists.Clear();
        ClassList = null;
        Preview = null;
        AllTabs.Clear();
        BuildSections(_file.Document);
        BuildBlocks(_file.Document);
        BuildClassLists(_file.Document);
        BuildBlockLists(_file.Document);
        BuildRawBlockLists();
        BuildPreview();
        SelectedTab = AllTabs.FirstOrDefault();
        this.RaisePropertyChanged(nameof(CharacterCount));
        RefreshValidation();
        EvaluateVisibility();
        RefreshVehicleFields();
    }

    private void RefreshVehicleFields()
    {
        if (_file.Extension != ".veh" || _profile == null) return;
        var tags = _profile.Vehicles.Resolve(FindFieldValue("model") ?? "",
            string.Equals(FindFieldValue("type"), "VH_FIGHTER", StringComparison.OrdinalIgnoreCase));
        foreach (var field in Sections.SelectMany(section => section.Fields))
        {
            field.TagRestriction = tags.Requirement(field.Key, field.Value.Trim());
            field.CanEdit = tags.Requirement(field.Key, "") == null;
            if (field.Key.Equals("model", StringComparison.OrdinalIgnoreCase) || VehicleTags.IsWeaponSlot(field.Key, out _))
            {
                string note = tags.FieldNote(field.Key) ?? "";
                if (field.Note != note) field.Note = note;
            }
        }
    }

    // ---- Conditional visibility (M10) -----------------------------------------

    private void HookField(FieldViewModel field, ObservableCollection<FieldViewModel>? siblings = null)
    {
        field.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FieldViewModel.Value))
            {
                if (siblings != null && field.FieldTemplate is { Type: "directive", PerOccurrence: true }
                    && !string.IsNullOrWhiteSpace(field.Value))
                {
                    var matching = siblings.Where(f => f.FieldTemplate == field.FieldTemplate).ToList();
                    if (matching.LastOrDefault() == field)
                    {
                        var next = new TextFieldViewModel(field.FieldTemplate, "", field.IsTopLevel, _changed);
                        next.BindOccurrence(null, matching.Count + 1);
                        HookField(next, siblings);
                        siblings.Insert(siblings.IndexOf(field) + 1, next);
                    }
                }
                EvaluateVisibility();
                if (_file.Extension == ".veh") RefreshVehicleFields();
            }
            else if (e.PropertyName == nameof(FieldViewModel.IsDirty))
            {
                // The first edit raises Value before the field counts as dirty.
                RefreshResourceRates();
            }
        };
    }

    /// <summary>Re-evaluates every field's visibility rule. Hidden fields keep
    /// their pending edits and their document values; nothing is committed.</summary>
    private void EvaluateVisibility()
    {
        foreach (var tab in AllTabs)
        {
            switch (tab)
            {
                case FormSectionViewModel section:
                    EvaluateFields(section.Fields);
                    break;

                case FormBlockViewModel block:
                    EvaluateFields(block.Fields);
                    foreach (var list in block.BlockLists)
                    {
                        EvaluateBlockListVisibility(list);
                    }

                    break;

                case FormBlockListViewModel blockList:
                    EvaluateBlockListVisibility(blockList);
                    break;
            }
        }

        RefreshResourceRates();
    }

    private void EvaluateFields(IEnumerable<FieldViewModel> fields)
    {
        foreach (var field in fields)
        {
            field.IsVisible = IsFieldVisible(field);
        }
    }

    private void EvaluateBlockListVisibility(FormBlockListViewModel blockList)
    {
        foreach (var instance in blockList.Instances)
        {
            EvaluateFields(instance.Fields);
            foreach (var child in instance.BlockLists)
            {
                EvaluateBlockListVisibility(child);
            }
        }
    }

    /// <summary>Shows the regeneration rates under the .mbch resource field, including unsaved edits.</summary>
    private void RefreshResourceRates()
    {
        var fields = Sections.SelectMany(s => s.Fields).ToList();
        var resource = fields.FirstOrDefault(f => f.FieldTemplate.EnumRef == "resources");
        if (resource == null)
        {
            return;
        }

        var pending = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields.Where(f => f.IsDirty))
        {
            pending[field.Key] = field.Value;
        }

        var result = ResourceRegeneration.Calculate(_file.Document, _enums, pendingValues: pending);
        resource.Note = ResourceRegeneration.Describe(
            result, _enums, FindFieldValue("isCustomBuild")?.Trim() == "1");
        resource.NoteHelp = "Assumes the default server rate (sv_fps 40). Leaves out temporary effects such as " +
            "poison, being airborne, an active jetpack or cloak, and Rage gained from damage.";
    }

    private bool IsForActiveGame(FieldTemplate template) =>
        template.Games is not { Count: > 0 } games ||
        _profile?.Kind.TemplateId() is { } gameId && games.Contains(gameId, StringComparer.OrdinalIgnoreCase);

    private bool IsFieldVisible(FieldViewModel field)
    {
        if (!IsForActiveGame(field.FieldTemplate))
        {
            return false;
        }

        if (field.FieldTemplate.VisibleWhen != null && !IsConditionMet(field.FieldTemplate.VisibleWhen))
        {
            return false;
        }

        if (field.FieldTemplate.VariantGroup != null && !IsVariantSlotVisible(field))
        {
            return false;
        }

        return true;
    }

    private bool IsConditionMet(FieldVisibilityCondition condition)
    {
        string current = FindFieldValue(condition.Field) ?? string.Empty;
        if (condition.NotEmpty && current.Trim().Length == 0)
        {
            return false;
        }

        if (condition.Empty && current.Trim().Length > 0)
        {
            return false;
        }

        if (condition.Equal != null &&
            !current.Equals(condition.Equal, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (condition.OneOf is { Count: > 0 } &&
            condition.OneOf.All(v => !v.Equals(current, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return true;
    }

    /// <summary>Variant chain rule (M10): slot N of a variant family (model_2 in
    /// group "model") shows only when slot N-1 of the same family is populated;
    /// slot 1 is always visible.</summary>
    private bool IsVariantSlotVisible(FieldViewModel field)
    {
        string group = field.FieldTemplate.VariantGroup!;
        var match = System.Text.RegularExpressions.Regex.Match(
            field.Key, @"^(?<family>.+)_(?<slot>\d+)$");
        if (!match.Success)
        {
            return true; // unnumbered member of the family: always visible
        }

        if (!match.Groups["family"].Value.Equals(group, StringComparison.OrdinalIgnoreCase))
        {
            return true; // group ids may differ from the field family; no chaining
        }

        int slot = int.Parse(match.Groups["slot"].Value, System.Globalization.CultureInfo.InvariantCulture);
        if (slot <= 1)
        {
            return true;
        }

        string previousKey = $"{match.Groups["family"].Value}_{slot - 1}";
        return (FindFieldValue(previousKey) ?? string.Empty).Trim().Length > 0;
    }

    private List<FaToken>? HeaderScope(FaDocument document)
    {
        if (_template.IsBlockEntries)
        {
            return _targetBlock?.Children;
        }

        return _template.IsTopLevel
            ? document.Tokens
            : document.FindBlock(_template.HeaderBlock!)?.Children;
    }

    /// <summary>Looks up another field's current value: live editor values first
    /// (so the rule follows unsaved edits), then the document.</summary>
    private string? FindFieldValue(string fieldKey)
    {
        foreach (var tab in AllTabs)
        {
            switch (tab)
            {
                case FormSectionViewModel section:
                {
                    var field = section.Fields.FirstOrDefault(f =>
                        f.Key.Equals(fieldKey, StringComparison.OrdinalIgnoreCase));
                    if (field != null)
                    {
                        return field.Value;
                    }

                    break;
                }

                case FormBlockViewModel block:
                {
                    var field = block.Fields.FirstOrDefault(f =>
                        f.Key.Equals(fieldKey, StringComparison.OrdinalIgnoreCase));
                    if (field != null)
                    {
                        return field.Value;
                    }

                    break;
                }

                case FormBlockListViewModel blockList:
                {
                    foreach (var instance in blockList.Instances)
                    {
                        var field = instance.Fields.FirstOrDefault(f =>
                            f.Key.Equals(fieldKey, StringComparison.OrdinalIgnoreCase));
                        if (field != null)
                        {
                            return field.Value;
                        }
                    }

                    break;
                }
            }
        }

        List<FaToken>? scope = HeaderScope(_file.Document);
        return scope == null ? null : FaDocument.FindEffective(scope, fieldKey, _template.LastValueWins)?.Value;
    }

    private void BuildSections(FaDocument document)
    {
        List<FaToken>? headerScope = HeaderScope(document);
        if (headerScope == null)
        {
            return;
        }

        foreach (var sectionTemplate in _template.Sections)
        {
            var section = new FormSectionViewModel(sectionTemplate.Title);
            foreach (string fieldName in sectionTemplate.Fields)
            {
                if (!_template.ScalarFieldsByName.TryGetValue(fieldName, out var fieldTemplate))
                {
                    continue;
                }

                bool isTopLevel = !_template.IsBlockEntries &&
                    (_template.IsTopLevel || fieldTemplate.Type == "multilineString");
                List<FaToken>? scope = isTopLevel ? document.Tokens : headerScope;
                foreach (var created in FormFieldBinding.CreateFields(scope, fieldTemplate, _enums, _assets, isTopLevel, _changed,
                             _template.LastValueWins))
                {
                    HookField(created, section.Fields);
                    section.Fields.Add(created);
                }
            }

            if (_template.Extensions.Contains(".mbch", StringComparer.OrdinalIgnoreCase) &&
                sectionTemplate.Title.Equals("Identity", StringComparison.OrdinalIgnoreCase))
            {
                PopulateRelatedTeamFiles(section, ".mbtc");
                PopulateRelatedSiegeFiles(section);
            }
            else if (_template.Extensions.Contains(".scl", StringComparer.OrdinalIgnoreCase) &&
                     sectionTemplate.Title.Equals("Identity", StringComparison.OrdinalIgnoreCase))
            {
                PopulateRelatedTeamFiles(section, ".team");
                PopulateRelatedSiegeFiles(section);
            }
            else if ((_template.Extensions.Contains(".mbtc", StringComparer.OrdinalIgnoreCase) ||
                      _template.Extensions.Contains(".team", StringComparer.OrdinalIgnoreCase)) &&
                     sectionTemplate.Title.Equals("Team", StringComparison.OrdinalIgnoreCase))
            {
                PopulateRelatedSiegeFiles(section);
            }

            if (section.Fields.Count > 0 ||
                section.RelatedFiles.Count > 0 ||
                section.RelatedSiegeFiles.Count > 0)
            {
                Sections.Add(section);
                AllTabs.Add(section);
            }
        }
    }

    private void PopulateRelatedTeamFiles(FormSectionViewModel section, string extension)
    {
        if (_profile == null)
        {
            return;
        }

        foreach (var teamFile in FindTeamFilesReferencing(_file, extension))
        {
            var target = teamFile;
            section.RelatedFiles.Add(new FormRelatedFileViewModel(
                target,
                () => _openFile != null ? _openFile(target) : Task.CompletedTask));
        }
    }

    private void PopulateRelatedSiegeFiles(FormSectionViewModel section)
    {
        if (_profile == null)
        {
            return;
        }

        foreach (var siegeFile in FindSiegeFilesUsing(_file))
        {
            var target = siegeFile;
            section.RelatedSiegeFiles.Add(new FormRelatedFileViewModel(
                target,
                () => _openFile != null ? _openFile(target) : Task.CompletedTask));
        }
    }

    private List<GameFile> FindSiegeFilesUsing(GameFile targetFile)
    {
        if (_profile == null)
        {
            return [];
        }

        var links = _mapLinks ?? _profile.MapLinks;
        var mapNames = links.MapsUsingFile(targetFile, targetFile.Document);
        if (mapNames.Count == 0)
        {
            return [];
        }

        var wanted = new HashSet<string>(mapNames, StringComparer.OrdinalIgnoreCase);
        var entries = _profile.BuildEntries();
        return entries
            .Where(e => e.Extension.Equals(".siege", StringComparison.OrdinalIgnoreCase) &&
                        wanted.Contains(Path.GetFileNameWithoutExtension(e.File.EntryPath)))
            .OrderBy(e => e.IsShadowed ? 1 : 0)
            .ThenBy(e => e.File.FileName, StringComparer.OrdinalIgnoreCase)
            .GroupBy(e => e.File.NormalizedPath, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First().File)
            .OrderBy(f => f.FileName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private List<GameFile> FindTeamFilesReferencing(GameFile classFile, string extension)
    {
        if (_profile == null)
        {
            return [];
        }

        var aliases = MapLink.FileAliases(classFile, classFile.Document);
        if (aliases.Count == 0)
        {
            return [];
        }

        var entries = _profile.BuildEntries();
        return entries
            .Where(e => e.Extension.Equals(extension, StringComparison.OrdinalIgnoreCase) &&
                        TeamReferencesClass(e.File.Document, aliases))
            .OrderBy(e => e.IsShadowed ? 1 : 0)
            .ThenBy(e => e.File.FileName, StringComparer.OrdinalIgnoreCase)
            .GroupBy(e => e.File.NormalizedPath, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First().File)
            .OrderBy(f => f.FileName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool TeamReferencesClass(FaDocument document, IReadOnlyList<string> aliases)
    {
        static bool Matches(FaKeyValueToken token, IReadOnlyList<string> names)
        {
            string value = token.Value.Trim();
            return value.Length > 0 &&
                   names.Any(name => value.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        var classes = document.Tokens.OfType<FaBlockToken>()
            .FirstOrDefault(b => b.Key.Equals("Classes", StringComparison.OrdinalIgnoreCase));
        if (classes != null &&
            classes.Children.OfType<FaKeyValueToken>().Any(kv =>
                kv.Key.StartsWith("class", StringComparison.OrdinalIgnoreCase) && Matches(kv, aliases)))
        {
            return true;
        }

        foreach (var block in document.Tokens.OfType<FaBlockToken>()
                     .Where(b => b.Key.StartsWith("SubclassesForClass", StringComparison.OrdinalIgnoreCase)))
        {
            if (block.Children.OfType<FaKeyValueToken>().Any(kv =>
                    kv.Key.StartsWith("subclass", StringComparison.OrdinalIgnoreCase) && Matches(kv, aliases)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Opens a class file matching the given class name or alias:
    /// .mbch for MB2 teams, .scl for JA siege teams.</summary>
    public async Task<bool> OpenClassInFormAsync(string? className)
    {
        if (_profile == null || _openFile == null || string.IsNullOrWhiteSpace(className))
        {
            return false;
        }

        string extension = _template.Extensions.Contains(".team", StringComparer.OrdinalIgnoreCase) ||
                           _template.Extensions.Contains(".scl", StringComparer.OrdinalIgnoreCase)
            ? ".scl"
            : ".mbch";
        string target = className.Trim();
        var match = _profile.BuildEntries()
            .Where(e => e.Extension.Equals(extension, StringComparison.OrdinalIgnoreCase) &&
                        ClassFileMatches(e.File, target))
            .OrderBy(e => e.IsShadowed ? 1 : 0)
            .Select(e => e.File)
            .FirstOrDefault();
        if (match == null)
        {
            return false;
        }

        await _openFile(match);
        return true;
    }

    private static bool ClassFileMatches(GameFile file, string className)
    {
        string stem = Path.GetFileNameWithoutExtension(file.FileName);
        if (stem.Equals(className, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        try
        {
            return MapLink.FileAliases(file, file.Document)
                .Any(alias => alias.Equals(className, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void BuildBlocks(FaDocument document)
    {
        foreach (var blockTemplate in _template.Fields.Where(f =>
                     (f.Type is "block" or "anonymousBlocks") && IsForActiveGame(f)))
        {
            if (blockTemplate.Type == "anonymousBlocks")
            {
                int index = 0;
                foreach (var child in (HeaderScope(document) ?? []).OfType<FaBlockToken>().Where(b => b.IsAnonymous))
                {
                    AddTab(new FormBlockViewModel(_file, child, blockTemplate, _enums, _assets, _changed, ++index,
                        _template.LastValueWins));
                }
                continue;
            }

            string blockName = blockTemplate.BlockName ?? blockTemplate.Field;
            var block = document.Tokens
                .OfType<FaBlockToken>()
                .FirstOrDefault(b => b.Key.Equals(blockName, StringComparison.OrdinalIgnoreCase));
            if (block == null)
            {
                continue;
            }

            AddTab(new FormBlockViewModel(_file, block, blockTemplate, _enums, _assets, _changed,
                lastWins: _template.LastValueWins));

        }

        void AddTab(FormBlockViewModel vm)
        {
            foreach (var field in vm.Fields)
            {
                HookField(field, vm.Fields);
            }

            foreach (var list in vm.BlockLists)
            {
                HookBlockList(list);
            }

            Blocks.Add(vm);
            AllTabs.Add(vm);
        }
    }

    private void BuildClassLists(FaDocument document)
    {
        foreach (var classTemplate in _template.Fields.Where(f => f.Type == "classList"))
        {
            var vm = new FormClassListViewModel(
                _file, classTemplate, _template, _assets, _changed, OpenClassInFormAsync);
            vm.DocumentChanged += OnClassListChanged;
            ClassList = vm;
            AllTabs.Add(vm);
        }
    }

    private void OnClassListChanged()
    {
        this.RaisePropertyChanged(nameof(CharacterCount));
        RefreshValidation();
        Preview?.Refresh(ClassList);
    }

    private void BuildPreview()
    {
        if (ClassList == null)
        {
            return;
        }

        Preview = new FormPreviewViewModel(new ClassIconResolver(_profile), OpenClassInFormAsync);
        Preview.Refresh(ClassList);
        AllTabs.Add(Preview);
    }

    private void BuildBlockLists(FaDocument document)
    {
        foreach (var blockList in _template.Fields.Where(f =>
                     f.Type == "blockList" && !f.HideInForm && IsForActiveGame(f)))
        {
            var vm = new FormBlockListViewModel(_file, blockList, _enums, _assets, _changed,
                lastWins: _template.LastValueWins);
            HookBlockList(vm);
            BlockLists.Add(vm);
            AllTabs.Add(vm);
        }
    }

    private void HookBlockList(FormBlockListViewModel blockList)
    {
        foreach (var instance in blockList.Instances)
        {
            HookInstance(instance);
        }

        blockList.InstanceAdded += HookInstance;
    }

    private void HookInstance(FormBlockInstanceViewModel instance)
    {
        foreach (var field in instance.Fields)
        {
            HookField(field);
        }

        foreach (var child in instance.BlockLists)
        {
            HookBlockList(child);
        }
    }

    private void BuildRawBlockLists()
    {
        foreach (var rawBlockList in _template.Fields.Where(f => f.Type == "rawBlockList" && !f.HideInForm))
        {
            var vm = new FormRawBlockListViewModel(_file, rawBlockList);
            if (vm.Blocks.Count == 0)
            {
                continue;
            }

            RawBlockLists.Add(vm);
            AllTabs.Add(vm);
        }
    }
}

public sealed class FormSectionViewModel
{
    public FormSectionViewModel(string title)
    {
        Title = title;
        Fields = [];
        RelatedFiles = [];
        RelatedSiegeFiles = [];
    }

    public string Title { get; }

    public ObservableCollection<FieldViewModel> Fields { get; }

    public ObservableCollection<FormRelatedFileViewModel> RelatedFiles { get; }

    public bool HasRelatedFiles => RelatedFiles.Count > 0;

    public ObservableCollection<FormRelatedFileViewModel> RelatedSiegeFiles { get; }

    public bool HasRelatedSiegeFiles => RelatedSiegeFiles.Count > 0;
}

/// <summary>Clickable linked file shown in a form section (for example an .mbtc
/// that references the current .mbch class).</summary>
public sealed class FormRelatedFileViewModel : ViewModelBase
{
    private readonly Func<Task> _open;

    public FormRelatedFileViewModel(GameFile file, Func<Task> open)
    {
        File = file;
        Title = file.FileName;
        _open = open;
        OpenCommand = ReactiveCommand.CreateFromTask(OpenAsync);
    }

    public GameFile File { get; }
    public string Title { get; }
    public ReactiveCommand<RxVoid, RxVoid> OpenCommand { get; }

    public Task OpenAsync() => _open();
}
