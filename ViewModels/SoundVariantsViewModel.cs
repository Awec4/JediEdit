using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Services;
using JediEdit.Services.Audio;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>One numbered sound and what measuring it found.</summary>
internal sealed class SoundVariant(AssetRow row, VariantName name) : ViewModelBase
{
    // The staged bytes of the moment when the window opened.
    private readonly AssetReplacement? _payload = row.Change?.Payload;

    internal AssetRow Row => row;
    internal VariantName Name => name;
    internal string Path { get; } = row.GamePath;
    public string FileName => Path[(Path.LastIndexOf('/') + 1)..];
    public string Origin => row.Origin;
    internal SoundMeasurement? Measurement { get; set; }
    internal string Fingerprint { get; set; } = "";
    /// <summary>Why this sound cannot be decoded, or empty.</summary>
    internal string Problem { get; set; } = "";
    public bool HasProblem => Problem.Length > 0;
    public string Details
    {
        get;
        internal set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasProblem));
            this.RaisePropertyChanged(nameof(AccessibleName));
        }
    } = "Measuring…";
    public string AccessibleName => $"{FileName}, {Details}, {Origin}";
    internal byte[] Read(CancellationToken token) =>
        SaveService.ReadMember(row.Member, _payload, AssetResolver.MaxAssetBytes, token);
}

/// <summary>Compares the numbered variants of a sound, plays them in a row and plans new numbers for them.
/// Use it from the UI thread.</summary>
internal sealed class SoundVariantsViewModel : ViewModelBase, IDisposable
{
    private readonly Action<IReadOnlyList<(AssetRow Row, string Path)>, bool> _rename;
    private CancellationTokenSource _measure = new();
    private CancellationTokenSource? _play;
    private IEnumerator<SoundVariant>? _order;
    private Task<SoundClip?>? _next;
    private bool _disposed;

    /// <param name="rename">Checks the new paths and throws if they collide. Stages them when its second argument is true.</param>
    internal SoundVariantsViewModel(IReadOnlyList<VariantSet<AssetRow>> sets, AssetRow? selected, SoundOptions options,
        Action<IReadOnlyList<(AssetRow Row, string Path)>, bool> rename, TimeProvider? time = null)
    {
        _rename = rename;
        Sets = sets;
        Player = new(options, time) { Ended = Continue };
        Player.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SoundPlayerViewModel.IsPlaying) && !Player.IsPlaying) EndSet();
        };
        SelectedSet = sets.FirstOrDefault(s => s.Items.Any(i => i.Item == selected)) ?? sets.FirstOrDefault();
        Selected = Items.FirstOrDefault(i => i.Row == selected) ?? Items.FirstOrDefault();
    }

    public SoundPlayerViewModel Player { get; }
    public IReadOnlyList<VariantSet<AssetRow>> Sets { get; }
    public IReadOnlyList<SoundVariant> Items { get; private set; } = [];
    public string Summary { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = "No numbered sounds were found.";
    internal Task Measuring { get; private set; } = Task.CompletedTask;
    /// <summary>Complete once the next sound of a set is ready. Never faults.</summary>
    internal Task Loading => _next ?? Starting;
    internal Task Starting { get; private set; } = Task.CompletedTask;

    public VariantSet<AssetRow>? SelectedSet
    {
        get;
        set
        {
            if (value == null || field == value) return;
            StopPlaying();
            field = value;
            Items = value.Items.Select(i => new SoundVariant(i.Item, i.Name)).ToArray();
            _startNumber = value.Items[0].Name.Number.ToString(CultureInfo.InvariantCulture);
            _digits = value.Items.Max(i => i.Name.Digits.Length).ToString(CultureInfo.InvariantCulture);
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(Items));
            this.RaisePropertyChanged(nameof(StartNumber));
            this.RaisePropertyChanged(nameof(Digits));
            Selected = Items[0];
            Summarize();
            PlanRenames();
            Measuring = MeasureAsync(Items);
        }
    }

    public SoundVariant? Selected { get; set => this.RaiseAndSetIfChanged(ref field, value); }

    private void Summarize()
    {
        var names = SelectedSet!.Items.Select(i => i.Name).ToArray();
        var gaps = SelectedSet.Gaps();
        string text = $"{names.Length} sounds, numbers {names[0].Number} to {names[^1].Number}";
        if (gaps.Count > 0)
            text += ". Missing " + string.Join(", ", gaps.Take(10).Select(g => g.First == g.Last ? $"{g.First}" : $"{g.First}–{g.Last}")) +
                (gaps.Count > 10 ? " and more" : "");
        // 9 and 10 need different widths, 01 and 2 do not.
        if (names.Any(n => n.Digits.StartsWith('0') && n.Digits.Length > 1) && names.Select(n => n.Digits.Length).Distinct().Count() > 1)
            text += ". Numbers have different widths";
        int copies = Items.Count(i => i.Row.Priority == "Winner");
        if (copies > 0) text += $". {copies} replace other copies";
        Summary = text + ".";
    }

    private async Task MeasureAsync(IReadOnlyList<SoundVariant> items)
    {
        _measure.Cancel();
        var token = (_measure = new()).Token;
        foreach (var item in items)
        {
            try
            {
                (item.Measurement, item.Fingerprint) = await Task.Run(() =>
                {
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    var found = SoundMeasurement.Read(item.Read(token), token, hash: hash);
                    if (found.Frames == 0) throw new InvalidDataException("This sound has no decodable audio.");
                    return (found, $"{found.Rate}/{found.Channels}/{Convert.ToHexString(hash.GetHashAndReset())}");
                }, token);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) when (SoundComparisonViewModel.IsReadError(ex)) { item.Problem = ex.Message; }
            if (token.IsCancellationRequested) return;
            if (item.HasProblem) item.Details = item.Problem;
        }
        var levels = items.Select(i => SoundLevels.Decibels(i.Measurement?.Rms ?? 0)).OfType<double>().Order().ToArray();
        double median = levels.Length == 0 ? 0 : (levels[(levels.Length - 1) / 2] + levels[levels.Length / 2]) / 2;
        foreach (var item in items.Where(i => i.Measurement != null)) item.Details = Describe(item, items, median);
    }

    private static string Describe(SoundVariant item, IReadOnlyList<SoundVariant> items, double median)
    {
        var found = item.Measurement!;
        string text = string.Create(CultureInfo.InvariantCulture, $"{found.Duration.TotalSeconds:0.000} s · ") +
            (SoundLevels.Decibels(found.Peak) is { } peak && SoundLevels.Decibels(found.Rms) is { } rms
                ? string.Create(CultureInfo.InvariantCulture,
                    $"Peak {peak:0.0} dBFS · RMS {rms:0.0} dBFS ({rms - median:+0.0;-0.0;±0.0} dB from the median)") : "Silent");
        string Names(IEnumerable<SoundVariant> others) => string.Join(", ", others.Take(3).Select(o => o.FileName)) +
            (others.Count() > 3 ? " and more" : "");
        var same = items.Where(o => o != item && o.Fingerprint == item.Fingerprint).ToArray();
        if (same.Length > 0) text += " · Same recording as " + Names(same);
        var number = items.Where(o => o != item && o.Name.Number == item.Name.Number).ToArray();
        if (number.Length > 0) text += " · Same number as " + Names(number);
        return text;
    }

    // Audition

    public bool IsRandom { get; set => this.RaiseAndSetIfChanged(ref field, value); }
    public bool IsRepeating { get; set => this.RaiseAndSetIfChanged(ref field, value); }
    /// <summary>Silence in seconds between two sounds.</summary>
    public decimal Interval { get; set => this.RaiseAndSetIfChanged(ref field, Math.Clamp(value, 0, 60)); } = 0.5m;
    public int Seed { get; set => this.RaiseAndSetIfChanged(ref field, value); } = 1;
    public bool IsPlayingSet => _order != null;
    public string PlayLabel => IsPlayingSet ? "Stop" : "Play set";

    public void Toggle()
    {
        if (IsPlayingSet) StopPlaying();
        else Start(Order(Items.ToArray()));
    }

    public void PlaySelected()
    {
        StopPlaying();
        if (Selected is { } item) Start([item]);
    }

    private IEnumerable<SoundVariant> Order(SoundVariant[] items)
    {
        if (IsRandom)
        {
            var order = SoundVariants.Shuffle(items.Length, Seed);
            return (IsRepeating ? order : order.Take(items.Length)).Select(i => items[i]);
        }
        return IsRepeating ? Enumerable.Repeat(items, int.MaxValue).SelectMany(i => i) : items;
    }

    private void Start(IEnumerable<SoundVariant> order)
    {
        _order = order.GetEnumerator();
        _play = new();
        RaisePlaying();
        Starting = StartAsync(_order);
    }

    private async Task StartAsync(IEnumerator<SoundVariant> order)
    {
        for (int i = 0; i <= Items.Count && Advance(); i++)
        {
            var clip = await _next!;
            if (_order != order) return;
            _next = null;
            if (clip == null) continue;
            Selected = order.Current;
            Player.Position = 0;
            Player.Replace(clip)?.Dispose();
            Player.Play();
            Advance();
            return;
        }
        EndSet();
        Player.Message = "None of these sounds can be played.";
    }

    /// <summary>Loads the next sound while the current one plays.</summary>
    private bool Advance()
    {
        for (int i = 0; i < Items.Count && _order?.MoveNext() == true; i++)
        {
            if (_order.Current.HasProblem) continue;
            _next = LoadAsync(_order.Current, _play!.Token);
            return true;
        }
        return false;
    }

    private static async Task<SoundClip?> LoadAsync(SoundVariant item, CancellationToken token)
    {
        try { return await Task.Run(() => SoundClip.Open(item.Read(token), token), token); }
        catch (Exception ex) when (ex is OperationCanceledException || SoundComparisonViewModel.IsReadError(ex)) { return null; }
    }

    private bool Continue(TimeSpan silence)
    {
        // A sound that cannot be played is left out.
        for (int i = 0; i < Items.Count && _next is { IsCompleted: true, Result: null }; i++)
        {
            _next = null;
            Advance();
        }
        if (_next == null || _next is { IsCompleted: true, Result: null }) return false;
        if (!_next.IsCompleted || silence < TimeSpan.FromSeconds((double)Interval)) return true;
        var clip = _next.Result!;
        _next = null;
        Selected = _order!.Current;
        Player.Next(clip)?.Dispose();
        Advance();
        return true;
    }

    internal void StopPlaying()
    {
        EndSet();
        Player.Stop();
        Player.Position = 0;
    }

    private void EndSet()
    {
        _play?.Cancel();
        _play = null;
        // The loader may be past its last check for cancellation.
        _next?.ContinueWith(task => task.Result?.Dispose(), TaskScheduler.Default);
        _next = null;
        _order?.Dispose();
        _order = null;
        RaisePlaying();
    }

    private void RaisePlaying()
    {
        this.RaisePropertyChanged(nameof(IsPlayingSet));
        this.RaisePropertyChanged(nameof(PlayLabel));
    }

    // Renumbering

    private string _startNumber = "", _digits = "";
    private (AssetRow Row, string Path)[] _renames = [];

    public string StartNumber { get => _startNumber; set { this.RaiseAndSetIfChanged(ref _startNumber, value ?? ""); PlanRenames(); } }
    public string Digits { get => _digits; set { this.RaiseAndSetIfChanged(ref _digits, value ?? ""); PlanRenames(); } }
    /// <summary>Each name that changes, or why none can.</summary>
    public string RenameText { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = "";
    public bool CanRename { get; private set => this.RaiseAndSetIfChanged(ref field, value); }

    private void PlanRenames()
    {
        CanRename = false;
        _renames = [];
        if (!int.TryParse(StartNumber, NumberStyles.None, CultureInfo.InvariantCulture, out int start) ||
            !int.TryParse(Digits, NumberStyles.None, CultureInfo.InvariantCulture, out int width) ||
            width is < 1 or > 9 || start > 999_999_999 - Items.Count)
        {
            RenameText = "Enter a first number and 1 to 9 digits.";
            return;
        }
        var renames = Items.Select((item, i) => (item.Row, Path: item.Name.WithNumber(start + i, width), item.FileName, Old: item.Path))
            .Where(r => r.Path != r.Old).ToArray();
        if (renames.Length == 0)
        {
            RenameText = "The files already have these numbers.";
            return;
        }
        try { _rename(renames.Select(r => (r.Row, r.Path)).ToArray(), false); }
        catch (Exception ex) when (SoundComparisonViewModel.IsReadError(ex))
        {
            RenameText = ex.Message;
            return;
        }
        _renames = renames.Select(r => (r.Row, r.Path)).ToArray();
        int exposed = renames.Count(r => r.Row.Priority == "Winner");
        RenameText = string.Join('\n', renames.Select(r => $"{r.FileName} → {r.Path[(r.Path.LastIndexOf('/') + 1)..]}")) +
            (exposed > 0 ? $"\n{exposed} of these replace copies in other files. The old names then play those copies." : "");
        CanRename = true;
    }

    internal bool StageRenames()
    {
        if (!CanRename) return false;
        try { _rename(_renames, true); }
        catch (Exception ex) when (SoundComparisonViewModel.IsReadError(ex))
        {
            RenameText = ex.Message;
            return false;
        }
        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _measure.Cancel();
        EndSet();
        Player.Dispose();
    }
}
