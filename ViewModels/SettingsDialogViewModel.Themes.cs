using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed class ThemeTile(ThemeInfo theme, ResourceDictionary? sample) : ViewModelBase
{
    public ThemeInfo Theme => theme;
    public string Group => theme.Category == ThemeCategory.Custom ? "My themes" : theme.Category.ToString();
    public string Label => $"{Group} · {theme.DisplayName} · {theme.Variant}";
    public string AccessibleName => Label + (Active ? ", selected" : ", press Space to preview") +
        (sample == null ? ", preview unavailable" : "");
    private bool _active;
    public bool Active
    {
        get => _active;
        internal set
        {
            if (_active == value) return;
            this.RaiseAndSetIfChanged(ref _active, value);
            this.RaisePropertyChanged(nameof(AccessibleName));
        }
    }
    public bool Available => sample != null;
    public CornerRadius Radius => sample?["ThemePanelRadius"] is CornerRadius r ? r : default;
    public IBrush? Brush(string key) => sample?[key] as IBrush;
    public IBrush? Frame => Brush("ThemeFrame");
    public IBrush? Panel => Brush("BgPanel");
    public IBrush? Field => Brush("BgField");
    public IBrush? Text => Brush("FgPrimary");
    public IBrush? Selection => Brush("SelectionFill");
    public IBrush? SelectedText => Brush("SelectedText");
    public IBrush? Warning => Brush("Warning");
}

public sealed partial class SettingsDialogViewModel
{
    internal ThemeLibrary Library { get; set; } = Application.Current is { } app
        ? ThemeManager.Session(app).Library : new(System.IO.Path.Combine(SettingsStore.StoreDirectory, "themes"));
    public IEnumerable<ThemeInfo> Themes => ThemeManager.Choices.Concat(Library.Files.Select(f => f.Info));
    private string PreviewId => ThemeId.StartsWith("custom/", StringComparison.Ordinal) && !CanEditTheme
        ? ThemeManager.DefaultThemeId : ThemeId;
    public bool CanEditTheme => Library.Find(ThemeId) != null;
    internal ISystemAppearance? Appearance { get; init; } = Application.Current is { } current
        ? new PlatformAppearance(current) : null;
    private string SystemBase => Appearance?.Variant == PlatformThemeVariant.Light ? "light" : "dark";

    internal void RefreshSystemTile()
    {
        var system = _tiles?.FirstOrDefault(t => t.Theme.Id == ThemeManager.SystemThemeId);
        if (system != null && system.Theme.Variant != ThemeManager.Resolve(SystemBase).Variant)
            RefreshGallery(true);
    }

    internal ThemeFile CurrentFile => Library.Find(ThemeId) ?? new ThemeFile(1, Guid.NewGuid(),
        ThemeManager.Resolve(ThemeId).DisplayName, ThemeId == "system" ? SystemBase : ThemeManager.Resolve(ThemeId).Id, null, new());

    private readonly Dictionary<(string Id, bool Reduced), (ThemeFile? Revision, ThemeTile Tile)> _cache = [];
    private ThemeTile[]? _tiles;
    public ThemeTile[] Tiles => _tiles ??= Themes.Select(Tile).ToArray();
    public ThemeTile SelectedTile => Tiles.FirstOrDefault(t => t.Theme.Id == PreviewId)
        ?? Tiles.First(t => t.Theme.Id == "dark");

    private ThemeTile Tile(ThemeInfo theme)
    {
        string paletteId = theme.Id == ThemeManager.SystemThemeId ? SystemBase : theme.Id;
        if (theme.Id == ThemeManager.SystemThemeId)
            theme = theme with { Variant = ThemeManager.Resolve(paletteId).Variant };
        var key = (theme.Id == ThemeManager.SystemThemeId ? "system/" + paletteId : theme.Id, ReduceDecoration);
        var file = Library.Find(theme.Id);
        if (_cache.TryGetValue(key, out var cached) && cached.Revision == file)
        {
            cached.Tile.Active = PreviewId == theme.Id;
            return cached.Tile;
        }
        ResourceDictionary? sample = null;
        try
        {
            sample = (file ?? new ThemeFile(1, Guid.NewGuid(), theme.DisplayName,
                paletteId, null, new())).Build(ReduceDecoration);
        }
        catch (Exception) { /* A broken thumbnail must not prevent selection or recovery. */ }
        var tile = new ThemeTile(theme, sample) { Active = PreviewId == theme.Id };
        _cache[key] = (file, tile);
        return tile;
    }

    public string LibraryStatus => string.Join(Environment.NewLine,
        new[] { !Library.Files.Any() ? "My themes is empty." : "",
            ThemeId.StartsWith("custom/") && !CanEditTheme ? $"Using Dark. Restore {ThemeId[7..]}.json and reload." : "" }
        .Concat(Library.Problems).Where(s => s.Length > 0));

    private void RefreshGallery(bool rebuild = false)
    {
        if (rebuild)
        {
            _tiles = null;
            this.RaisePropertyChanged(nameof(Tiles));
        }
        if (_tiles != null)
            foreach (var tile in _tiles) tile.Active = tile.Theme.Id == PreviewId;
        this.RaisePropertyChanged(nameof(SelectedTile));
        this.RaisePropertyChanged(nameof(CanEditTheme));
        this.RaisePropertyChanged(nameof(LibraryStatus));
    }

    internal void ReloadThemes()
    {
        Library.Reload();
        foreach (var key in _cache.Keys.Where(k => k.Id.StartsWith("custom/") && Library.Find(k.Id) == null).ToArray())
            _cache.Remove(key);
        RefreshGallery(true);
        ApplyPreview();
    }

    internal void SaveTheme(ThemeFile file, bool replace)
    {
        Library.Save(file, replace);
        _themeId = file.ChoiceId;
        this.RaisePropertyChanged(nameof(ThemeId));
        ReloadThemes();
    }

    internal void DeleteTheme()
    {
        Library.Delete(ThemeId);
        _themeId = ThemeManager.DefaultThemeId;
        this.RaisePropertyChanged(nameof(ThemeId));
        ReloadThemes();
    }
}
