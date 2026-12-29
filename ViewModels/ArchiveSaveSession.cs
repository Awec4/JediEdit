using System;
using System.Threading;
using JediEdit.Services;

namespace JediEdit.ViewModels;

/// <summary>Cancellation and progress of one archive write (AUD-03). Every write has its
/// own, so that writes which overlap cannot cancel or hide each other.</summary>
internal sealed class ArchiveSaveSession(Action<ArchiveSaveSession, ArchiveProgress> report)
    : IProgress<ArchiveProgress>, IDisposable
{
    private readonly CancellationTokenSource _cancellation = new();
    private int _reportedPercent = -1;

    internal CancellationToken Token => _cancellation.Token;

    /// <summary>The progress shown last. Set on the UI thread.</summary>
    internal ArchiveProgress? Applied { get; set; }
    internal int Percent => Applied == null ? 0 : PercentOf(Applied, whenEmpty: 100);
    internal bool AllBytesWritten => Applied is { } progress && progress.BytesDone >= progress.BytesTotal;

    internal void Cancel() => _cancellation.Cancel();
    public void Dispose() => _cancellation.Dispose();

    /// <summary>Runs on the writing thread and passes on only a changed percentage or the end.</summary>
    public void Report(ArchiveProgress value)
    {
        int percent = PercentOf(value, whenEmpty: 100);
        if (value.BytesDone < value.BytesTotal && percent == _reportedPercent) return;
        _reportedPercent = percent;
        report(this, value);
    }

    private static int PercentOf(ArchiveProgress progress, int whenEmpty) => progress.BytesTotal > 0
        ? (int)Math.Min(100, progress.BytesDone * 100 / progress.BytesTotal) : whenEmpty;
}
