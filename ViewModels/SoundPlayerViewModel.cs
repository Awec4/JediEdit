using System;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Services.Audio;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>Plays one sound on request. Use it from the UI thread and call <see cref="Tick"/> while it plays.</summary>
internal sealed class SoundPlayerViewModel(SoundOptions options, TimeProvider? time = null) : ViewModelBase, IDisposable
{
    internal static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(1);
    // The device still holds the last samples when the clip runs out.
    internal static readonly TimeSpan DrainTime = TimeSpan.FromMilliseconds(200);

    /// <summary>State shared with the audio thread, guarded by its own lock.</summary>
    private sealed class Feed(SoundClip clip, long frame, float volume)
    {
        private readonly Lock _gate = new();
        private bool _stopped, _ended, _failed;
        private long _callbacks;

        internal (long Callbacks, long Frame, bool Ended, bool Failed) State
        {
            get { lock (_gate) return (_callbacks, frame, _ended, _failed); }
        }

        internal bool Stopped { get { lock (_gate) return _stopped; } }

        /// <summary>Goes on with another clip, at the same time by default. No later callback touches the old one.</summary>
        internal void Swap(SoundClip next, long? at = null)
        {
            lock (_gate)
            {
                frame = at ?? frame;
                next.Seek(frame);
                clip = next;
                _ended = false;
            }
        }

        internal void SetVolume(float value) { lock (_gate) volume = value; }

        internal void Seek(long target)
        {
            lock (_gate)
            {
                clip.Seek(target);
                frame = target;
                _ended = false;
            }
        }

        /// <summary>No later callback touches the clip once this returns.</summary>
        internal void Stop() { lock (_gate) _stopped = true; }

        internal void Fill(Span<float> buffer)
        {
            lock (_gate)
            {
                _callbacks++;
                int count = 0;
                if (!_stopped && !_ended)
                {
                    // An exception would leave through native code and end the process.
                    try { count = clip.Read(buffer); }
                    catch (Exception) { _failed = true; }
                    frame += count / SoundClip.Channels;
                    _ended = count < buffer.Length;
                    foreach (ref float sample in buffer[..count]) sample *= volume;
                }
                buffer[count..].Clear();
            }
        }
    }

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private SoundClip? _clip;
    private Feed? _feed;
    private ISoundOutput? _output;
    private long _frame;
    private long _callbacks;
    private long _lastCallback;
    private long? _endedAt;
    private bool _disposed;

    /// <summary>Completes once the device of the last playback has opened or failed. Never faults.</summary>
    internal Task Opening { get; private set; } = Task.CompletedTask;
    /// <summary>Completes once the device of the last playback is released. Never faults.</summary>
    internal Task Closing { get; private set; } = Task.CompletedTask;

    /// <summary>Asked repeatedly once a sound is over, with the length of the silence since then. True keeps the
    /// device open, for example to call <see cref="Next"/>.</summary>
    internal Func<TimeSpan, bool>? Ended { get; init; }

    public bool IsPlaying => _feed != null;
    public bool CanPlay => _clip != null;
    public string PlayLabel => IsPlaying ? "Stop" : "Play";
    public double Duration => (double)(_clip?.Frames ?? 0) / SoundClip.Rate;
    /// <summary>A useful arrow key step for both short effects and music.</summary>
    public double Step => Math.Clamp(Duration / 20, 0.01, 5);
    public string TimeText => $"{Format(Position)} / {Format(Duration)}";
    public string Message { get; internal set => this.RaiseAndSetIfChanged(ref field, value); } = "";

    public double Position
    {
        get => (double)_frame / SoundClip.Rate;
        set
        {
            if (_clip == null || !double.IsFinite(value)) return;
            long frame = Math.Clamp((long)Math.Round(value * SoundClip.Rate), 0, _clip.Frames);
            // The slider writes back the position it was just given.
            if (Math.Abs(frame - _frame) <= 1) return;
            _feed?.Seek(frame);
            _endedAt = null;
            SetFrame(frame);
        }
    }

    public double Volume
    {
        get => options.Volume;
        set
        {
            if (!double.IsFinite(value) || options.Volume == value) return;
            options.Volume = Math.Clamp(value, 0, 1);
            _feed?.SetVolume((float)options.Volume);
            this.RaisePropertyChanged();
        }
    }

    internal async Task LoadAsync(Func<CancellationToken, byte[]> read, CancellationToken token)
    {
        var clip = await Task.Run(() => SoundClip.Open(read(token), token), token);
        if (_disposed || token.IsCancellationRequested)
        {
            clip.Dispose();
            token.ThrowIfCancellationRequested();
            return;
        }
        Stop();
        _frame = 0;
        Replace(clip)?.Dispose();
    }

    /// <summary>Changes the clip and keeps the elapsed time. Returns the old clip, which the caller then owns.
    /// Playback stops if the new clip has already ended at that time.</summary>
    internal SoundClip? Replace(SoundClip? clip)
    {
        var old = _clip;
        long frame = _feed?.State.Frame ?? _frame;
        Message = "";
        if (clip != null && frame < clip.Frames) _feed?.Swap(clip);
        else
        {
            if (IsPlaying && clip != null) Message = $"This copy ends at {Format((double)clip.Frames / SoundClip.Rate)}.";
            Stop();
        }
        _endedAt = null;
        _clip = clip;
        // Before the duration, because the slider writes back a position beyond its new maximum.
        if (clip != null) _frame = Math.Min(frame, clip.Frames);
        this.RaisePropertyChanged(nameof(CanPlay));
        this.RaisePropertyChanged(nameof(Duration));
        this.RaisePropertyChanged(nameof(Step));
        SetFrame(_frame);
        return old;
    }

    /// <summary>Plays another clip from its start on the open device. Returns the old clip, which the caller then owns.</summary>
    internal SoundClip? Next(SoundClip clip)
    {
        var old = _clip;
        _clip = clip;
        _endedAt = null;
        _feed?.Swap(clip, 0);
        this.RaisePropertyChanged(nameof(Duration));
        this.RaisePropertyChanged(nameof(Step));
        SetFrame(0);
        return old;
    }

    public void Toggle()
    {
        if (!IsPlaying) Play();
        else
        {
            Stop();
            SetFrame(0);
        }
    }

    internal void Play()
    {
        if (_disposed || IsPlaying || _clip is not { } clip) return;
        options.StopCurrent?.Invoke();
        options.StopCurrent = Stop;
        if (_frame >= clip.Frames) _frame = 0;
        clip.Seek(_frame);
        _feed = new Feed(clip, _frame, (float)options.Volume);
        _endedAt = null;
        Message = "";
        Opening = OpenAsync(_feed);
        RaisePlaying();
    }

    private async Task OpenAsync(Feed feed)
    {
        ISoundOutput? output = null;
        try
        {
            output = await Task.Run(() =>
            {
                if (feed.Stopped) return null;
                var opened = options.Output();
                try { opened.Start(feed.Fill); }
                catch
                {
                    opened.Dispose();
                    throw;
                }
                return opened;
            });
        }
        catch (Exception ex)
        {
            if (_feed != feed) return;
            Stop();
            Message = "No audio output is available. " + ex.GetBaseException().Message;
            return;
        }
        if (_feed != feed)
        {
            Release(output);
            return;
        }
        _output = output;
        _callbacks = 0;
        _lastCallback = _time.GetTimestamp();
    }

    /// <summary>Updates the position and notices the end of the sound or a lost device.</summary>
    internal void Tick()
    {
        if (_feed is not { } feed || _output == null) return;
        var state = feed.State;
        SetFrame(Math.Min(state.Frame, _clip!.Frames));
        if (state.Failed)
        {
            Stop();
            Message = "This sound could not be decoded further.";
        }
        else if (state.Callbacks != _callbacks)
        {
            _callbacks = state.Callbacks;
            _lastCallback = _time.GetTimestamp();
            if (!state.Ended) _endedAt = null;
            else if (_endedAt is not { } ended) _endedAt = _lastCallback;
            else if (_time.GetElapsedTime(ended) - DrainTime is var silence && silence >= TimeSpan.Zero && Ended?.Invoke(silence) != true)
            {
                Stop();
                SetFrame(0);
            }
        }
        // The output still claims to run after its device is gone.
        else if (_time.GetElapsedTime(_lastCallback) >= StallLimit)
        {
            Stop();
            Message = "The audio output stopped. Check the device, then press Play.";
        }
    }

    /// <summary>Goes silent and releases the device. Keeps the position.</summary>
    internal void Stop()
    {
        if (_feed is not { } feed) return;
        feed.Stop();
        _feed = null;
        if (options.StopCurrent == Stop) options.StopCurrent = null;
        Release(_output);
        _output = null;
        RaisePlaying();
    }

    private void Release(ISoundOutput? output)
    {
        if (output == null) return;
        var previous = Closing;
        Closing = Task.Run(async () =>
        {
            await previous;
            try { output.Dispose(); }
            catch (Exception) { /* The device is already gone. */ }
        });
    }

    private void SetFrame(long frame)
    {
        _frame = frame;
        this.RaisePropertyChanged(nameof(Position));
        this.RaisePropertyChanged(nameof(TimeText));
    }

    private void RaisePlaying()
    {
        this.RaisePropertyChanged(nameof(IsPlaying));
        this.RaisePropertyChanged(nameof(PlayLabel));
    }

    private static string Format(double seconds)
    {
        long tenths = (long)(seconds * 10);
        return $"{tenths / 600}:{tenths / 10 % 60:00}.{tenths % 10}";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        _clip?.Dispose();
        _clip = null;
    }
}
