using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>
/// Builds grid rows and fills in their issue checks. Rows appear with their columns
/// first; the checks read every file in full, so they follow in the background.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>Rows checked between two updates of the grid and status bar.</summary>
    private const int CheckBatchRows = 2048;

    private CancellationTokenSource? _rowChecksCts;
    private int? _checkedPercent;

    /// <summary>Completes once every row shows its issues, or the pass was stopped. Never faults.</summary>
    public Task RowChecks { get; private set; } = Task.CompletedTask;

    /// <summary>True while some rows do not show their issues yet.</summary>
    public bool IsCheckingRows => _checkedPercent != null;

    /// <summary>Raised when a background pass has filled in every row. True when it
    /// also changed which rows are visible and dropped the column sort.</summary>
    public event Action<bool>? RowsChecked;

    private bool IsIssueFilter => _rowFilter == RowFilter.MajorIssues || _rowFilter == RowFilter.Information;

    /// <summary>Creates a row for every entry. Rows of files that did not change since
    /// <paramref name="previous"/> keep their values. With <paramref name="checkNow"/>, changed
    /// rows are checked here; otherwise they wait for <see cref="StartRowChecks"/>.</summary>
    private List<EntryRowViewModel> CreateRowViewModels(GameProfile? profile, AppSettings power,
        IReadOnlyList<EntryRowViewModel>? previous = null, bool assetsChanged = false, bool checkNow = true)
    {
        var rows = new List<EntryRowViewModel>();
        if (profile == null) return rows;

        var known = new Dictionary<(GameFile, int), EntryRowViewModel>();
        foreach (var row in previous ?? []) known.TryAdd((row.Entry.File, row.Entry.BlockIndex), row);

        var copied = new List<(EntryRowViewModel Row, EntryRowViewModel Old)>();
        var enums = _templateService.Enums.ForGame(profile.Kind);
        var resolveImage = profile.Textures.CreateScanProbe();
        GameFile? file = null;
        FormatTemplate? template = null;
        LoadErrorCheck.BlockIndex? blocks = null;
        foreach (var entry in profile.BuildEntries(_templateService))
        {
            if (entry.File != file)
            {
                file = entry.File;
                template = _templateService.FindForFile(file.EntryPath, profile.Kind);
                blocks = null;
            }

            var old = known.GetValueOrDefault((file, entry.BlockIndex));
            if (old?.Revision != file.Revision || old.Entry.Weapons != entry.Weapons) old = null;
            var row = new EntryRowViewModel(entry, profile.Textures, profile.Vehicles, profile.WeaponItems,
                () => profile.Effects(_templateService));
            rows.Add(row);
            if (old != null) copied.Add((row, old));
            if (template == null)
            {
                // A placeholder without a template still shows its load failure (AUD-07).
                if (entry.File.IsUnavailable) row.ApplyUnavailableIssue();
                continue;
            }

            if (old != null) row.CopyValues(old, assetsChanged);
            else row.NeedsColumns = row.NeedsChecks = true;

            // A row still waiting for the background pass keeps waiting; checking all of
            // them here would freeze the window after a single edit.
            bool columns = row.NeedsColumns && old == null;
            bool checks = row.NeedsChecks && checkNow && old?.NeedsChecks != true;
            if (!columns && !checks) continue;
            blocks ??= new LoadErrorCheck.BlockIndex(file.Document, template);
            row.Apply(row.Compute(file.Document, blocks, template, enums, power.ForFormat(row.Extension), resolveImage, columns, checks),
                file.Revision);
        }

        // Rebuilding creates fresh GameEntry instances, so carried-over similarity
        // matches must be repointed at the new entries or they would reference rows
        // that no longer exist. Matches into replaced files drop out here; the
        // debounced scan that follows every rebuild recomputes them. Search matches
        // are not carried: InstallRows ends any similar-entries view.
        if (copied.Count > 0)
        {
            var byBlock = new Dictionary<(GameFile, int), GameEntry>();
            foreach (var newRow in rows) byBlock.TryAdd((newRow.Entry.File, newRow.Entry.BlockIndex), newRow.Entry);
            foreach (var (row, old) in copied)
            {
                if (old.Similarities.Count == 0) continue;
                var remapped = new List<SimilarityMatch>();
                foreach (var match in old.Similarities)
                {
                    if (byBlock.TryGetValue((match.Entry.File, match.Entry.BlockIndex), out var target) &&
                        string.Equals(target.BlockPath, match.Entry.BlockPath, StringComparison.OrdinalIgnoreCase))
                        remapped.Add(match with { Entry = target });
                }
                row.SetSimilarities(remapped);
            }
        }

        LinkedFileDiagnostics.Rebuild(rows);
        return rows;
    }

    /// <summary>Checks all waiting rows in the background, replacing a running pass.</summary>
    private void StartRowChecks()
    {
        CancelRowChecks();
        ScheduleSimilarityScan();
        if (_activeProfile is not { } profile || !_allRows.Any(r => r.IsPending)) return;
        _rowChecksCts = new CancellationTokenSource();
        SetCheckedPercent(0);
        RowChecks = CheckRowsAsync(RowChecks, profile, _allRows, _rowChecksCts.Token);
        UpdateStatus();
    }

    private void CancelRowChecks()
    {
        _scanCancellation?.Cancel();
        _searchCancellation?.Cancel();
        // Not disposed: a superseded pass may still be reading its token.
        _rowChecksCts?.Cancel();
        _rowChecksCts = null;
        SetCheckedPercent(null);
    }

    /// <summary>Stops the checks and waits until none still reads the profile. Call before
    /// loading files or changing the profile, so no outdated result ends up in its caches.</summary>
    private Task StopRowChecksAsync()
    {
        CancelRowChecks();
        return RowChecks;
    }

    private void SetCheckedPercent(int? percent)
    {
        if (_checkedPercent == percent) return;
        _checkedPercent = percent;
        this.RaisePropertyChanged(nameof(IsCheckingRows));
        this.RaisePropertyChanged(nameof(EmptyGridMessage));
        this.RaisePropertyChanged(nameof(CanPreviewBatchFixes));
        // The whole-profile list says while checking that it is incomplete (AUD-01).
        ProfileDiagnostics.RaiseNotice();
    }

    /// <summary>The state of one file when a batch starts. Workers parse their own copy,
    /// because the user can edit the file's document in the meantime.</summary>
    private sealed record FileCheck(
        GameFile File, int Revision, string? EditedText, FormatTemplate Template, List<EntryRowViewModel> Rows);

    private async Task CheckRowsAsync(
        Task previous, GameProfile profile, List<EntryRowViewModel> rows, CancellationToken token)
    {
        await previous;
        try
        {
            var enums = _templateService.Enums.ForGame(profile.Kind);
            var power = Settings;
            var resolveImage = profile.Textures.CreateScanProbe();
            var options = new ParallelOptions
            {
                CancellationToken = token,
                // Leave room for the UI thread.
                MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2)
            };

            // An edit during a batch discards that file's results, so look again at the end.
            while (!token.IsCancellationRequested)
            {
                var files = rows.Where(r => r.IsPending).GroupBy(r => r.Entry.File).Select(g => g.ToList()).ToList();
                if (files.Count == 0) break;

                int next = 0;
                while (next < files.Count)
                {
                    var batch = new List<FileCheck>();
                    for (int size = 0; next < files.Count && size < CheckBatchRows; next++)
                    {
                        var file = files[next][0].Entry.File;
                        var template = _templateService.FindForFile(file.EntryPath, profile.Kind)!;
                        batch.Add(new FileCheck(file, file.Revision, file.EditedText, template, files[next]));
                        size += files[next].Count;
                    }

                    var weaponItems = profile.WeaponItems(enums);
                    var weapons = batch.Exists(c => c.File.Extension == ".wpn") ? profile.Weapons : null;
                    var effects = batch.Exists(c => EffectDependencies.IsSource(c.File)) ? profile.Effects(_templateService) : null;
                    var results = new List<(EntryRowViewModel Row, RowValues Values)>[batch.Count];
                    await Task.Run(() => Parallel.For(0, batch.Count, options, i =>
                    {
                        var check = batch[i];
                        var document = check.File.ParseCopy(check.EditedText);
                        var blocks = new LoadErrorCheck.BlockIndex(document, check.Template);
                        var values = new List<(EntryRowViewModel, RowValues)>(check.Rows.Count);
                        foreach (var row in check.Rows)
                        {
                            token.ThrowIfCancellationRequested();
                            values.Add((row, row.Compute(document, blocks, check.Template, enums, power.ForFormat(row.Extension), resolveImage,
                                columns: row.NeedsColumns, checks: true, weaponItems, effects)));
                        }
                        results[i] = values;
                    }), token);
                    if (token.IsCancellationRequested) return;

                    bool effectsChanged = effects != null && profile.Effects(_templateService) != effects;
                    for (int i = 0; i < batch.Count; i++)
                    {
                        // The checks read other effects too, so look at these files again.
                        if (effectsChanged && EffectDependencies.IsSource(batch[i].File)) continue;
                        if (batch[i].File.Revision != batch[i].Revision) continue;
                        // An edited item file already updated these rows, or they are still waiting.
                        if (batch[i].File.Extension == ".wpn" && (profile.WeaponItems(enums) != weaponItems || profile.Weapons != weapons)) continue;
                        foreach (var (row, values) in results[i])
                        {
                            // An edit in another file already updated this row, or it is still waiting.
                            if (batch[i].File.IsMaterialFile && values.Shadow != row.ShadowState) continue;
                            row.Apply(values, batch[i].Revision);
                        }
                    }

                    if (batch.Exists(c => LinkedFileDiagnostics.IsSource(c.File)))
                        foreach (var row in rows) row.RefreshLinkedIssues();

                    // Keep the whole-profile diagnostics in step with this batch (AUD-01).
                    RefreshProfileDiagnosticIssues();
                    SetCheckedPercent(100 * next / files.Count);
                    UpdateStatus();
                }
            }

            if (token.IsCancellationRequested) return;
            SetCheckedPercent(null);
            bool resort = ShowNewlyMatchingRows();
            RowsChecked?.Invoke(resort);
            UpdateStatus();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (token.IsCancellationRequested) return;
            SetCheckedPercent(null);
            ShowTransientStatus($"Error checking files for issues: {ex.GetBaseException().Message}");
        }
    }

    /// <summary>Updates an issue filter after the checks. Returns true when that dropped a sort.</summary>
    private bool ShowNewlyMatchingRows()
    {
        if (!IsIssueFilter || IsShowingRelated) return false;
        // Never take the entry being edited away, even if it no longer matches.
        var matching = FilteredRows().ToHashSet();
        if (_selectedRow != null && Rows.Contains(_selectedRow)) matching.Add(_selectedRow);
        if (matching.SetEquals(Rows)) return false;

        bool sorted = IsSorted;
        WithRowReplacement(() =>
        {
            SetSortedRows(null);
            ReplaceVisibleRows(_allRows.Where(matching.Contains));
            this.RaisePropertyChanged(nameof(HasVisibleRows));
            this.RaisePropertyChanged(nameof(EmptyGridMessage));
        });
        return sorted;
    }
}
