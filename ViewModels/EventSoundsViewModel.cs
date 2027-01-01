using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Audio;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>Plays the sounds of preview events while their timeline runs. Off until the user turns it on. Muted events
/// still update <see cref="Marker"/>. Use it from the UI thread and call <see cref="Tick"/> while it is open.</summary>
internal sealed class EventSoundsViewModel(Func<SoundOptions> options, TimeProvider? time = null) : ViewModelBase
{
    internal const int MaxSeconds = 30;
    private const long MaxBytes = 64L * FileSizeLimits.MiB;
    private const long MaxDecoded = 64L * FileSizeLimits.MiB;

    private sealed record Entry(byte[]? Bytes, string Problem)
    {
        internal Task<float[]?>? Decoding { get; set; }
    }

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly SoundMixer _mixer = new();
    private SoundPlayerViewModel? _player;
    private Dictionary<string, Entry> _bank = new(StringComparer.OrdinalIgnoreCase);
    private GameProfile? _profile;
    private string[] _names = [];
    private CancellationTokenSource? _load;
    private object? _owner;
    private bool _finishing;
    private long _quietSince;
    private int _session, _pending;
    private long _decoded;

    /// <summary>Completes once the current sounds are read. Never faults.</summary>
    internal Task Loading { get; private set; } = Task.CompletedTask;
    /// <summary>Completes once the last event is audible or dropped. Never faults.</summary>
    internal Task Starting { get; private set; } = Task.CompletedTask;
    internal Task Opening => _player?.Opening ?? Task.CompletedTask;
    internal int Voices => _mixer.Voices;
    internal int Events { get; private set; }

    public bool HasSounds => _names.Length > 0;
    public string Marker { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = "";
    public string Message { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = "";

    public bool Enabled
    {
        get;
        set
        {
            if (field == value) return;
            this.RaiseAndSetIfChanged(ref field, value);
            if (value) Loading = LoadAsync();
            else
            {
                Close();
                _load?.Cancel();
                _bank = new(StringComparer.OrdinalIgnoreCase);
                Message = "";
            }
        }
    }

    /// <summary>Replaces the sounds that events can name. Reads them only while sounds are on.</summary>
    internal void SetSounds(GameProfile? profile, IEnumerable<string> names)
    {
        Close();
        bool had = HasSounds;
        _profile = profile;
        _names = [.. names.Distinct(StringComparer.OrdinalIgnoreCase)];
        _load?.Cancel();
        _bank = new(StringComparer.OrdinalIgnoreCase);
        Marker = Message = "";
        if (had != HasSounds) this.RaisePropertyChanged(nameof(HasSounds));
        if (Enabled) Loading = LoadAsync();
    }

    private async Task LoadAsync()
    {
        _load?.Cancel();
        if (_profile is not { } profile || _names.Length == 0) return;
        var load = new CancellationTokenSource();
        _load = load;
        var names = _names;
        try
        {
            var bank = await Task.Run(() => Read(profile, names, load.Token), load.Token);
            if (_load != load) return;
            (_bank, _decoded) = (bank, 0);
            var problems = names.Where(n => bank[n].Bytes == null).ToArray();
            Message = problems.Length == 0 ? "" : $"{problems.Length} of {names.Length} sounds cannot be played. " +
                string.Join(", ", problems.Take(3).Select(n => $"{n} ({bank[n].Problem})")) + (problems.Length > 3 ? "…" : "");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (_load == load) Message = "Cannot read the sounds. " + ex.Message;
        }
    }

    private static Dictionary<string, Entry> Read(GameProfile profile, string[] names, CancellationToken token)
    {
        var bank = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        var resolver = AssetResolver.ForScan(profile);
        long total = 0;
        foreach (string name in names)
        {
            token.ThrowIfCancellationRequested();
            bank[name] = Load(name);
        }
        return bank;

        Entry Load(string name)
        {
            // The game replaces these with the voice of each player model.
            if (name.StartsWith('*')) return new(null, "depends on the player model");
            try
            {
                if (AssetReferences.FindSource(profile, new("sound", name), resolver) is not { } source) return new(null, "missing");
                var bytes = AssetResolver.ReadSource(source, AssetResolver.MaxAssetBytes, token);
                if (total + bytes.Length > MaxBytes) return new(null, "over the 64 MiB limit");
                total += bytes.Length;
                return new(bytes, "");
            }
            catch (Exception ex) when (SoundComparisonViewModel.IsReadError(ex)) { return new(null, "unreadable"); }
        }
    }

    internal bool IsOpen(object owner) => _owner == owner && _player?.IsPlaying == true;

    /// <summary>Opens the device when a timeline starts. Later calls of the same owner do nothing, so a sound that the
    /// user plays elsewhere is not interrupted again.</summary>
    internal void Start(object owner)
    {
        if (!Enabled || _owner == owner && !_finishing) return;
        bool open = IsOpen(owner);
        _finishing = false;
        if (open) return;
        Close();
        _owner = owner;
        _player = new SoundPlayerViewModel(options(), _time);
        _player.Replace(_mixer);
        _player.Play();
    }

    /// <summary>The timeline ran out. What plays now goes on to its end.</summary>
    internal void Finish(object owner)
    {
        if (_owner != owner || _finishing) return;
        _finishing = true;
        _quietSince = _time.GetTimestamp();
    }

    /// <summary>Goes silent at once, for a pause, a seek or a hidden preview.</summary>
    internal void Silence(object owner) { if (_owner == owner) Close(); }

    private void Close()
    {
        _session++;
        _owner = null;
        _finishing = false;
        _mixer.Clear();
        // Not disposed, because the next start reuses the mixer.
        _player?.Stop();
        _player = null;
    }

    internal void Tick()
    {
        if (_player is not { } player) return;
        player.Tick();
        if (!player.IsPlaying)
        {
            if (player.Message.Length > 0) Message = player.Message;
            _mixer.Clear();
            return;
        }
        if (!_finishing) return;
        if (_mixer.Voices > 0 || _pending > 0) _quietSince = _time.GetTimestamp();
        else if (_time.GetElapsedTime(_quietSince) >= SoundPlayerViewModel.DrainTime) Close();
    }

    /// <summary>Marks an event and plays its sound unless it is muted or <paramref name="silent"/> says why not.</summary>
    internal void Cue(string label, string name, string silent = "")
    {
        Events++;
        _bank.TryGetValue(name, out var entry);
        bool open = _player?.IsPlaying == true;
        string state = silent.Length > 0 ? silent : !Enabled ? "muted" : entry?.Problem is { Length: > 0 } problem ? problem
            : entry == null || !open ? "not ready" : "";
        Marker = $"{label} · {name}" + (state.Length > 0 ? $" · {state}" : "");
        if (state.Length == 0) Starting = PlayAsync(entry!);
    }

    private async Task PlayAsync(Entry entry)
    {
        int session = _session;
        _pending++;
        try
        {
            if (entry.Decoding == null && _decoded > MaxDecoded)
            {
                foreach (var other in _bank.Values) other.Decoding = null;
                _decoded = 0;
            }
            bool first = entry.Decoding == null;
            var samples = await (entry.Decoding ??= Task.Run(() => Decode(entry.Bytes!)));
            if (samples == null)
            {
                Marker += " · cannot be decoded";
                return;
            }
            if (first) _decoded += samples.Length * sizeof(float);
            if (session == _session) _mixer.Add(samples);
        }
        finally { _pending--; }
    }

    private static float[]? Decode(byte[] bytes)
    {
        try
        {
            using var clip = SoundClip.Open(bytes, default);
            var samples = new float[Math.Min(clip.Frames, MaxSeconds * SoundClip.Rate) * SoundClip.Channels];
            int count = clip.Read(samples);
            return count == samples.Length ? samples : samples[..count];
        }
        catch (Exception) { return null; }
    }
}
