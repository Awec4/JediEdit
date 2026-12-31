using System;
using System.Collections.ObjectModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>One row of the pk3 comparison dialog (AUD-19).</summary>
public sealed class Pk3ComparisonRow(Pk3PathComparison comparison, int textLimit = FileService.MaxTextEntryBytes)
{
    public Pk3PathComparison Comparison { get; } = comparison;
    public string GamePath => Comparison.GamePath;
    public string State => Comparison.Change?.ToString() ?? "Unchanged";
    public bool IsText => KnownFormats.IsTextFormat(GamePath);

    public string SizeText => Comparison.LeftWinner == null ? $"{Comparison.RightSize:N0} B"
        : Comparison.RightWinner == null ? $"{Comparison.LeftSize:N0} B"
        : $"{Comparison.LeftSize:N0} → {Comparison.RightSize:N0} B";

    public bool CanOpenText => Comparison.Change == Pk3MemberChange.Changed && Comparison.Error == null &&
        IsText && Comparison.LeftWinner != null && Comparison.RightWinner != null &&
        Comparison.LeftSize <= textLimit && Comparison.RightSize <= textLimit;

    public string Details
    {
        get
        {
            var lines = new System.Collections.Generic.List<string> { GamePath };
            if (Comparison.NamesDifferOnlyByCaseOrSlash)
            {
                lines.Add("The names differ only by case or slash direction.");
            }

            lines.AddRange(Members("Left", Comparison.LeftMembers, Comparison.LeftSha256));
            lines.AddRange(Members("Right", Comparison.RightMembers, Comparison.RightSha256));
            if (Comparison.Error is { } error)
            {
                lines.Add(error);
            }

            return string.Join("\n", lines);
        }
    }

    private static System.Collections.Generic.IEnumerable<string> Members(string side,
        System.Collections.Generic.IReadOnlyList<Pk3MemberInfo> members, string? hash)
    {
        foreach (var member in members)
        {
            string winner = member.IsWinner ? " · the game uses this one" : "";
            string hashText = member.IsWinner && hash != null ? $" · SHA-256 {hash}" : "";
            yield return $"{side} #{member.Index + 1}: {member.Name} · {member.Size:N0} B · CRC32 {member.Crc32:X8}{hashText}{winner}";
        }
    }
}

/// <summary>State for comparing two pk3 archives in the background (AUD-19).
/// Neither archive is added to any profile.</summary>
public sealed class Pk3ComparisonViewModel(int textLimit = FileService.MaxTextEntryBytes) : ReactiveObject
{
    private string _leftPath = string.Empty;
    public string LeftPath
    {
        get => _leftPath;
        set => this.RaiseAndSetIfChanged(ref _leftPath, value);
    }

    private string _rightPath = string.Empty;
    public string RightPath
    {
        get => _rightPath;
        set => this.RaiseAndSetIfChanged(ref _rightPath, value);
    }

    private bool _showUnchanged;
    public bool ShowUnchanged
    {
        get => _showUnchanged;
        set
        {
            this.RaiseAndSetIfChanged(ref _showUnchanged, value);
            RefreshRows();
        }
    }

    private bool _isComparing;
    public bool IsComparing
    {
        get => _isComparing;
        private set => this.RaiseAndSetIfChanged(ref _isComparing, value);
    }

    private int _progressPercent;
    public int ProgressPercent
    {
        get => _progressPercent;
        private set => this.RaiseAndSetIfChanged(ref _progressPercent, value);
    }

    private string _status = "Choose two archives to compare.";
    public string Status
    {
        get => _status;
        internal set => this.RaiseAndSetIfChanged(ref _status, value);
    }

    private string _summary = string.Empty;
    public string Summary
    {
        get => _summary;
        private set => this.RaiseAndSetIfChanged(ref _summary, value);
    }

    private Pk3ComparisonRow? _selected;
    public Pk3ComparisonRow? Selected
    {
        get => _selected;
        set
        {
            this.RaiseAndSetIfChanged(ref _selected, value);
            this.RaisePropertyChanged(nameof(CanOpenSelected));
        }
    }

    public bool CanOpenSelected => Selected?.CanOpenText == true;

    public ObservableCollection<Pk3ComparisonRow> Rows { get; } = [];

    private Pk3ComparisonResult? _result;

    public async Task CompareAsync(CancellationToken token)
    {
        IsComparing = true;
        ProgressPercent = 0;
        // Old rows would describe other archives than the paths shown now.
        _result = null;
        Summary = string.Empty;
        RefreshRows();
        Status = "Comparing archives…";
        try
        {
            var progress = new Progress<Pk3ComparisonProgress>(p =>
                ProgressPercent = p.PathsTotal > 0 ? (int)(100L * p.PathsDone / p.PathsTotal) : 0);
            var result = await Task.Run(
                () => Pk3Comparison.Compare(LeftPath, RightPath, token, progress, null, textLimit), token);
            _result = result;
            int added = result.Paths.Count(p => p.Change == Pk3MemberChange.Added);
            int removed = result.Paths.Count(p => p.Change == Pk3MemberChange.Removed);
            int changed = result.Paths.Count(p => p.Change == Pk3MemberChange.Changed);
            int unchanged = result.Paths.Count(p => p.Change == null);
            int errors = result.Paths.Count(p => p.Error != null);
            Summary = $"{added} added · {removed} removed · {changed} changed · {unchanged} unchanged" +
                (errors > 0 ? $" · {errors} unreadable" : "");
            RefreshRows();
            Status = "Comparison finished.";
        }
        catch (OperationCanceledException)
        {
            Status = "Comparison canceled. Nothing was changed.";
            throw;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                                       or ArgumentException)
        {
            Status = ex.Message;
        }
        finally
        {
            IsComparing = false;
        }
    }

    private void RefreshRows()
    {
        Rows.Clear();
        Selected = null;
        if (_result == null) return;
        foreach (var path in _result.Paths
                     .Where(p => ShowUnchanged || p.Change != null)
                     .OrderBy(p => p.Change is { } change ? (int)change : 3)
                     .ThenBy(p => p.NormalizedPath, StringComparer.Ordinal))
        {
            Rows.Add(new Pk3ComparisonRow(path, textLimit));
        }

        Selected = Rows.FirstOrDefault();
    }

    /// <summary>Reads the winning text members of a changed path for the read-only
    /// comparison view. Runs on the caller's thread; call in the background.</summary>
    public (GameEntry Left, GameEntry Right) CreateTextEntries(Pk3ComparisonRow row, CancellationToken token)
    {
        var comparison = row.Comparison;
        if (!row.CanOpenText)
        {
            throw new InvalidOperationException(comparison.Error != null
                ? $"This member cannot be opened: {comparison.Error}"
                : "Only changed text members can be opened. Other files are shown by size and checksum.");
        }

        if (_result is not { } result) throw new InvalidOperationException("Run the comparison first.");

        // Members are found by index, which means nothing once the archive was replaced.
        GameEntry Read(string pk3, AssetStamp stamp, Pk3MemberInfo winner)
        {
            stamp.Verify(pk3);
            using var archive = ZipFile.OpenRead(pk3);
            byte[] bytes = FileService.ReadEntryBytes(archive.Entries[winner.Index],
                textLimit, token);
            stamp.Verify(pk3);
            return new GameEntry(new GameFile(bytes, winner.Name, pk3, null, 0));
        }

        return (Read(result.LeftPath, result.LeftStamp, comparison.LeftWinner!),
            Read(result.RightPath, result.RightStamp, comparison.RightWinner!));
    }
}
