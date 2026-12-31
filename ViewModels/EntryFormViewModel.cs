using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
    private PowerProfile? _power;
    internal PowerProfile? ActivePower => _power;

    internal void UpdatePower(PowerProfile power)
    {
        _power = power;
        foreach (var section in Sections) section.Skills?.Refresh(_file.Document, power);
    }

    private readonly FormatTemplate _template;
    private readonly EnumDataService _enums;
    private readonly AssetIndex _assets;
    private readonly Action _changed;
    private MapLink? _mapLinks;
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
        int blockIndex = -1,
        Func<AssetReference, Task>? openReference = null,
        PowerProfile? power = null, WeaponCatalog? weapons = null)
    {
        _openReference = openReference;
        _file = file;
        _weapons = file.Extension == ".wpn" ? weapons ?? profile?.Weapons ?? WeaponCatalog.Empty : null;
        _power = power;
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
        VisibleTabs = [];
        Sections = [];
        Blocks = [];
        BlockLists = [];
        RawBlockLists = [];

        RefreshUsedByMaps();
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
    public string FileState => _file.HasPendingEdits ? "Unsaved changes" : "No unsaved changes";

    private void RefreshFileSummary(LoadErrorCheck.BlockIndex? index = null)
    {
        this.RaisePropertyChanged(nameof(FileState));
        this.RaisePropertyChanged(nameof(CharacterCount));
        RefreshValidation(index);
    }

    /// <summary>For block-entry templates (.npc): the top-level block key this
    /// form edits; null for whole-file entries.</summary>
    public string? BlockPath { get; }

    public FaBlockToken? TargetBlock => _targetBlock;

    /// <summary>Comma-separated maps whose .siege references this entry (directly
    /// for .mbtc/.team, or through a team for .mbch/.scl).</summary>
    public string UsedByMaps
    {
        get => _usedByMaps;
        private set
        {
            _usedByMaps = value;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(HasUsedByMaps));
            this.RaisePropertyChanged(nameof(UsedByMapsText));
        }
    }

    private string _usedByMaps = string.Empty;

    public bool HasUsedByMaps => UsedByMaps.Length > 0;

    public string UsedByMapsText => HasUsedByMaps ? $"Used by maps: {UsedByMaps}" : string.Empty;

    public bool ShowRegenerateDescription =>
        _template.Extensions.Contains(".mbch", StringComparer.OrdinalIgnoreCase);

    /// <summary>All form tabs: template sections, single block fields, and blockList instance lists.</summary>
    public ObservableCollection<IFormTab> AllTabs { get; }

    /// <summary>The tabs shown in the strip: every tab except a section whose
    /// content is all hidden (EDIT-03). Logic that must see hidden fields
    /// (commit, visibility rules) reads <see cref="AllTabs"/> instead.</summary>
    public ObservableCollection<IFormTab> VisibleTabs { get; }

    private IFormTab? _selectedTab;

    /// <summary>Currently displayed form tab (bound by the section strip).</summary>
    public IFormTab? SelectedTab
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
            this.RaisePropertyChanged(nameof(FooterSummary));
            this.RaisePropertyChanged(nameof(HasFooterMessages));
        }
    }

    /// <summary>True when the footer has a field error or validation summary to show.</summary>
    public bool HasFooterMessages => _error.Length > 0 || _validationSummary.Length > 0;

    public string CharacterCount
    {
        get
        {
            int bytes = _file.Document.FileSize(_file.CurrentText);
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
            this.RaisePropertyChanged(nameof(FooterSummary));
            this.RaisePropertyChanged(nameof(HasFooterMessages));
            if (changed)
            {
                this.RaisePropertyChanged(nameof(HasValidationIssuesWithoutErrors));
            }
        }
    }

    /// <summary>The validation summary without the line that <see cref="Error"/> already
    /// states. Several fields with the same message stay listed.</summary>
    public string FooterSummary
    {
        get
        {
            int start = _error.IndexOf(": ", StringComparison.Ordinal);
            if (start < 0) return _validationSummary;
            string message = _error[start..];
            var lines = _validationSummary.Split(Environment.NewLine);
            return lines.Count(line => line.EndsWith(message, StringComparison.Ordinal)) == 1
                ? string.Join(Environment.NewLine, lines.Where(line => !line.EndsWith(message, StringComparison.Ordinal)))
                : _validationSummary;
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

    /// <summary>Re-applies the description generator (feature 15).</summary>
    public void RegenerateDescription()
    {
        using var documentLock = _file.DocumentLock.EnterScope();
        if (!ShowRegenerateDescription)
        {
            return;
        }

        var document = _file.Document;
        string generated = DescriptionGenerator.Generate(document, _enums);
        document.SetValue(null, "description", generated, quoted: true);
        _file.LabelNextEdit("Regenerate description", null);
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
        VisibleTabs.Clear();
        SelectedTab = null;
        BuildSections(_file.Document);
        BuildBlocks(_file.Document);
        BuildClassLists(_file.Document);
        BuildBlockLists(_file.Document);
        BuildRawBlockLists();
        BuildPreview();
        RefreshFileSummary();
        EvaluateVisibility();
        // The strip drops a selection it does not list yet, so this follows VisibleTabs.
        SelectedTab = VisibleTabs.FirstOrDefault();
        RefreshVehicleFields();
    }
}
