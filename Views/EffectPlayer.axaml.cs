using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using JediEdit.Models.Preview;
using JediEdit.Rendering;
using JediEdit.Services.Audio;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;
using ReactiveUI;

namespace JediEdit.Views;

/// <summary>A primitive in the list of the preview. Its switches never reach the document.</summary>
public sealed class EffectComponent(EffectPrimitive primitive) : ReactiveObject
{
    private bool _isShown = true;
    private bool _isSolo;
    private EffectTrack? _track;
    private bool _selected;
    public EffectTrack? Track => _track;
    public bool Selected { get => _selected; internal set => this.RaiseAndSetIfChanged(ref _selected, value); }
    public string Timing => _track?.Events is { Count: > 0 } events
        ? $"{events.Count} {(events.Count == 1 ? "spawn" : "spawns")} · delay {events[0].Delay} ms · first at {events[0].Start} ms"
        : "No spawns in range";
    internal void SetTrack(EffectTrack? value)
    {
        _track = value;
        Selected = false;
        this.RaisePropertyChanged(nameof(Track));
        this.RaisePropertyChanged(nameof(Timing));
    }

    public string Label => primitive.Label;
    public string SoloName => $"Solo {primitive.Label}";
    public string Note { get; } = EffectMaterials.Limitations(primitive);
    public bool HasNote => Note.Length > 0;
    /// <summary>A primitive that only starts other effects shows and hides those.</summary>
    public bool CanShow => primitive.IsDrawn || !primitive.Starts.IsEmpty;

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
    private EffectView _view;
    private sealed record Prepared(EffectPreview Preview, EffectMaterials Materials, EffectView View, EffectGround? Ground);
    private Prepared? _prepared;
    private bool _resetting;
    /// <summary>The ground of the last load, which can still be running.</summary>
    private EffectGround? _requestedGround;
    private bool _updatingSolo;
    private CancellationTokenSource? _loading, _indexing;
    private EffectTimeline? _timeline;
    internal Task Indexing { get; private set; } = Task.CompletedTask;

    internal Func<SoundOptions> SoundOptions { get; set; } = static () => new();
    internal EventSoundsViewModel Sounds { get; }
    private readonly DispatcherTimer _soundTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private EffectSoundTrack? _soundTrack;
    private int _soundRevision;

    public EffectPlayer()
    {
        InitializeComponent();
        Sounds = new(() => SoundOptions());
        SoundTools.DataContext = Sounds;
        _soundTimer.Tick += (_, _) =>
        {
            Sounds.Tick();
            _soundTimer.IsEnabled = Sounds.IsOpen(this);
        };
        SizeChanged += (_, e) => HeaderScroll.MaxHeight = Math.Clamp(e.NewSize.Height * .33, 62, 215);
        RendererSelector.ItemsSource = Enum.GetValues<GameRenderer>();
        RendererSelector.SelectedItem = Viewport.Target;
        RendererSelector.SelectionChanged += async (_, _) =>
        {
            if (RendererSelector.SelectedItem is not GameRenderer target) return;
            Viewport.Target = target;
            if (_requested != null) await LoadAsync(_requested);
        };
        Repeat.IsCheckedChanged += (_, _) => Indexing = CreateSceneAsync();
        Viewport.ComparisonChanged += () =>
        {
            Seed.IsEnabled = Repeat.IsEnabled = !Viewport.HoldingReference;
            UpdateEventButtons();
        };
        Seed.ValueChanged += (_, _) => Indexing = CreateSceneAsync();
        Floor.IsCheckedChanged += (_, _) => UpdateVisible();
        Impacts.IsCheckedChanged += async (_, _) =>
        {
            if (Impacts.IsChecked == true) Floor.IsChecked = true;
            await ChangeGroundAsync();
        };
        Slope.ValueChanged += async (_, _) => await ChangeGroundAsync();
        Wall.IsCheckedChanged += async (_, _) => await ChangeGroundAsync();
        WallDistance.ValueChanged += async (_, _) => await ChangeGroundAsync();
        PointAtWall.IsCheckedChanged += async (_, _) => await ChangeGroundAsync();
        GroundDistance.ValueChanged += async (_, _) => await ChangeGroundAsync();
        PointDown.IsCheckedChanged += async (_, _) => await ChangeGroundAsync();
        Guides.IsCheckedChanged += (_, _) =>
        {
            Viewport.ShowGuides = Guides.IsChecked == true;
            Playback.Refresh();
        };
        Descendants.SelectionChanged += (_, _) =>
        {
            var detail = Descendants.SelectedItem as SpawnDetail;
            SampleValues.Text = detail?.Describe() ?? "";
            SelectWarning.IsVisible = detail != null && _materials?.Links.Any(link =>
                ReferenceEquals(link.Block, detail.Primitive.SourceBlock)) == true;
        };
        SelectWarning.Click += (_, _) =>
        {
            if (Descendants.SelectedItem is SpawnDetail detail && _materials != null)
                WarningsChanged?.Invoke(_materials.Links.OrderByDescending(link =>
                    ReferenceEquals(link.Block, detail.Primitive.SourceBlock)).ToArray());
        };
        Playback.Refreshed += () =>
        {
            SyncSounds();
            if (_scene != null) Counts.Text = _scene.Counts(Clock.Position);
            if (_timeline?.Scrub(Clock.Position) != true) return;
            Descendants.ItemsSource = null;
            EventDetails.Text = $"{_timeline.Events.Count} events";
            foreach (var component in _components) component.Selected = false;
        };
        PreviousEvent.Click += (_, _) => StepEvent(-1);
        NextEvent.Click += (_, _) => StepEvent(1);
        Playback.Attach(Viewport, Status, [0.1, 0.25, 0.5, 1, 2], 0.01, () => false);
    }

    internal event Action<PreviewWarning[]>? WarningsChanged;

    private void SyncSounds()
    {
        if (_soundTrack == null) return;
        bool running = Clock.IsRunning;
        if (running) Sounds.Start(this);
        foreach (var sound in _soundTrack.Advance(Clock)) Sounds.Cue(sound.Label, sound.Name);
        // Only an effect that runs out may finish its sounds. A seek to the end is silent.
        if (!running && Clock.Position == Clock.Duration && Clock.Revision == _soundRevision && !Viewport.HoldingReference) Sounds.Finish(this);
        else if (!running) Sounds.Silence(this);
        _soundRevision = Clock.Revision;
        _soundTimer.IsEnabled = Sounds.IsOpen(this);
    }

    /// <summary>Goes silent when the profile or the row no longer has this effect.</summary>
    internal void ClearSounds()
    {
        _soundTrack = null;
        Sounds.SetSounds(null, []);
    }

    public bool ShowPrimitives { get => ListToggle.IsChecked == true; set => ListToggle.IsChecked = value; }

    public void FocusView() => Viewport.Focus();
    public void CancelLoading()
    {
        _loading?.Cancel();
        _indexing?.Cancel();
    }

    /// <summary>Opens an effect. A new version of the effect that is already open keeps hidden primitives, seed
    /// and time, and plays the old version until the new one is ready.</summary>
    public Task SetEffectAsync(EffectPreview preview)
    {
        bool refresh = _requested?.IsSameEffect(preview) == true;
        _requested = preview;
        if (!refresh)
        {
            Viewport.ClearReference();
            _prepared = null;
            _resetting = true;
            Seed.Value = 0;
            // Impacts first, so that the other two do not load the effect.
            _requestedGround = null;
            Impacts.IsChecked = false;
            Repeat.IsChecked = PointDown.IsChecked = false;
            GroundDistance.Value = 1;
            Wall.IsChecked = PointAtWall.IsChecked = false;
            WallDistance.Value = 32;
            Slope.Value = 0;
            Floor.IsChecked = preview.Effect.Primitives.Any(p => p.Type == EffectPrimitiveType.Light);
            _resetting = false;
        }

        return LoadAsync(preview);
    }

    private EffectGround? Ground => Impacts.IsChecked == true
        ? new((float)(GroundDistance.Value ?? 1), PointDown.IsChecked == true,
            Wall.IsChecked == true ? (float)(WallDistance.Value ?? 32) : null, (float)(Slope.Value ?? 0),
            PointAtWall.IsChecked == true) : null;

    /// <summary>The ground changes where copies go, and so the size of the effect.</summary>
    private Task ChangeGroundAsync() => _resetting || _requested == null || Ground == _requestedGround
        ? Task.CompletedTask : LoadAsync(_requested);

    private void Display(EffectPreview preview, EffectComponent[] last)
    {
        // Changing the component list can synchronously fire visibility handlers.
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
        var (effect, profile, ground) = (preview.Effect, preview.Profile, Ground);
        _requestedGround = ground;
        _loading?.Cancel();
        _indexing?.Cancel();
        using var loading = new CancellationTokenSource();
        _loading = loading;
        Loading.IsVisible = _scene == null;
        if (_scene == null) Warnings.Text = "";
        try
        {
            var materials = await EffectMaterials.PrepareAsync(effect, profile, Viewport.Target, loading.Token);
            var view = await Task.Run(() => EffectView.Find(effect, materials, ground), loading.Token);
            if (loading.IsCancellationRequested) return;
            _prepared = new(preview, materials, Viewport.HoldingReference ? _view : view, ground);
            await (Indexing = CreateSceneAsync());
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

    private async Task CreateSceneAsync()
    {
        if (_prepared is not { } prepared) return;
        _indexing?.Cancel();
        using var request = new CancellationTokenSource();
        _indexing = request;
        if (_timeline == null) EventDetails.Text = "Reading events…";
        try
        {
            // Coalesce seed and repeat changes made in the same UI turn.
            await Task.Yield();
            request.Token.ThrowIfCancellationRequested();
            var timeline = new EffectTimeline();
            int seed = (int)(Seed.Value ?? 0);
            var scene = new EffectScene(prepared.Preview.Effect, prepared.Materials, prepared.View, seed,
                Repeat.IsChecked == true, prepared.Ground, timeline);
            await Task.Run(() => scene.IndexEvents(timeline, request.Token), request.Token);
            if (request.IsCancellationRequested) return;

            bool reset = _preview?.IsSameEffect(prepared.Preview) != true;
            if (!ReferenceEquals(prepared.Preview, _preview)) Display(prepared.Preview, reset ? [] : _components);
            (_materials, _view) = (prepared.Materials, prepared.View);
            _scene = scene;
            _timeline = timeline;
            Warnings.Text = string.Join(Environment.NewLine, _materials.Warnings);
            WarningsChanged?.Invoke(_materials.Links);
            Descendants.ItemsSource = null;
            var end = scene.Duration + Rest;
            Playback.SetDuration(end < EffectSimulator.MaxDuration ? end : EffectSimulator.MaxDuration);
            if (reset)
            {
                Viewport.ResetView();
                Clock.Restart();
            }
            _soundTrack = new(timeline.Sounds(), Clock);
            Sounds.SetSounds(prepared.Preview.Profile, _soundTrack.Names);
            var lanes = timeline.Events.ToLookup(e => e.Primitive);
            for (int i = 0; i < _components.Length; i++)
            {
                _components[i].Selected = false;
                _components[i].SetTrack(new(timeline.Duration, lanes[i].ToArray()));
            }
            UpdateEventButtons();
            Interval.Text = $"0–{timeline.Duration} ms · gold spawns · blue lifetimes" +
                (timeline.Truncated ? $" · first {EffectTimeline.Limit} events" : "") +
                (timeline.Omitted > 0 ? $" · {timeline.Omitted} details omitted at index limit" : "");
            EventDetails.Text = $"{timeline.Events.Count} events";
            Viewport.Seed = seed;
            Viewport.SetEffect(scene);
            UpdateVisible();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!request.IsCancellationRequested) Warnings.Text = $"Unable to index effect events. {ex.Message}";
        }
        finally
        {
            if (_indexing == request)
            {
                _indexing = null;
                if (_timeline == null) EventDetails.Text = "";
            }
        }
    }

    private void UpdateEventButtons() =>
        PreviousEvent.IsEnabled = NextEvent.IsEnabled = !Viewport.HoldingReference && _timeline?.Events.Count > 0;

    private void StepEvent(int direction)
    {
        if (_timeline?.Step(Clock.Position, direction, Clock.Loop) is not { } item) return;
        Clock.Pause();
        Clock.Seek(TimeSpan.FromMilliseconds(item.Start));
        Playback.Refresh();
        Descendants.ItemsSource = _timeline.Detail(item.Seed)?.Descendants().ToArray();
        Descendants.SelectedIndex = 0;
        var component = _components[item.Primitive];
        foreach (var other in _components) other.Selected = other == component;
        string life = item.End == long.MaxValue ? "persistent" : $"{item.End - item.Start} ms life";
        EventDetails.Text = $"{component.Label} · {item.Start} ms · delay {item.Delay} ms · {life}";
        Components.ContainerFromIndex(item.Primitive)?.BringIntoView();
    }

    private void OnComponentChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_updatingSolo || e.PropertyName is not (nameof(EffectComponent.IsSolo) or nameof(EffectComponent.IsShown))) return;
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
