using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Services;
using JediEdit.Services.Audio;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>The outline, format and levels of the chosen copy, with a zoomed view and a selected range.
/// Needs no audio device. Positions are frames of the file. Use it from the UI thread.</summary>
internal sealed class SoundWaveformViewModel : ViewModelBase, IDisposable
{
    private const int MinimumBuckets = 64;
    private static readonly TimeSpan MeasureDelay = TimeSpan.FromMilliseconds(150);

    private readonly SoundComparisonViewModel _sounds;
    private readonly TimeProvider _time;
    private SoundCopy? _copy;
    private CancellationTokenSource? _load, _measure;
    private long _anchor;
    private bool _disposed;

    internal SoundWaveformViewModel(SoundComparisonViewModel sounds, TimeProvider? time = null)
    {
        _sounds = sounds;
        _time = time ?? TimeProvider.System;
        sounds.PropertyChanged += OnSoundsChanged;
        Loading = LoadAsync();
    }

    private void OnSoundsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SoundComparisonViewModel.Selected) && _sounds.Selected != _copy) Loading = LoadAsync();
    }

    /// <summary>Complete once the chosen copy or the selection is measured. Neither ever faults.</summary>
    internal Task Loading { get; private set; }
    internal Task Measuring { get; private set; } = Task.CompletedTask;

    internal SoundWaveform? Waveform { get; private set; }
    internal SoundMeasurement? Selection { get; private set; }
    public long Frames => Waveform?.Frames ?? 0;
    public bool HasWaveform => Waveform != null;
    public string Summary { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = "Reading sound…";

    /// <summary>The first visible frame.</summary>
    public double ViewStart
    {
        get;
        set
        {
            if (!double.IsFinite(value)) return;
            value = Math.Clamp(Math.Round(value), 0, MaximumStart);
            if (field == value) return;
            field = value;
            RaiseView();
        }
    }
    public long ViewFrames { get; private set; }
    public double MaximumStart => Math.Max(0, Frames - ViewFrames);
    public bool CanZoomIn => ViewFrames > MinimumView;
    public bool CanZoomOut => ViewFrames < Frames;
    private long MinimumView => Waveform == null ? 0 : Math.Min(Frames, MinimumBuckets * Waveform.FramesPerBucket);

    internal long Cursor { get; private set; }
    internal long SelectionStart => Math.Min(_anchor, Cursor);
    /// <summary>The first frame after the selection.</summary>
    internal long SelectionEnd => Math.Max(_anchor, Cursor);
    public bool HasSelection => _anchor != Cursor;
    public string SelectionText => !HasWaveform ? "" : !HasSelection ? $"Cursor {Time(Cursor)}" :
        $"Selection {Time(SelectionStart)} to {Time(SelectionEnd)} · {Time(SelectionEnd - SelectionStart)}" +
        (Selection is { } range ? " · " + Levels(range) : _problem.Length > 0 ? " · " + _problem : "");
    private string _problem = "";

    private async Task LoadAsync()
    {
        _load?.Cancel();
        // A later copy cancels this, so it is not disposed here.
        var load = _load = new CancellationTokenSource();
        var copy = _copy = _sounds.Selected;
        Show(null, "Reading sound…");
        if (copy == null || _disposed) return;
        try
        {
            var waveform = await Task.Run(() => SoundWaveform.Read(copy.Read(load.Token), load.Token), load.Token);
            if (load.IsCancellationRequested) return;
            var found = waveform.Measurement;
            string channels = found.Channels switch { 1 => "Mono", 2 => "Stereo", int count => $"{count} channels" };
            Show(waveform, string.Create(CultureInfo.InvariantCulture,
                $"{Text(found.Duration)} · {channels} · {found.Rate:N0} Hz · {waveform.Encoding} · {Levels(found)}"));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (IsReadError(ex))
        {
            if (!load.IsCancellationRequested) Show(null, "No waveform. " + ex.Message);
        }
    }

    private void Show(SoundWaveform? waveform, string summary)
    {
        Waveform = waveform;
        Summary = summary;
        ViewFrames = Frames;
        ViewStart = 0;
        Select(0, 0);
        this.RaisePropertyChanged(nameof(HasWaveform));
        RaiseView();
    }

    /// <summary>Selects from a fixed end to the cursor. Equal positions only place the cursor.</summary>
    internal void Select(long anchor, long cursor)
    {
        _measure?.Cancel();
        Selection = null;
        _problem = "";
        _anchor = Math.Clamp(anchor, 0, Frames);
        Cursor = Math.Clamp(cursor, 0, Frames);
        if (HasSelection) Measuring = MeasureAsync(SelectionStart, SelectionEnd);
        RaiseSelection();
    }

    internal void MoveCursor(long frame, bool extend)
    {
        frame = Math.Clamp(frame, 0, Frames);
        Select(extend ? _anchor : frame, frame);
        if (frame < ViewStart) ViewStart = frame;
        else if (frame > ViewStart + ViewFrames) ViewStart = frame - ViewFrames;
    }

    private async Task MeasureAsync(long start, long end)
    {
        var measure = _measure = new CancellationTokenSource();
        var copy = _copy!;
        try
        {
            // Dragging changes the range many times before it settles.
            await Task.Delay(MeasureDelay, _time, measure.Token);
            var found = await Task.Run(() => SoundMeasurement.Read(copy.Read(measure.Token), measure.Token, start, end), measure.Token);
            if (measure.IsCancellationRequested) return;
            Selection = found;
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) when (IsReadError(ex))
        {
            if (measure.IsCancellationRequested) return;
            _problem = ex.Message;
        }
        RaiseSelection();
    }

    /// <summary>Shows a factor of the current range and keeps <paramref name="center"/> at the same place.</summary>
    internal void Zoom(double factor, double center)
    {
        if (Waveform == null) return;
        double share = (center - ViewStart) / ViewFrames;
        ShowRange(center - share * ViewFrames * factor, (long)Math.Round(ViewFrames * factor));
    }

    internal void ShowRange(double start, long frames)
    {
        ViewFrames = Math.Clamp(frames, MinimumView, Frames);
        ViewStart = start;
        // A smaller range can keep its start, and a larger one can push it back.
        ViewStart = Math.Min(ViewStart, MaximumStart);
        RaiseView();
    }

    // The buttons zoom around the cursor while it is visible.
    private double Center => Cursor >= ViewStart && Cursor <= ViewStart + ViewFrames ? Cursor : ViewStart + ViewFrames / 2.0;
    public void ZoomIn() => Zoom(0.5, Center);
    public void ZoomOut() => Zoom(2, Center);
    public void ShowAll() => ShowRange(0, Frames);
    public void ShowSelection() => ShowRange(SelectionStart, SelectionEnd - SelectionStart);

    internal double Seconds(double frame) => Waveform == null ? 0 : frame / Waveform.Measurement.Rate;
    private string Time(long frame) => Text(TimeSpan.FromSeconds(Seconds(frame)));
    private static string Text(TimeSpan time) => string.Create(CultureInfo.InvariantCulture,
        $"{(long)time.TotalMinutes}:{time.Seconds:00}.{time.Milliseconds:000}");

    private static string Levels(SoundMeasurement found) => SoundLevels.Decibels(found.Peak) is { } peak
        ? string.Create(CultureInfo.InvariantCulture, $"Peak {peak:0.0} dBFS · RMS {SoundLevels.Decibels(found.Rms):0.0} dBFS") : "Silent";

    private static bool IsReadError(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException
        or NotSupportedException or InvalidOperationException;

    private void RaiseView()
    {
        this.RaisePropertyChanged(nameof(ViewFrames));
        this.RaisePropertyChanged(nameof(MaximumStart));
        this.RaisePropertyChanged(nameof(ViewStart));
        this.RaisePropertyChanged(nameof(CanZoomIn));
        this.RaisePropertyChanged(nameof(CanZoomOut));
    }

    private void RaiseSelection()
    {
        this.RaisePropertyChanged(nameof(HasSelection));
        this.RaisePropertyChanged(nameof(SelectionText));
    }

    public void Dispose()
    {
        _disposed = true;
        _sounds.PropertyChanged -= OnSoundsChanged;
        _load?.Cancel();
        _measure?.Cancel();
    }
}
