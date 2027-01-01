using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class AssetBrowserViewModel
{
    internal AssetStatisticsViewModel Statistics(IEnumerable<AssetRow>? selected = null) =>
        new(profile ?? new GameProfile(new ProfileSettings()), _all, Rows, selected ?? SelectedRows);
}

public sealed class StatisticsResult : ViewModelBase
{
    internal StatisticsRow Row { get; }
    internal AssetRow? Source { get; }
    internal StatisticsResult(StatisticsRow row, AssetRow? source, bool candidate)
    {
        Row = row;
        Source = source;
        Origin = row.Path == null ? "" : $"{row.SourceLabel(candidate)} · {source?.Origin ?? row.Source}";
    }
    public string Path => Row.Path ?? (Row.Name == null ? "Scan" : Row.Name + " peers");
    public string Origin { get; }
    public string Metric => $"{Row.Scope} {Row.Level} {Row.Metric} {Row.Unit}";
    public string Value => Row.Value?.ToString(Row.Unit == "Seconds" ? "N3" : "N2", CultureInfo.InvariantCulture) ?? "";
    public string Details => Row.Issue ?? (Row.Summary is { } s
        ? FormattableString.Invariant($"{s.Count} peers · P{Row.Percentile} {s.Threshold} · median {s.Median} · max {s.Maximum}") +
          (s.Count < Row.Minimum ? " · insufficient peers" : "") : Row.Path == null ? "" : Row.Name ?? "");
    public string Status => Row.Result ?? (Row.Complete ? Row.Kind : "Incomplete");
    public string Description => $"{Path} {Origin} {Metric} {Value} {Details} {Status}";
}

public sealed class AssetStatisticsViewModel : ViewModelBase
{
    private readonly GameProfile _profile;
    private readonly Dictionary<AssetIdentity, AssetRow> _sources = new(StatisticsInventory.Identities);
    private readonly StatisticsFile[] _selected, _filtered;
    private CancellationTokenSource? _operation;
    private StatisticsResult? _selectedResult;
    private string _sort = "Report order";
    private string _candidate = "";
    private string _status = "Choose selected files or all filter matches.";
    private IReadOnlyList<StatisticsResult> _rows = [];

    internal AssetStatisticsViewModel(GameProfile profile, IEnumerable<AssetRow> all,
        IEnumerable<AssetRow> filtered, IEnumerable<AssetRow> selected)
    {
        _profile = profile;
        var chosen = selected.ToHashSet();
        var visible = filtered.ToHashSet();
        var winners = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<StatisticsFile>();
        int staged = 0;
        // The browser already orders each path by game priority. New rows have no archive index yet.
        foreach (var row in all.Where(r => !r.IsRoot && !r.Deleted))
        {
            bool winner = winners.Add(row.GamePath);
            if (!visible.Contains(row)) continue;
            var member = row.Member;
            if (row.Change is { } edit)
                member = new(member.Source, member.Stamp, row.GamePath, edit.Payload?.Length ?? member.Size,
                    row.IsNew ? --staged : member.Index, member.Crc, member.AddOrder);
            var file = new StatisticsFile(member, winner) { Edit = row.Change };
            _sources.Add(file.Identity, row);
            files.Add(file);
        }
        _filtered = files.ToArray();
        _selected = files.Where(f => chosen.Contains(_sources[f.Identity])).ToArray();
    }

    private StatisticsBaseline? _baseline;
    private StatisticsRun? _last;
    public string BaselineName { get; set; } = "";
    public string Release { get; set; } = "";
    public string ActiveBaseline => _baseline == null ? "Using current peers" :
        $"Baseline · {_baseline.Name} · {_baseline.Release} · P{_baseline.Options.Percentile} · minimum {_baseline.Options.Minimum}";
    public bool CurrentSettings => _baseline == null;
    public bool CanSaveBaseline => _last != null;

    internal void SaveBaseline(string path)
    {
        if (_last == null) throw new InvalidOperationException("Scan peers first.");
        StatisticsBaseline.Create(BaselineName, _profile.Kind, Release, _last).Save(path);
    }

    internal void LoadBaseline(string? path)
    {
        var baseline = path == null ? null : StatisticsBaseline.Load(path);
        if (baseline != null && baseline.Game != _profile.Kind.ToString())
            throw new InvalidDataException("Incompatible baseline game.");
        _baseline = baseline;
        _last = null;
        Selected = null;
        Report = baseline == null ? null : new(1, baseline.Selection, baseline.Complete, baseline.Rows);
        _rows = baseline?.Rows.Where(r => r.Kind != "selection").Select(r => new StatisticsResult(r, null, false)).ToArray() ?? [];
        Status = baseline == null ? "Baseline cleared." : "Showing saved measurements. Scan to compare.";
        this.RaisePropertyChanged(nameof(ActiveBaseline));
        this.RaisePropertyChanged(nameof(CurrentSettings));
        NotifyResults();
    }

    public string Scope => $"{_selected.Length} selected · {_filtered.Length} filter matches";
    public string Role { get; set; } = "";
    public string Minimum { get; set; } = "20";
    public string Percentile { get; set; } = "95";
    public string Detail { get; set; } = "highest";
    public string Skin { get; set; } = "";
    public string Candidate
    {
        get => _candidate;
        set => this.RaiseAndSetIfChanged(ref _candidate, value);
    }
    public string Status
    {
        get => _status;
        internal set => this.RaiseAndSetIfChanged(ref _status, value);
    }
    public bool Busy => _operation != null;
    public bool CanExport => Report != null;
    internal StatisticsExport? Report { get; private set; }
    public StatisticsResult? Selected
    {
        get => _selectedResult;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedResult, value);
            this.RaisePropertyChanged(nameof(CanNavigate));
        }
    }
    public bool CanNavigate => Selected?.Source != null;
    public IReadOnlyList<string> Sorts { get; } = ["Report order", "Path", "Metric", "Largest value", "Smallest value", "Status"];
    public string Sort
    {
        get => _sort;
        set
        {
            if (value == null || _sort == value) return;
            this.RaiseAndSetIfChanged(ref _sort, value);
            this.RaisePropertyChanged(nameof(Rows));
        }
    }
    public IReadOnlyList<StatisticsResult> Rows => Sort switch
    {
        "Path" => _rows.OrderBy(r => r.Path, StringComparer.OrdinalIgnoreCase).ToArray(),
        "Metric" => _rows.OrderBy(r => r.Metric, StringComparer.Ordinal).ToArray(),
        "Largest value" => _rows.OrderByDescending(r => r.Row.Value).ToArray(),
        "Smallest value" => _rows.OrderBy(r => r.Row.Value ?? decimal.MaxValue).ToArray(),
        "Status" => _rows.OrderBy(r => r.Status, StringComparer.Ordinal).ToArray(),
        _ => _rows
    };

    internal void Cancel() => _operation?.Cancel();

    internal async Task ScanAsync(bool filter, CancellationToken cancellation = default)
    {
        if (Busy) return;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        _operation = operation;
        _last = null;
        Report = null;
        Selected = null;
        _rows = [];
        NotifyResults();
        try
        {
            var files = filter ? _filtered : _selected;
            if (files.Length == 0) { Status = "No matching files."; return; }
            int minimum = 0, percentile = 0;
            if (_baseline == null && (!int.TryParse(Minimum, out minimum) || !int.TryParse(Percentile, out percentile)))
                throw new ArgumentException("Enter whole numbers for percentile and minimum peers.");
            var options = _baseline?.Options ?? new StatisticsOptions(Role ?? "", percentile, minimum, Detail?.Trim() ?? "",
                string.IsNullOrWhiteSpace(Skin) ? null : Skin.Trim());
            string candidate = Candidate;
            string scope = filter ? "Filter matches" : "Selected files";
            Status = $"Measuring {files.Length} files…";
            var token = operation.Token;
            var run = await Task.Run(() => AssetStatistics.Run(_profile, new(files, [], []), scope,
                string.IsNullOrWhiteSpace(candidate) ? [] : [StatisticsInventory.LocalCandidate(candidate)],
                options, token, baseline: _baseline), token);
            token.ThrowIfCancellationRequested();
            _last = run;
            Report = run.Report;
            var compared = run.Comparisons.Select(c => c.Candidate.File.Identity).ToHashSet(StatisticsInventory.Identities);
            _rows = Report.Rows.Where(r => r.Kind is not ("selection" or "summary"))
                .Select(r =>
                {
                    var id = new AssetIdentity(r.Source, r.Member);
                    return new StatisticsResult(r, _sources.GetValueOrDefault(id), compared.Contains(id));
                }).ToArray();
            Status = $"{scope} · {run.Peers.Count} peers · {run.Comparisons.Count} candidates · " +
                $"P{options.Percentile} · minimum {options.Minimum} · {options.Detail} {options.Role}" +
                (!run.ScanComplete ? " · Incomplete scan" : !Report.Complete ? " · Inconclusive" : "");
        }
        catch (OperationCanceledException) { Status = "Scan cancelled."; }
        catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            Status = ex.Message;
        }
        finally
        {
            _operation = null;
            NotifyResults();
        }
    }

    private void NotifyResults()
    {
        this.RaisePropertyChanged(nameof(Rows));
        this.RaisePropertyChanged(nameof(Busy));
        this.RaisePropertyChanged(nameof(CanSaveBaseline));
        this.RaisePropertyChanged(nameof(CanExport));
    }
}
