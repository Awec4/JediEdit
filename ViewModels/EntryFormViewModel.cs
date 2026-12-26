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

/// <summary>Reads a template field's authored value from a scope. Repeated-key
/// fields (.npc `weapon` / `saberStyle`) expose all authored lines joined with
/// `|` so existing checkbox-list editors can bind them.</summary>
internal static class FormFieldBinding
{
    public static IEnumerable<FieldViewModel> CreateFields(List<FaToken> scope, FieldTemplate field,
        EnumDataService enums, AssetIndex assets, bool isTopLevel, Action changed, bool lastWins)
    {
        if (!field.PerOccurrence)
        {
            var single = FieldViewModelFactory.Create(
                field, ReadValue(scope, field, lastWins), enums, assets, isTopLevel, changed);
            single.LastValueWins = lastWins;
            yield return single;
            yield break;
        }

        int occurrence = 0;
        foreach (var token in scope.OfType<FaKeyValueToken>().Where(t =>
                     t.Key.Equals(field.Field, StringComparison.OrdinalIgnoreCase)))
        {
            var editor = FieldViewModelFactory.Create(field, token.Value, enums, assets, isTopLevel, changed);
            editor.BindOccurrence(token, ++occurrence);
            yield return editor;
        }
        if (field.Type == "directive")
        {
            var next = new TextFieldViewModel(field, "", isTopLevel, changed);
            next.BindOccurrence(null, ++occurrence);
            yield return next;
        }
    }

    public static string ReadValue(IReadOnlyCollection<FaToken> scope, FieldTemplate field, bool lastWins)
    {
        var tokens = scope
            .OfType<FaKeyValueToken>()
            .Where(t => t.Key.Equals(field.Field, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (field.Type == "presence") return tokens.Count > 0 ? "1" : "0";
        if (field.Repeated)
        {
            return string.Join("|", tokens.Select(t => t.Value));
        }

        return FaDocument.FindEffective(scope, field.Field, lastWins)?.Value ?? field.Default ?? string.Empty;
    }
}

/// <summary>Base class for one field editor; commits through FaDocument.</summary>
public abstract class FieldViewModel : ViewModelBase
{
    private bool _initialized;

    protected FieldViewModel(FieldTemplate template, string value, bool isTopLevel, Action changed)
    {
        FieldTemplate = template;
        Key = template.Field;
        Label = template.Label;
        IsTopLevel = isTopLevel;
        _value = value;
        ChangedCallback = changed;
    }

    public FieldTemplate FieldTemplate { get; }
    public string Key { get; }
    public string Label { get; private set; }
    private FaKeyValueToken? _occurrence;

    internal void BindOccurrence(FaKeyValueToken? token, int number)
    {
        _occurrence = token;
        Label = $"{Label} {number}";
    }
    public bool IsTopLevel { get; }

    /// <summary>Which duplicate of the key this editor shows and changes.</summary>
    internal bool LastValueWins { get; set; }

    protected Action ChangedCallback { get; }

    private string _value;
    public string Value
    {
        get => _value;
        set
        {
            if (string.Equals(_value, value, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _value, value);
            if (_initialized)
            {
                IsDirty = true;
            }
        }
    }

    private bool _isDirty;

    /// <summary>True once the user (or a generator) changed this editor after load.
    /// Commit only touches dirty fields so merely browsing the form never writes.</summary>
    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isDirty, value);
            this.RaisePropertyChanged(nameof(AccessibleHelp));
        }
    }

    /// <summary>Called by subclasses at the end of their constructor: editor values
    /// assigned during construction are not user edits.</summary>
    protected void EndInit() => _initialized = true;

    private bool _canEdit = true;
    public bool CanEdit
    {
        get => _canEdit;
        internal set => this.RaiseAndSetIfChanged(ref _canEdit, value);
    }

    private string? _tagRestriction;
    public string? TagRestriction
    {
        get => _tagRestriction;
        internal set
        {
            this.RaiseAndSetIfChanged(ref _tagRestriction, value);
            this.RaisePropertyChanged(nameof(AccessibleHelp));
        }
    }

    private string _error = string.Empty;
    public string Error
    {
        get => _error;
        set
        {
            bool changed = !string.Equals(_error, value, StringComparison.Ordinal);
            this.RaiseAndSetIfChanged(ref _error, value);
            if (changed)
            {
                this.RaisePropertyChanged(nameof(HasError));
                this.RaisePropertyChanged(nameof(AccessibleHelp));
            }
        }
    }

    /// <summary>True when the field has a validation error (drives the error
    /// visual state in the form pane, M8).</summary>
    public bool HasError => _error.Length > 0;

    private string _note = string.Empty;

    /// <summary>Read-only information shown below the editor.</summary>
    public string Note
    {
        get => _note;
        set
        {
            this.RaiseAndSetIfChanged(ref _note, value);
            this.RaisePropertyChanged(nameof(HasNote));
            this.RaisePropertyChanged(nameof(AccessibleHelp));
        }
    }

    public bool HasNote => _note.Length > 0;

    /// <summary>Tooltip for <see cref="Note"/>.</summary>
    public string? NoteHelp { get; set; }

    private bool _isVisible = true;

    /// <summary>Conditional visibility (M10): fields with a visibleWhen rule or a
    /// variant slot rule are hidden from the form while the rule does not hold.
    /// Hidden fields keep their pending edits and document values.</summary>
    public bool IsVisible
    {
        get => _isVisible;
        set => this.RaiseAndSetIfChanged(ref _isVisible, value);
    }

    public string AccessibleName => string.IsNullOrWhiteSpace(Label) ? Key : Label;

    public string AccessibleHelp =>
        AccessibleText.Help(IsDirty, Error, TagRestriction, Note, FieldTemplate.Description);

    public abstract string EditorKind { get; }

    /// <summary>Converts the editor value to the text stored in the document.
    /// Enum fields with <see cref="FieldTemplate.StoreEnumIndex"/> write the
    /// selected option's index instead of its token.</summary>
    protected virtual string CommitValue(EnumDataService enums) => Value;

    /// <summary>Applies the editor value; returns true when the document changed.</summary>
    public virtual bool Commit(
        FaDocument document, string? blockKey, EnumDataService enums, FaBlockToken? targetBlock = null)
    {
        if (!IsDirty)
        {
            Error = string.Empty;
            return false;
        }

        if (TagRestriction != null && !string.IsNullOrWhiteSpace(Value))
        {
            Error = TagRestriction;
            return false;
        }

        // Reads, writes and removals must all resolve to the same scope.
        blockKey = IsTopLevel ? null : blockKey ?? targetBlock?.Key ?? "ClassInfo";
        string commitValue = CommitValue(enums);

        // A raw double quote would terminate a quoted FA value and corrupt the
        // token stream, and the game parser has no portable escape syntax.
        // Reject it before it reaches the document.
        if (commitValue.Contains('"'))
        {
            Error = "Value cannot contain a double quote (\").";
            return false;
        }

        if (FieldTemplate.Type is "directive" or "presence" && targetBlock != null)
        {
            return CommitDirective(targetBlock);
        }

        if (_occurrence != null)
        {
            if (ScopeTokens(document, blockKey, targetBlock)?.Contains(_occurrence) != true)
                return false;

            Error = MbchValidator.ValidateValue(Key, commitValue, FieldTemplate, enums)?.Message ?? string.Empty;
            if (string.Equals(_occurrence.Value, commitValue, StringComparison.Ordinal)) return false;
            _occurrence.SetValue(commitValue, _occurrence.IsValueQuoted);
            return true;
        }

        if (FieldTemplate.Repeated)
        {
            return CommitRepeated(document, blockKey, enums, targetBlock);
        }

        var original = FindToken(document, blockKey, targetBlock)?.Value;
        if (string.Equals(original, commitValue, StringComparison.Ordinal))
        {
            // The user typed and reverted (or re-committed an already-written
            // value). The document is unchanged, but its validation state must
            // still be reported: an invalid value already written stays invalid
            // on subsequent commits until the user fixes it.
            var existingIssue = MbchValidator.ValidateValue(Key, commitValue, FieldTemplate, enums);
            Error = existingIssue?.Message ?? string.Empty;
            return false;
        }

        // Never append keys that exist nowhere in the file and have no content.
        if (original == null && string.IsNullOrWhiteSpace(commitValue))
        {
            Error = string.Empty;
            return false;
        }

        bool quoted = ResolveQuotes(document, blockKey, targetBlock);
        if (string.IsNullOrWhiteSpace(commitValue) && (!quoted || !IsTextType(FieldTemplate.Type)))
        {
            // The class parsers skip line breaks before a value, so a bare key would
            // take the next line as its value. Clearing the field unsets the key.
            Error = string.Empty;
            // All occurrences go, so that no shadowed line takes over.
            return document.RemoveValueAll(blockKey, Key, targetBlock) > 0;
        }

        document.SetValue(blockKey, Key, commitValue, quoted, targetBlock, FieldTemplate.Leading, LastValueWins);
        var issue = MbchValidator.ValidateValue(Key, commitValue, FieldTemplate, enums);
        Error = issue?.Message ?? string.Empty;
        return true;
    }

    private bool CommitDirective(FaBlockToken block)
    {
        Error = string.Empty;
        var token = FieldTemplate.PerOccurrence
            ? _occurrence
            : FaDocument.FindEffective(block.Children, Key, LastValueWins);
        if (token != null && !block.Children.Contains(token)) return false;
        bool flag = FieldTemplate.Type == "presence";
        if (flag ? Value != "1" : string.IsNullOrWhiteSpace(Value))
        {
            if (token == null) return false;
            FaDocument.RemoveLine(block.Children, block.Children.IndexOf(token));
            _occurrence = null;
            // A later focus change must not remove another line with the same key.
            IsDirty = false;
            return true;
        }

        if (token != null && (flag || token.Value == Value)) return false;
        if (!flag && (Value.IndexOfAny(['{', '}', '\r', '\n']) >= 0 || Value.Contains("//")))
        {
            Error = "Enter one directive value without braces or comments.";
            return false;
        }
        if (token == null)
            _occurrence = block.InsertDirective(Key, flag ? "" : Value);
        else
            token.SetValue(Value, token.IsValueQuoted);
        return true;
    }

    private bool CommitRepeated(
        FaDocument document, string? blockKey, EnumDataService enums, FaBlockToken? targetBlock)
    {
        var scope = ScopeTokens(document, blockKey, targetBlock);
        if (scope == null)
        {
            Error = "The target block no longer exists.";
            return false;
        }

        var existing = scope.OfType<FaKeyValueToken>()
            .Where(t => t.Key.Equals(Key, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var desired = Value
            .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        bool changed = existing.Count != desired.Count;
        if (!changed)
        {
            for (int i = 0; i < desired.Count; i++)
            {
                if (!string.Equals(existing[i].Value, desired[i], StringComparison.Ordinal))
                {
                    changed = true;
                    break;
                }
            }
        }

        if (changed)
        {
            for (int i = 0; i < desired.Count; i++)
            {
                if (i < existing.Count)
                {
                    bool quote = existing[i].IsValueQuoted || DefaultQuoting(desired[i]);
                    existing[i].SetValue(desired[i], quote);
                }
                else
                {
                    document.AddValue(blockKey, Key, desired[i], DefaultQuoting(desired[i]), targetBlock);
                }
            }

            for (int i = desired.Count; i < existing.Count; i++)
            {
                document.RemoveToken(blockKey, existing[i], targetBlock);
            }
        }

        var issue = MbchValidator.ValidateValue(Key, Value, FieldTemplate, enums);
        Error = issue?.Message ?? string.Empty;
        return changed;
    }

    private bool DefaultQuoting(string value)
    {
        if (FieldTemplate.Unquoted)
        {
            return false;
        }

        if (FieldTemplate.Quoted ||
            MustQuoteType(FieldTemplate.Type) ||
            (FieldTemplate.Type == "string" && Key.Equals("name", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return FieldTemplate.Type == "string" && RequiresQuoting(value);
    }

    private List<FaToken>? ScopeTokens(FaDocument document, string? blockKey, FaBlockToken? targetBlock)
    {
        if (blockKey == null)
        {
            return document.Tokens;
        }

        return targetBlock?.Children ?? document.FindBlock(blockKey)?.Children;
    }

    private FaKeyValueToken? FindToken(FaDocument document, string? blockKey, FaBlockToken? targetBlock) =>
        ScopeTokens(document, blockKey, targetBlock) is { } scope
            ? FaDocument.FindEffective(scope, Key, LastValueWins)
            : null;

    /// <summary>Chooses quoting for a commit: preserve the authored token's
    /// quoting (e.g. WeaponName "Sharp Claws"), otherwise use the template hint
    /// or the field type's required quoting. New unquoted string values that
    /// contain whitespace/comment markers are quoted so they stay one token.</summary>
    private bool ResolveQuotes(FaDocument document, string? blockKey, FaBlockToken? targetBlock = null)
    {
        var existing = FindToken(document, blockKey, targetBlock);
        if (existing?.IsValueQuoted == true)
        {
            return true;
        }

        if (FieldTemplate.Unquoted)
        {
            return false;
        }

        if (FieldTemplate.Quoted ||
            MustQuoteType(FieldTemplate.Type) ||
            (FieldTemplate.Type == "string" && Key.Equals("name", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return FieldTemplate.Type == "string" && RequiresQuoting(Value);
    }

    private static bool MustQuoteType(string type) =>
        type is "multilineString" or "modelRef" or "skinRef" or "shaderRef"
            or "soundRef" or "effectRef" or "fileRef" or "vector3";

    /// <summary>Types for which the game accepts a quoted blank value.</summary>
    private static bool IsTextType(string type) => type == "string" || MustQuoteType(type);

    private static bool RequiresQuoting(string value)
    {
        if (value.Length == 0)
        {
            return true;
        }

        foreach (char c in value)
        {
            if (char.IsWhiteSpace(c))
            {
                return true;
            }
        }

        return value.StartsWith("//", StringComparison.Ordinal) ||
               value.StartsWith("/*", StringComparison.Ordinal);
    }

}

public static class FieldViewModelFactory
{
    public static FieldViewModel Create(
        FieldTemplate template, string value, EnumDataService enums, AssetIndex assets, bool isTopLevel, Action changed)
    {
        return template.Type switch
        {
            "bool" or "presence" => new BoolFieldViewModel(template, value, isTopLevel, changed),
            "enum" => new EnumFieldViewModel(template, value, enums, isTopLevel, changed),
            "enumFlags" => new FlagsFieldViewModel(template, value, enums, isTopLevel, changed),
            "enumLevels" => new LevelsFieldViewModel(template, value, enums, isTopLevel, changed),
            "bitmask" => new BitmaskFieldViewModel(template, value, enums, isTopLevel, changed),
            "multilineString" => new MultilineFieldViewModel(template, value, isTopLevel, changed),
            "modelRef" or "skinRef" or "shaderRef" or "soundRef" or "effectRef" or "fileRef" =>
                new RefFieldViewModel(template, value, assets, isTopLevel, changed),
            "vector3" => new Vector3FieldViewModel(template, value, isTopLevel, changed),
            "forceInfo" => new ForceInfoFieldViewModel(template, value, isTopLevel, changed),
            "int" or "float" => new NumberFieldViewModel(template, value, isTopLevel, changed),
            _ => new TextFieldViewModel(template, value, isTopLevel, changed)
        };
    }
}

public sealed class TextFieldViewModel : FieldViewModel
{
    public TextFieldViewModel(FieldTemplate template, string value, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        EndInit();
    }

    public override string EditorKind => "text";
}

public sealed class NumberFieldViewModel : FieldViewModel
{
    public NumberFieldViewModel(FieldTemplate template, string value, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        EndInit();
    }

    public override string EditorKind => "number";
}

/// <summary>Three-component vector editor (x y z), serialized as a space-separated
/// value such as .veh centerOfGravity. Untouched values keep their authored
/// formatting; editing any component rebuilds the value.</summary>
public sealed class Vector3FieldViewModel : FieldViewModel
{
    private string _x = string.Empty;
    private string _y = string.Empty;
    private string _z = string.Empty;

    public Vector3FieldViewModel(FieldTemplate template, string value, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        string[] parts = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 3)
        {
            _x = parts[0];
            _y = parts[1];
            _z = parts[2];
        }
        else if (!string.IsNullOrWhiteSpace(value))
        {
            _x = value;
        }

        EndInit();
    }

    public string X
    {
        get => _x;
        set
        {
            if (string.Equals(_x, value, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _x, value);
            UpdateValue();
        }
    }

    public string Y
    {
        get => _y;
        set
        {
            if (string.Equals(_y, value, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _y, value);
            UpdateValue();
        }
    }

    public string Z
    {
        get => _z;
        set
        {
            if (string.Equals(_z, value, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _z, value);
            UpdateValue();
        }
    }

    public override string EditorKind => "vector3";

    private void UpdateValue()
    {
        Value = X.Trim().Length == 0 && Y.Trim().Length == 0 && Z.Trim().Length == 0
            ? string.Empty
            : $"{X} {Y} {Z}";
    }
}

public sealed class MultilineFieldViewModel : FieldViewModel
{
    public MultilineFieldViewModel(FieldTemplate template, string value, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        IsDescription = template.Field.Equals("description", StringComparison.OrdinalIgnoreCase);
        EndInit();
    }

    public bool IsDescription { get; }

    public override string EditorKind => "multiline";
}

public sealed class BoolFieldViewModel : FieldViewModel
{
    public BoolFieldViewModel(FieldTemplate template, string value, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        _checked = IsTruthy(value);
        EndInit();
    }

    private static bool IsTruthy(string value)
    {
        string trimmed = value.Trim();
        if (trimmed.Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (trimmed.Equals("false", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) &&
               !double.IsNaN(number) && !double.IsInfinity(number) && number != 0;
    }

    private bool _checked;
    public bool Checked
    {
        get => _checked;
        set
        {
            // Unconditionally mirror into Value: gating on RaiseAndSetIfChanged's
            // return value skips the uncheck direction (false).
            this.RaiseAndSetIfChanged(ref _checked, value);
            Value = value ? "1" : "0";
        }
    }

    public override string EditorKind => "bool";
}

public sealed class EnumFieldViewModel : FieldViewModel
{
    public EnumFieldViewModel(FieldTemplate template, string value, EnumDataService enums, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        var data = enums.GetEnum(template.EnumRef);
        Options = [];
        if (data != null)
        {
            foreach (var enumValue in data.Values)
            {
                Options.Add(new EnumOptionViewModel(enumValue.Value,
                    enumValue.IsIncomplete ? enumValue.DisplayLabel + " (incomplete)" : enumValue.DisplayLabel,
                    enumValue.Description));
            }
        }

        if (template.StoreEnumIndex && data != null &&
            int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int storedIndex) &&
            storedIndex >= 0 && storedIndex < data.Values.Count)
        {
            Value = data.Values[storedIndex].Value;
        }

        _selected = Options.FirstOrDefault(o => o.Value.Equals(Value.Trim(), StringComparison.OrdinalIgnoreCase));
        if (_selected == null && !string.IsNullOrWhiteSpace(Value))
        {
            _selected = new EnumOptionViewModel(Value, Value + " (unlisted)", null);
            Options.Add(_selected);
        }
        EndInit();
    }

    protected override string CommitValue(EnumDataService enums)
    {
        if (!FieldTemplate.StoreEnumIndex)
        {
            return base.CommitValue(enums);
        }

        var values = enums.GetEnum(FieldTemplate.EnumRef)?.Values;
        if (values != null)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (values[i].Value.Equals(Value.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return i.ToString(CultureInfo.InvariantCulture);
                }
            }
        }

        return base.CommitValue(enums);
    }

    public ObservableCollection<EnumOptionViewModel> Options { get; }

    private EnumOptionViewModel? _selected;
    public EnumOptionViewModel? Selected
    {
        get => _selected;
        set
        {
            if (ReferenceEquals(_selected, value))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _selected, value);
            if (value != null)
            {
                Value = value.Value;
            }
        }
    }

    public override string EditorKind => "enum";
}

public sealed record EnumOptionViewModel(string Value, string Label, string? Description)
{
    // Screen readers get a dropdown's value from here.
    public override string ToString() => Label;
}

public sealed class FlagsFieldViewModel : FieldViewModel
{
    // The class parsers skip line breaks before a value, so a blank key would
    // swallow the next line or hit the end of the block. "0" means no flags.
    private readonly string _emptyValue;

    public FlagsFieldViewModel(FieldTemplate template, string value, EnumDataService enums, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        FlagItems = [];
        _emptyValue = template.Repeated || string.IsNullOrWhiteSpace(value) ? string.Empty : "0";
        var data = enums.GetEnum(template.EnumRef);

        // Authored tokens in file order, deduplicated case-insensitively. The old
        // code enumerated a HashSet, which does not preserve file order and let
        // any toggle silently reorder the pipe list.
        var authored = new List<string>();
        bool zeroSentinel = string.Equals(value.Trim(), "0", StringComparison.Ordinal);
        if (!zeroSentinel)
        {
            foreach (string token in value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!authored.Contains(token, StringComparer.OrdinalIgnoreCase))
                {
                    authored.Add(token);
                }
            }
        }

        foreach (string token in authored)
        {
            var match = data?.Values.FirstOrDefault(v => v.Value.Equals(token, StringComparison.OrdinalIgnoreCase));
            var item = new FlagItemViewModel(match?.Value ?? token, match?.DisplayLabel ?? PrettifyToken(token), true, match);
            item.PropertyChanged += (_, _) => OnFlagsChanged();
            FlagItems.Add(item);
        }

        foreach (var enumValue in data?.Values ?? [])
        {
            if (authored.Any(t => t.Equals(enumValue.Value, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var item = new FlagItemViewModel(enumValue.Value, enumValue.DisplayLabel, false, enumValue);
            item.PropertyChanged += (_, _) => OnFlagsChanged();
            FlagItems.Add(item);
        }

        EndInit();
    }

    private static string PrettifyToken(string token)
    {
        string body = token;
        foreach (string prefix in new[] { "CFL_", "WP_", "HI_", "PW_" })
        {
            if (body.StartsWith(prefix, StringComparison.Ordinal) && body.Length > prefix.Length)
            {
                body = body[prefix.Length..];
                break;
            }
        }

        return body;
    }

    public ObservableCollection<FlagItemViewModel> FlagItems { get; }

    public bool IsCollapsible => FieldTemplate.Collapsible;

    private bool _isExpanded;
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            this.RaiseAndSetIfChanged(ref _isExpanded, value);
            this.RaisePropertyChanged(nameof(VisibleFlagItems));
        }
    }

    /// <summary>Empty while collapsed, so a tab with many flag fields creates no checkboxes up front.</summary>
    public IReadOnlyList<FlagItemViewModel> VisibleFlagItems =>
        IsCollapsible && !IsExpanded ? [] : FlagItems;

    public string Summary
    {
        get
        {
            string labels = string.Join(", ", FlagItems.Where(f => f.IsChecked).Select(f => f.Label));
            return labels.Length > 0 ? labels : "None";
        }
    }

    public override string EditorKind => "flags";

    private void OnFlagsChanged()
    {
        string joined = string.Join("|", FlagItems.Where(f => f.IsChecked).Select(f => f.Value));
        Value = joined.Length > 0 ? joined : _emptyValue;
        this.RaisePropertyChanged(nameof(Summary));
    }
}

public sealed class FlagItemViewModel : ViewModelBase
{
    public FlagItemViewModel(string value, string label, bool isChecked, EnumValue? documentation = null)
    {
        Value = value;
        Label = documentation?.IsIncomplete == true ? $"{label} (incomplete)" : label;
        HelpText = string.IsNullOrWhiteSpace(documentation?.Description)
            ? value
            : value + Environment.NewLine + documentation.Description;
        _isChecked = isChecked;
    }

    public string Value { get; }
    public string Label { get; }
    public string HelpText { get; }

    private bool _isChecked;
    public bool IsChecked
    {
        get => _isChecked;
        set => this.RaiseAndSetIfChanged(ref _isChecked, value);
    }
}

/// <summary>
/// Numeric bitmask editor: each enum value is a bit (1, 2, 4, ...) rendered as
/// a checkbox; the field value is the sum of the checked bits. Unknown bits set
/// in the authored value are preserved when known bits are toggled.
/// </summary>
public sealed class BitmaskFieldViewModel : FieldViewModel
{
    private readonly int _unknownBits;

    public BitmaskFieldViewModel(FieldTemplate template, string value, EnumDataService enums, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        Bits = [];
        int raw = 0;
        if (int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
        {
            raw = parsed;
        }

        var data = enums.GetEnum(template.EnumRef);
        int knownMask = 0;
        foreach (var enumValue in data?.Values ?? [])
        {
            if (!int.TryParse(enumValue.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int bit) ||
                bit == 0 || (bit & (bit - 1)) != 0)
            {
                continue;
            }

            knownMask |= bit;
            Bits.Add(new BitmaskBitViewModel(bit, enumValue.DisplayLabel, enumValue.Description, (raw & bit) != 0));
        }

        _unknownBits = raw & ~knownMask;
        EndInit();
        foreach (var bit in Bits)
        {
            bit.PropertyChanged += (_, _) => OnBitsChanged();
        }
    }

    public ObservableCollection<BitmaskBitViewModel> Bits { get; }

    public string Description => FieldTemplate.Description ?? string.Empty;

    public override string EditorKind => "bitmask";

    private void OnBitsChanged()
    {
        int mask = _unknownBits;
        foreach (var bit in Bits)
        {
            if (bit.IsChecked)
            {
                mask |= bit.BitValue;
            }
        }

        Value = mask.ToString(CultureInfo.InvariantCulture);
    }
}

public sealed class BitmaskBitViewModel : ViewModelBase
{
    public BitmaskBitViewModel(int bitValue, string label, string? description, bool isChecked)
    {
        BitValue = bitValue;
        Value = bitValue.ToString(CultureInfo.InvariantCulture);
        Label = label;
        Description = description;
        _isChecked = isChecked;
    }

    public int BitValue { get; }
    public string Value { get; }
    public string Label { get; }
    public string? Description { get; }

    private bool _isChecked;
    public bool IsChecked
    {
        get => _isChecked;
        set => this.RaiseAndSetIfChanged(ref _isChecked, value);
    }
}

/// <summary>
/// enumLevels editor mirroring mbii-foundry's attribute grid: every enum value
/// renders as a toggle row with a level entry; the value is the pipe-joined
/// "TOKEN,level" list of enabled rows.
/// </summary>
public sealed class LevelsFieldViewModel : FieldViewModel
{
    private readonly string _emptyValue;

    public LevelsFieldViewModel(FieldTemplate template, string value, EnumDataService enums, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        var options = enums.GetFieldValues(template);
        Rows = [];
        _emptyValue = !string.IsNullOrWhiteSpace(value) && template.IsStandalone("0") ? "0" : string.Empty;

        // Authored tokens in file order, deduplicated case-insensitively, with
        // whether each authored level was explicit (TOKEN,level) or omitted
        // (bare TOKEN). Untouched rows keep their authored form when the value
        // is rebuilt; the old dictionary-enumeration code lost the file order
        // and rewrote every bare token as TOKEN,1 (including FP_ALL).
        var authoredOrder = new List<string>();
        var authored = new Dictionary<string, (string Level, bool HasExplicitLevel)>(StringComparer.OrdinalIgnoreCase);
        foreach (string token in value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int comma = token.IndexOf(',');
            string id = (comma > 0 ? token[..comma] : token).Trim();
            string level = (comma > 0 ? token[(comma + 1)..].Trim() : string.Empty);
            if (id.Length == 0 || authored.ContainsKey(id))
            {
                continue;
            }

            authoredOrder.Add(id);
            authored[id] = (level.Length > 0 ? level : "1", HasExplicitLevel: comma > 0 && level.Length > 0);
        }

        foreach (string id in authoredOrder)
        {
            var (level, hasExplicitLevel) = authored[id];
            var match = options.FirstOrDefault(v => v.Value.Equals(id, StringComparison.OrdinalIgnoreCase));
            var row = new LevelRowViewModel(match?.Value ?? id, match?.DisplayLabel ?? id, true, level,
                hasExplicitLevel, match?.IsIncomplete == true) { Documentation = match };
            Rows.Add(row);
        }

        foreach (var enumValue in options)
        {
            if (authored.ContainsKey(enumValue.Value))
            {
                continue;
            }

            var row = new LevelRowViewModel(enumValue.Value, enumValue.DisplayLabel, false,
                isIncomplete: enumValue.IsIncomplete) { Documentation = enumValue };
            Rows.Add(row);
        }

        HasIncompleteOptions = Rows.Any(row => row.IsIncomplete);
        foreach (var row in Rows)
        {
            row.IsStandalone = template.IsStandalone(row.Token);
            row.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(LevelRowViewModel.Enabled))
                {
                    row.IsVisible = !row.IsIncomplete || row.Enabled || ShowIncomplete;
                    RefreshChoices();
                }
                if (args.PropertyName is nameof(LevelRowViewModel.Enabled) or nameof(LevelRowViewModel.Level))
                    OnLevelsChanged();
            };
        }
        RefreshChoices();
        EndInit();
    }

    private void RefreshChoices()
    {
        if (FieldTemplate.StandaloneValues is not { Count: > 0 })
            return;

        bool standalone = Rows.Any(r => r.Enabled && r.IsStandalone);
        bool individual = Rows.Any(r => r.Enabled && !r.IsStandalone);
        foreach (var row in Rows)
        {
            // Authored conflicts can always be unchecked without discarding other choices.
            row.CanToggle = row.Enabled || (!standalone && (!row.IsStandalone || !individual));
        }
    }

    public ObservableCollection<LevelRowViewModel> Rows { get; }

    public bool HasIncompleteOptions { get; }

    private bool _showIncomplete;
    public bool ShowIncomplete
    {
        get => _showIncomplete;
        set
        {
            this.RaiseAndSetIfChanged(ref _showIncomplete, value);
            foreach (var row in Rows.Where(r => r.IsIncomplete))
                row.IsVisible = row.Enabled || value;
        }
    }

    public override string EditorKind => "levels";

    private void OnLevelsChanged()
    {
        // Bare-authored tokens (and FP_ALL) stay bare unless the user edited
        // their level; explicit TOKEN,level forms are preserved as authored.
        string joined = string.Join("|", Rows
            .Where(r => r.Enabled)
            .Select(r => !r.IsStandalone && (r.HasExplicitLevel || r.LevelEdited)
                ? r.Token + "," + (string.IsNullOrWhiteSpace(r.Level) ? "1" : r.Level)
                : r.Token));
        Value = joined.Length > 0 ? joined : _emptyValue;
    }
}

public sealed class LevelRowViewModel : ViewModelBase
{
    public LevelRowViewModel(string token, string label, bool enabled, string level = "1",
        bool hasExplicitLevel = false, bool isIncomplete = false)
    {
        Token = token;
        Label = isIncomplete ? $"{label} (incomplete)" : label;
        IsIncomplete = isIncomplete;
        _isVisible = enabled || !isIncomplete;
        _enabled = enabled;
        _level = level;
        _hasExplicitLevel = hasExplicitLevel;
    }

    public string Token { get; }
    public string Label { get; }
    public bool IsIncomplete { get; }
    internal EnumValue? Documentation { get; init; }

    public string HelpText
    {
        get
        {
            var lines = new List<string> { Token };
            if (!string.IsNullOrWhiteSpace(Documentation?.Description))
                lines.Add(Documentation.Description);
            foreach (var level in Documentation?.Levels ?? [])
            {
                if (!string.IsNullOrWhiteSpace(level.Effect))
                    lines.Add($"{level.Name ?? $"Level {level.Level}"} — {level.Effect}");
            }
            return string.Join(Environment.NewLine, lines);
        }
    }

    private bool _isVisible;
    public bool IsVisible
    {
        get => _isVisible;
        internal set => this.RaiseAndSetIfChanged(ref _isVisible, value);
    }
    public bool IsStandalone { get; internal set; }

    private bool _canToggle = true;
    public bool CanToggle
    {
        get => _canToggle;
        internal set => this.RaiseAndSetIfChanged(ref _canToggle, value);
    }

    private bool _enabled;
    public bool Enabled
    {
        get => _enabled;
        set => this.RaiseAndSetIfChanged(ref _enabled, value);
    }

    private readonly bool _hasExplicitLevel;

    /// <summary>True when the authored token carried an explicit ",level" part.</summary>
    public bool HasExplicitLevel => _hasExplicitLevel;

    private string _level;

    /// <summary>True once the user edited the level box after construction.</summary>
    public bool LevelEdited { get; private set; }

    public string Level
    {
        get => _level;
        set
        {
            if (string.Equals(_level, value, StringComparison.Ordinal))
            {
                return;
            }

            LevelEdited = true;
            this.RaiseAndSetIfChanged(ref _level, value);
        }
    }
}

public sealed class RefFieldViewModel : FieldViewModel
{
    public RefFieldViewModel(FieldTemplate template, string value, AssetIndex assets, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        Suggestions = BuildSuggestions(template.RefKind, assets);
        EndInit();
    }

    private static IReadOnlyList<string> BuildSuggestions(string? refKind, AssetIndex assets) =>
        refKind switch
        {
            "model" => assets.GetNames(AssetKind.PlayerModel),
            "modelPath" => assets.GetNames(AssetKind.Model),
            "skin" => assets.GetNames(AssetKind.Skin),
            "shader" => assets.GetShaderNames(),
            "sound" => assets.GetNames(AssetKind.Sound),
            "effect" => assets.GetNames(AssetKind.Effect),
            "saber" => assets.GetNames(AssetKind.Saber),
            "mbch" or "scl" or "class" => assets.GetNames(AssetKind.Class),
            "npc" => assets.GetNames(AssetKind.Npc),
            "veh" => assets.GetNames(AssetKind.Vehicle),
            "vwp" => assets.GetNames(AssetKind.VehicleWeapon),
            "team" => assets.GetNames(AssetKind.Team),
            _ => []
        };

    public IReadOnlyList<string> Suggestions { get; }

    public override string EditorKind => "ref";
}

/// <summary>One named block or one exact anonymous child in authored order.</summary>
public sealed class FormBlockViewModel
{
    public FormBlockViewModel(GameFile file, FaBlockToken block, FieldTemplate template, EnumDataService enums,
        AssetIndex assets, Action changed, int? occurrence = null, bool lastWins = false)
    {
        Block = block;
        string label = string.IsNullOrWhiteSpace(template.Label) ? (block.IsAnonymous ? template.Field : block.Key) : template.Label;
        Title = occurrence.HasValue ? $"{label} {occurrence}" : label;
        Fields = [];
        BlockLists = [];

        foreach (var fieldTemplate in template.Fields.Where(f => f.IsScalar))
        {
            foreach (var field in FormFieldBinding.CreateFields(block.Children, fieldTemplate, enums, assets, false, () => { }, lastWins))
            {
                Fields.Add(field);
            }
        }

        foreach (var listTemplate in template.Fields.Where(f => f.Type == "blockList" && !f.HideInForm))
        {
            BlockLists.Add(new FormBlockListViewModel(file, listTemplate, enums, assets, changed, block, lastWins));
        }
    }

    public FaBlockToken Block { get; }
    public string Title { get; }
    public ObservableCollection<FieldViewModel> Fields { get; }
    public ObservableCollection<FormBlockListViewModel> BlockLists { get; }

    public bool Commit(FaDocument document, EnumDataService enums)
    {
        bool changed = false;
        foreach (var field in Fields)
        {
            changed |= field.Commit(document, Block.Key, enums, Block);
        }

        foreach (var list in BlockLists)
        {
            changed |= list.Commit(document, enums);
        }

        return changed;
    }
}

/// <summary>Instance list for a blockList template (WeaponInfo0..N, ForceInfo0..N).</summary>
public sealed class FormBlockListViewModel : ViewModelBase
{
    private readonly GameFile _file;
    private readonly FieldTemplate _template;
    private readonly EnumDataService _enums;
    private readonly AssetIndex _assets;
    private readonly Action _changed;
    private readonly FaBlockToken? _parent;
    private readonly bool _lastWins;

    public FormBlockListViewModel(GameFile file, FieldTemplate template, EnumDataService enums, AssetIndex assets,
        Action changed, FaBlockToken? parent = null, bool lastWins = false)
    {
        _lastWins = lastWins;
        _file = file;
        _template = template;
        _enums = enums;
        _assets = assets;
        _changed = changed;
        _parent = parent;
        BlockName = template.BlockName ?? template.Field;
        Instances = [];

        AddInstanceCommand = ReactiveCommand.Create(AddInstance);
        RemoveInstanceCommand = ReactiveCommand.Create<FormBlockInstanceViewModel>(RemoveInstance);
        Rebuild();
    }

    public string BlockName { get; }

    public string Title => string.IsNullOrWhiteSpace(_template.Label) ? BlockName : _template.Label;

    /// <summary>False for lists whose blocks are named by another block's values
    /// (.siege teams); adding or removing such blocks would leave dangling names.</summary>
    public bool CanModify => _template.BlockNamesFrom == null;

    public ObservableCollection<FormBlockInstanceViewModel> Instances { get; }

    public ReactiveCommand<RxVoid, RxVoid> AddInstanceCommand { get; }

    public ReactiveCommand<FormBlockInstanceViewModel, RxVoid> RemoveInstanceCommand { get; }

    /// <summary>Raised after a new instance is created (M10: lets the form hook
    /// visibility rules on the instance's fields).</summary>
    public event Action<FormBlockInstanceViewModel>? InstanceAdded;

    public void Rebuild()
    {
        Instances.Clear();
        foreach (var block in TemplateBlocks.Find(_file.Document, _template, _parent))
        {
            Instances.Add(new FormBlockInstanceViewModel(_file, block, _template, _enums, _assets, _changed, _lastWins));
        }
    }

    public void AddInstance()
    {
        if (!CanModify)
        {
            return;
        }

        string key = BlockName + TemplateBlocks.FirstFreeNumber(Instances.Select(i => i.Block), _template);
        var block = _file.Document.AddBlock(key, _parent);
        var instance = new FormBlockInstanceViewModel(_file, block, _template, _enums, _assets, _changed, _lastWins);
        Instances.Add(instance);
        InstanceAdded?.Invoke(instance);
        _file.MarkEdited();
        _changed();
    }

    public void RemoveInstance(FormBlockInstanceViewModel instance)
    {
        if (!CanModify)
        {
            return;
        }

        _file.Document.RemoveBlock(instance.Block, _parent);
        Instances.Remove(instance);
        if (TemplateBlocks.NumberOf(instance.Block, _template) is { } number)
        {
            TemplateBlocks.CloseGap(Instances.Select(i => i.Block), _template, number);
            foreach (var remaining in Instances)
            {
                remaining.RefreshTitle();
            }
        }

        _file.MarkEdited();
        _changed();
    }

    public bool Commit(FaDocument document, EnumDataService enums)
    {
        bool changed = false;
        foreach (var instance in Instances)
        {
            changed |= instance.Commit(document, enums);
        }

        return changed;
    }
}

public sealed class FormBlockInstanceViewModel : ViewModelBase
{
    public FormBlockInstanceViewModel(GameFile file, FaBlockToken block, FieldTemplate template, EnumDataService enums,
        AssetIndex assets, Action changed, bool lastWins = false)
    {
        Block = block;
        Fields = [];
        BlockLists = [];

        foreach (var fieldTemplate in template.Fields.Where(f => f.IsScalar))
        {
            foreach (var field in FormFieldBinding.CreateFields(block.Children, fieldTemplate, enums, assets, false, () => { }, lastWins))
            {
                Fields.Add(field);
            }
        }

        foreach (var listTemplate in template.Fields.Where(f => f.Type == "blockList" && !f.HideInForm))
        {
            BlockLists.Add(new FormBlockListViewModel(file, listTemplate, enums, assets, changed, Block, lastWins));
        }
    }

    public FaBlockToken Block { get; }
    public string Title => Block.Key;

    internal void RefreshTitle() => this.RaisePropertyChanged(nameof(Title));

    public ObservableCollection<FieldViewModel> Fields { get; }
    public ObservableCollection<FormBlockListViewModel> BlockLists { get; }

    public bool Commit(FaDocument document, EnumDataService enums)
    {
        bool changed = false;
        foreach (var field in Fields)
        {
            changed |= field.Commit(document, Block.Key, enums, Block);
        }

        foreach (var list in BlockLists)
        {
            changed |= list.Commit(document, enums);
        }

        return changed;
    }
}
