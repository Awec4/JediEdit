using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.Models.Preview;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.Views;

/// <summary>A primitive in the list of the preview. Its switches never reach the document.</summary>
public sealed class EffectComponent(EffectPrimitive primitive) : ReactiveObject
{
    private bool _isShown = true;
    private bool _isSolo;

    public string Label => primitive.Label;
    public string SoloName => $"Solo {primitive.Label}";
    public string Note { get; } = EffectMaterials.Limitations(primitive);
    public bool HasNote => Note.Length > 0;
    public bool CanShow => primitive.IsDrawn;

    public bool IsShown
    {
        get => _isShown && CanShow;
        set => this.RaiseAndSetIfChanged(ref _isShown, value);
    }

    public bool IsSolo
    {
        get => _isSolo;
        set => this.RaiseAndSetIfChanged(ref _isSolo, value);
    }
}

/// <summary>Plays an effect. Every control changes only the preview.</summary>
public partial class EffectPlayer : UserControl
{
    /// <summary>Empty time after the last copy, so that the end is visible before the effect starts again.</summary>
    private static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(300);

    private PlaybackClock Clock => Viewport.Playback;
    /// <summary>The last effect that was asked for. A refresh is only displayed once its materials are ready.</summary>
    private EffectPreview? _requested;
    private EffectPreview? _preview;
    private EffectMaterials? _materials;
    private EffectScene? _scene;
    private EffectComponent[] _components = [];
    private float _extent;
    private bool _updatingSolo;
    private CancellationTokenSource? _loading;

    public EffectPlayer()
    {
        InitializeComponent();
        RendererSelector.ItemsSource = Enum.GetValues<GameRenderer>();
        RendererSelector.SelectedItem = Viewport.Target;
        RendererSelector.SelectionChanged += async (_, _) =>
        {
            if (RendererSelector.SelectedItem is not GameRenderer target) return;
            Viewport.Target = target;
            if (_requested != null) await LoadAsync(_requested);
        };
        Repeat.IsCheckedChanged += (_, _) => CreateScene();
        Seed.ValueChanged += (_, _) => CreateScene();
        Floor.IsCheckedChanged += (_, _) => UpdateVisible();
        Playback.Attach(Viewport, Status, [0.1, 0.25, 0.5, 1, 2], 0.01, () => false);
    }

    public bool ShowPrimitives { get => ListToggle.IsChecked == true; set => ListToggle.IsChecked = value; }

    public void FocusView() => Viewport.Focus();
    public void CancelLoading() => _loading?.Cancel();

    /// <summary>Opens an effect. A new version of the effect that is already open keeps hidden primitives, seed
    /// and time, and plays the old version until the new one is ready.</summary>
    public Task SetEffectAsync(EffectPreview preview)
    {
        bool refresh = _requested?.IsSameEffect(preview) == true;
        _requested = preview;
        if (!refresh)
        {
            Display(preview, []);
            Seed.Value = 0;
            Repeat.IsChecked = false;
            Floor.IsChecked = preview.Effect.Primitives.Any(p => p.Type == EffectPrimitiveType.Light);
            Clock.Restart();
            Playback.Refresh();
        }

        return LoadAsync(preview);
    }

    private void Display(EffectPreview preview, EffectComponent[] last)
    {
        // Both belong to the last effect or version. Until the new ones are set there is nothing to update.
        _materials = null;
        _scene = null;
        _preview = preview;
        var old = last.ToDictionary(c => c.Label);
        foreach (var component in _components) component.PropertyChanged -= OnComponentChanged;
        _components = [.. preview.Effect.Primitives.Select(p => new EffectComponent(p)
        {
            IsShown = !old.TryGetValue(p.Label, out var was) || was.IsShown || !was.CanShow,
            IsSolo = was?.IsSolo == true
        })];
        foreach (var component in _components) component.PropertyChanged += OnComponentChanged;
        Components.ItemsSource = _components;
        Repeat.SetValue(ToolTip.TipProperty, $"Play the effect again every {preview.Effect.RepeatDelay} ms, as an effect that loops on a map");
    }

    private async Task LoadAsync(EffectPreview preview)
    {
        var (effect, profile) = (preview.Effect, preview.Profile);
        _loading?.Cancel();
        using var loading = new CancellationTokenSource();
        _loading = loading;
        Loading.IsVisible = _scene == null;
        if (_scene == null) Warnings.Text = "";
        try
        {
            var materials = EffectMaterials.PrepareAsync(effect, profile, Viewport.Target, loading.Token);
            var extent = Task.Run(() => EffectScene.FindExtent(effect), loading.Token);
            await Task.WhenAll(materials, extent);
            if (loading.IsCancellationRequested) return;
            if (!ReferenceEquals(preview, _preview)) Display(preview, _components);
            (_materials, _extent) = (await materials, await extent);
            Warnings.Text = string.Join(Environment.NewLine, _materials.Warnings);
            CreateScene();
        }
        catch (OperationCanceledException) when (loading.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!loading.IsCancellationRequested) Warnings.Text = $"Unable to load effect: {ex.Message}";
        }
        finally
        {
            if (_loading == loading)
            {
                _loading = null;
                Loading.IsVisible = false;
            }
        }
    }

    private void CreateScene()
    {
        if (_preview == null || _materials == null) return;
        _scene = new(_preview.Effect, _materials, _extent, (int)(Seed.Value ?? 0), Repeat.IsChecked == true);
        var end = _scene.Duration + Rest;
        Playback.SetDuration(end < EffectSimulator.MaxDuration ? end : EffectSimulator.MaxDuration);
        Viewport.SetEffect(_scene);
        UpdateVisible();
    }

    private void OnComponentChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_updatingSolo) return;
        if (sender is EffectComponent { IsSolo: true } solo && e.PropertyName == nameof(EffectComponent.IsSolo))
        {
            _updatingSolo = true;
            try
            {
                foreach (var other in _components.Where(c => c != solo)) other.IsSolo = false;
            }
            finally
            {
                _updatingSolo = false;
            }
        }

        UpdateVisible();
    }

    private void UpdateVisible()
    {
        if (_scene == null) return;
        var solo = _components.FirstOrDefault(c => c.IsSolo);
        for (int i = 0; i < _components.Length; i++)
            _scene.SetVisible(i, solo == null ? _components[i].IsShown : _components[i] == solo);
        _scene.ShowFloor = Floor.IsChecked == true;
        int drawn = _components.Count(c => c.CanShow);
        Info.Text = $"{Viewport.Target}   ·   Approximate preview   ·   " +
            (solo != null ? $"Only {solo.Label}" : $"{_components.Count(c => c.IsShown)} of {_components.Length} primitives shown") +
            (drawn < _components.Length ? $"   ·   {_components.Length - drawn} cannot be shown" : "");
        Playback.Refresh();
    }

    private void Reset(object? sender, RoutedEventArgs e) => Viewport.ResetCamera();
}
