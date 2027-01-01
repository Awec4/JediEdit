using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Services.Audio;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>Converts one sound in memory and shows what that changes. Staging is up to the caller.</summary>
internal sealed class SoundConversionViewModel : ViewModelBase, IDisposable
{
    private readonly Func<CancellationToken, byte[]> _read;
    private readonly Func<string, string> _validate;
    private readonly string _path;
    private readonly Mp3Encoder? _encoder;
    private CancellationTokenSource? _running;

    /// <param name="validate">Checks a new path and returns it, or throws.</param>
    internal SoundConversionViewModel(string path, bool canRename, Func<CancellationToken, byte[]> read,
        Func<string, string> validate, Mp3Encoder? encoder = null)
    {
        (_path, CanChangeFormat, _read, _validate, _encoder) = (path, canRename, read, validate, encoder);
        bool mp3 = path.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase);
        // The other format is the usual reason to convert.
        FormatIndex = mp3 == canRename ? 0 : 1;
        Running = RunAsync();
    }

    public string[] Formats { get; } = ["WAV", "MP3"];
    public string[] Bitrates { get; } = [.. SoundConversion.Bitrates.Select(b => $"{b} kbit/s")];
    /// <summary>A loose file keeps its name, and so its format.</summary>
    public bool CanChangeFormat { get; }
    public string Source => _path;
    internal SoundConversion? Result { get; private set; }
    internal Task Running { get; private set; }

    public int FormatIndex
    {
        get;
        set
        {
            if (value is < 0 or > 1 || field == value) return;
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsMp3));
            this.RaisePropertyChanged(nameof(Destination));
            if (Running != null) Running = RunAsync();
        }
    }

    public int BitrateIndex
    {
        get;
        set
        {
            if (value < 0 || value >= Bitrates.Length || field == value) return;
            this.RaiseAndSetIfChanged(ref field, value);
            Running = RunAsync();
        }
    } = 1;

    public bool IsMp3 => FormatIndex == 1;
    public string Destination => Path.ChangeExtension(_path, IsMp3 ? ".mp3" : ".wav") is var changed &&
        changed.Equals(_path, StringComparison.OrdinalIgnoreCase) ? _path : changed;
    public bool CanStage => Result != null;
    public string Status { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = "";
    public string Before { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = "";
    public string After { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = "";
    public IReadOnlyList<string> Changes { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = [];

    private async Task RunAsync()
    {
        _running?.Cancel();
        var running = new CancellationTokenSource();
        _running = running;
        Show(null, "Converting…");
        string path = Destination;
        int kilobits = IsMp3 ? SoundConversion.Bitrates[BitrateIndex] : 0;
        try
        {
            _validate(path);
            var (source, result) = await Task.Run(() =>
            {
                var bytes = _read(running.Token);
                return (bytes, SoundConversion.Convert(bytes, path, kilobits, running.Token, _encoder));
            }, running.Token);
            if (_running != running) return;
            Before = Describe(source, result.Before);
            After = Describe(result.Bytes, result.After);
            Changes = path == _path ? result.Changes
                : [.. result.Changes, $"The file becomes {path}. Documents that name {_path} are not changed."];
            Show(result, "Read back and checked. Nothing is staged yet.");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (SoundComparisonViewModel.IsReadError(ex) || ex is InvalidOperationException or ArgumentException)
        {
            if (_running == running) Show(null, ex.Message);
        }
    }

    private void Show(SoundConversion? result, string status)
    {
        Result = result;
        if (result == null) (Before, After, Changes) = ("", "", []);
        Status = status;
        this.RaisePropertyChanged(nameof(CanStage));
    }

    private static string Describe(byte[] bytes, SoundMeasurement m)
    {
        string Level(double level) => SoundLevels.Decibels(level) is { } db ? FormattableString.Invariant($"{db:0.0} dBFS") : "silent";
        return FormattableString.Invariant($"{SoundSamples.Describe(bytes)} · {(m.Channels == 1 ? "mono" : "stereo")} · {m.Rate:N0} Hz · {m.Duration.TotalSeconds:0.00} s · {bytes.Length:N0} bytes\nPeak {Level(m.Peak)} · RMS {Level(m.Rms)}");
    }

    public void Dispose() => _running?.Cancel();
}
