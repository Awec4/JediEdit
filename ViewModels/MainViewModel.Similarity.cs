using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class MainViewModel
{
    private readonly EntrySimilarity _similarity = new();
    private CancellationTokenSource? _scanCancellation;
    internal Task SimilarityScan { get; private set; } = Task.CompletedTask;
    public bool ShowSimilarityThreshold => SelectedRowFilter == RowFilter.Near;
    private int _similarityThreshold = 95;
    public int SimilarityThreshold
    {
        get => _similarityThreshold;
        set
        {
            value = Math.Clamp(value, 70, 99);
            if (value == _similarityThreshold) return;
            this.RaiseAndSetIfChanged(ref _similarityThreshold, value);
            ScheduleSimilarityScan();
        }
    }

    private void ScheduleSimilarityScan()
    {
        _scanCancellation?.Cancel();
        if (_allRows.Count < 2) return;
        _scanCancellation = new CancellationTokenSource();
        SimilarityScan = ScanSimilaritiesAsync(_scanCancellation);
    }

    private async Task ScanSimilaritiesAsync(CancellationTokenSource scan)
    {
        try
        {
            // Collapse rapid typing and batch edits into a single snapshot.
            await Task.Delay(300, scan.Token);
            var rows = _allRows;
            var work = _similarity.Prepare(rows.Select(r => r.Entry), SimilarityThreshold, scan.Token);
            var results = await Task.Run(work, scan.Token);
            scan.Token.ThrowIfCancellationRequested();
            foreach (var row in rows)
            {
                row.SetSimilarities(results.TryGetValue(row.Entry, out var matches)
                    ? matches.OrderByDescending(m => m.Percent).ThenBy(m => m.WholeFile)
                        .ThenBy(m => m.Entry.File.NormalizedPath, StringComparer.Ordinal)
                        .DistinctBy(m => m.Entry).ToArray()
                    : []);
            }
            RefreshDuplicateDetails();
            if (IsShowingRelated || _rowFilter == RowFilter.Duplicates || _rowFilter == RowFilter.Unique ||
                _rowFilter == RowFilter.Equivalent || _rowFilter == RowFilter.Near)
                RefreshFilteredMembership();
            DuplicateRowCount = rows.Count(r => r.HasDuplicates);
            if (SimilarAnchor is { } anchor && _searchCancellation == null)
                await SearchSimilarAsync(anchor, refresh: true);
        }
        catch (OperationCanceledException) when (scan.IsCancellationRequested) { }
        catch (Exception ex)
        {
            ShowTransientStatus($"Could not check near duplicates. {ex.Message}");
        }
        finally
        {
            if (_scanCancellation == scan) _scanCancellation = null;
            scan.Dispose();
        }
    }

    private CancellationTokenSource? _searchCancellation;
    private List<EntryRowViewModel>? _similarRows;
    internal EntryRowViewModel? SimilarAnchor => _similarRows == null ? null : _relatedAnchor;

    public Task ShowSimilarAsync(EntryRowViewModel row)
    {
        CommitPendingEditorEdits();
        return SearchSimilarAsync(row, refresh: false);
    }

    private async Task SearchSimilarAsync(EntryRowViewModel row, bool refresh)
    {
        if (!Rows.Contains(row)) return;
        _searchCancellation?.Cancel();
        using var search = new CancellationTokenSource();
        _searchCancellation = search;
        try
        {
            await Task.Yield();
            search.Token.ThrowIfCancellationRequested();
            var candidates = _allRows.Where(r => r.FileTypeId == row.FileTypeId).ToDictionary(r => r.Entry);
            var work = _similarity.Prepare(candidates.Keys, 70, search.Token, row.Entry);
            var results = await Task.Run(work, search.Token);
            search.Token.ThrowIfCancellationRequested();
            if (!results.TryGetValue(row.Entry, out var matches) && !refresh)
            {
                ShowTransientStatus("No similar entries found at 70% or higher.");
                return;
            }
            var ranked = (matches ?? []).OrderByDescending(m => m.Percent)
                .ThenBy(m => m.WholeFile)
                .ThenBy(m => m.Entry.File.NormalizedPath, StringComparer.Ordinal)
                .ThenBy(m => m.Entry.BlockIndex)
                .DistinctBy(m => m.Entry).Take(20);
            if (!IsShowingRelated) _returnSelection = SelectedRow ?? row;
            _searchCancellation = null;
            ClearSearchMatches();
            _relatedAnchor = row;
            _showMap = false;
            _similarRows = [row];
            foreach (var match in ranked)
            {
                var candidate = candidates[match.Entry];
                candidate.SetSearchMatch(match);
                _similarRows.Add(candidate);
            }
            this.RaisePropertyChanged(nameof(IsShowingRelated));
            ApplyFilter();
            if (refresh) return;
            await TrySelectRowAsync(row);
            if (SimilarAnchor == row) ScrollToRowRequested?.Invoke(row);
        }
        catch (OperationCanceledException) when (search.IsCancellationRequested) { }
        catch (Exception ex)
        {
            ShowTransientStatus($"Could not find similar entries. {ex.Message}");
        }
        finally
        {
            if (_searchCancellation == search) _searchCancellation = null;
        }
    }

    private void ClearSearchMatches()
    {
        _searchCancellation?.Cancel();
        if (_similarRows == null) return;
        foreach (var row in _similarRows) row.SetSearchMatch(null);
        _similarRows = null;
    }
}
