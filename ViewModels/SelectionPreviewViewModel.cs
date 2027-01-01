using System;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>What the players show: an effect, a material, or a message that says why there is neither.</summary>
public sealed record PreviewContent(EffectPreview? Effect = null, MaterialPreview? Material = null, string Message = "")
{
    internal PreviewWarning[] Warnings { get; init; } = [];
}

/// <summary>Decides what the Preview tab shows for the selected row. Effects and materials play from a
/// snapshot of the document. Other rows use the model viewer.</summary>
public sealed class SelectionPreviewViewModel(ModelPreviewViewModel models) : ReactiveObject
{
    private GameProfile? _profile;
    private GameEntry? _entry;
    private bool _tabActive;
    private bool _windowOpen;
    private bool _browseModels;
    internal ModelPreviewViewModel Models => models;
    private bool _modelDetached;
    public bool ModelDetached { get => _modelDetached; internal set => this.RaiseAndSetIfChanged(ref _modelDetached, value); }
    private bool _modelPinned;
    internal bool ModelPinned
    {
        get => _modelPinned;
        set
        {
            if (value == _modelPinned) return;
            _modelPinned = value;
            if (!value) models.SetContext(_profile, _entry, active: ModelActive);
        }
    }

    private bool ModelActive => ModelPinned || ((TabActive || WindowOpen) && ShowModels);
    private PreviewContent? _content;

    internal Func<PreviewWarning, bool, System.Threading.Tasks.Task<string?>>? Navigate { get; init; }
    internal Func<Services.Audio.SoundOptions> SoundOptions { get; init; } = static () => new();
    internal Func<EntryFormViewModel?>? CurrentForm { get; init; }
    internal event Action? ProfileChanged;
    internal event Action? MaterialsChanged;

    /// <summary>True for rows that play in the tab: effects and materials.</summary>
    public bool HasPlayer => _entry is { File: { Extension: ".efx" } or { IsMaterialFile: true } };
    public bool ShowModels => !HasPlayer || BrowseModels;
    public bool ShowPlayer => !ShowModels;

    /// <summary>Null while nothing displays the preview or the row has no player.</summary>
    public PreviewContent? Content { get => _content; private set => this.RaiseAndSetIfChanged(ref _content, value); }

    public bool TabActive
    {
        get => _tabActive;
        set
        {
            if (_tabActive == value) return;
            this.RaiseAndSetIfChanged(ref _tabActive, value);
            models.Active = ModelActive;
            Refresh();
        }
    }

    /// <summary>Keeps the content current for the separate window while another tab is open.</summary>
    public bool WindowOpen
    {
        get => _windowOpen;
        set
        {
            if (_windowOpen == value) return;
            this.RaiseAndSetIfChanged(ref _windowOpen, value);
            models.Active = ModelActive;
            Refresh();
        }
    }

    /// <summary>Shows the model viewer although the row has a player. Another row resets it.</summary>
    public bool BrowseModels
    {
        get => _browseModels;
        set
        {
            if (_browseModels == value) return;
            this.RaiseAndSetIfChanged(ref _browseModels, value);
            RaiseMode();
            models.Active = ModelActive;
        }
    }

    public void OpenModel(string path)
    {
        BrowseModels = HasPlayer;
        TabActive = true;
        models.Path = path;
    }

    public void SetContext(GameProfile? profile, GameEntry? entry, bool assetsChanged = false)
    {
        // Rebuilding the rows makes new entries for the same definitions.
        bool sameRow = Source(entry) == Source(_entry);
        if (ReferenceEquals(profile, _profile) && ReferenceEquals(entry, _entry) && !assetsChanged) return;
        bool changed = !ReferenceEquals(profile, _profile);
        _profile = profile;
        _entry = entry;
        if (changed)
        {
            _modelPinned = false;
            ProfileChanged?.Invoke();
        }
        else if (assetsChanged) MaterialsChanged?.Invoke();
        if (!sameRow) this.RaiseAndSetIfChanged(ref _browseModels, false, nameof(BrowseModels));
        RaiseMode();
        if (!ModelPinned) models.SetContext(profile, entry, assetsChanged, ModelActive);
        // During row selection the form still belongs to the previous row.
        Refresh(useForm: sameRow);
    }

    internal void RefreshEditor()
    {
        if (!ModelPinned) models.RefreshEditor();
        if (_entry?.File.IsMaterialFile == true) MaterialsChanged?.Invoke();
        Refresh();
    }

    private static PreviewSource? Source(GameEntry? entry) =>
        entry == null ? null : new(entry.File, entry.BlockPath, entry.BlockIndex);

    private void RaiseMode()
    {
        this.RaisePropertyChanged(nameof(HasPlayer));
        this.RaisePropertyChanged(nameof(ShowModels));
        this.RaisePropertyChanged(nameof(ShowPlayer));
    }

    private void Refresh(bool useForm = true)
    {
        if (!(TabActive || WindowOpen) || _profile == null || _entry == null || !HasPlayer)
        {
            Content = null;
            return;
        }

        var source = Source(_entry);
        if (_entry.File.IsMaterialFile)
        {
            if (_entry.ResolveBlock() is not { } block)
            {
                Content = new(Message: "Select a material to preview it.");
                return;
            }

            int stage = useForm ? CurrentForm?.Invoke()?.SelectedStageNumber ?? 0 : 0;
            var material = MaterialCompiler.Compile(block);
            Content = material.Passes.Count == 0
                ? new(Message: ("No supported map, clampMap or animMap stages to preview. " +
                    string.Join(" ", material.Diagnostics)).Trim()) { Warnings = PreviewWarning.Stages(_entry.File, block, material) }
                : new(Material: MaterialPreview.Create(_profile, _entry.File, block, material, stage) with { Source = source });
            return;
        }

        var effect = EffectLoader.Load(_profile, _entry.File);
        Content = effect.Primitives.IsEmpty
            ? new(Message: "This effect has no primitives to preview.")
            : new(new EffectPreview(_entry.File.EntryPath, effect, _profile) { Source = source });
    }
}
