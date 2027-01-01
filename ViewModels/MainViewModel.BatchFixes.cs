using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

/// <summary>One checked-or-not fix of the batch preview (AUD-06), with the
/// issue as scanned when the preview was built. Applying re-scans the entry
/// and only accepts an issue of the same occurrence, so an edited file makes
/// the item stale instead of fixing something else.</summary>
public sealed record BatchFixPreviewItem(GameFile File, DiagnosticIssue Issue, string OldText, string NewText, string FileLabel)
{
    /// <summary>Row that reported the issue, by its block position.</summary>
    internal int BlockIndex { get; init; } = -1;

    /// <summary>The scanned document and its text. An undo parses the same text into a new
    /// document; the positions then find the same occurrence again.</summary>
    internal FaDocument? Document { get; init; }
    internal string Text { get; init; } = string.Empty;
    internal int TokenPosition { get; init; } = -1;
    internal int TargetPosition { get; init; } = -1;
}

/// <summary>Outcome of applying a batch; skipped fixes carry their reason.</summary>
public sealed record BatchFixResult(int Applied, int Skipped, IReadOnlyList<string> Messages, bool Cancelled = false);

/// <summary>Outcome of undoing the last batch.</summary>
public sealed record BatchUndoResult(int Restored, int Skipped, IReadOnlyList<string> Messages, bool CanRetry = false);

/// <summary>Batch safe fixes (AUD-06): preview, apply one at a time with a
/// re-scan after each, and undo the whole batch from per-file snapshots.
/// This is batch-local undo, not the general history of AUD-18.</summary>
public sealed partial class MainViewModel
{
    /// <summary>Snapshot of one file around the last applied batch.</summary>
    private sealed record BatchUndo(GameFile File, string BeforeText, string AfterText,
        IReadOnlyList<string> BlockKeysBefore, IReadOnlyList<string> BlockKeysAfter);

    /// <summary>Longest stretch of batch work before the UI gets a turn.</summary>
    private const int BatchSliceMilliseconds = 30;

    /// <summary>With more changed files than this, one rebuild of the rows is cheaper
    /// than refreshing the whole grid once per file.</summary>
    private const int MaxSingleFileRefreshes = 16;

    /// <summary>Batches that can be undone; the oldest is dropped beyond this.</summary>
    internal const int MaxBatchUndos = 10;

    /// <summary>Applied batches, the newest last. An older batch fits again once the
    /// newer ones that changed the same files are undone.</summary>
    private readonly List<List<BatchUndo>> _batchUndos = [];

    public ReactiveCommand<RxVoid, RxVoid> PreviewBatchFixesCommand { get; }
    public ReactiveCommand<RxVoid, RxVoid> UndoBatchFixCommand { get; }

    private bool _canUndoBatchFix;
    public bool CanUndoBatchFix
    {
        get => _canUndoBatchFix;
        private set => this.RaiseAndSetIfChanged(ref _canUndoBatchFix, value);
    }

    /// <summary>The preview covers the whole profile, so it waits for the checks to find every file.</summary>
    public bool CanPreviewBatchFixes => !IsCheckingRows;

    private void ClearBatchUndo()
    {
        _batchUndos.Clear();
        CanUndoBatchFix = false;
    }

    /// <summary>Drops a file from the batch that the general undo just took back, so
    /// batch undo is not offered for it. A redo stays undoable through the history.</summary>
    private void DropUndoneBatchStep(GameFile file, UndoHistoryEntry step)
    {
        foreach (var batch in _batchUndos)
        {
            batch.RemoveAll(record => ReferenceEquals(record.File, file) &&
                record.BeforeText == step.BeforeText && record.AfterText == step.AfterText);
        }

        _batchUndos.RemoveAll(batch => batch.Count == 0);
        CanUndoBatchFix = _batchUndos.Count > 0;
    }

    /// <summary>Live issues of one entry row. Tokens belong to the current document.</summary>
    private IReadOnlyList<DiagnosticIssue> ScanRow(EntryRowViewModel row, FormatTemplate template,
        LoadErrorCheck.BlockIndex? index)
    {
        var block = index == null ? null : row.Entry.ResolveBlock(index.Blocks);
        return row.ScanDiagnostics(template, ActiveEnums, block, index: index);
    }

    private static LoadErrorCheck.BlockIndex? BatchIndex(GameFile file, FormatTemplate template) =>
        template.IsBlockEntries ? new LoadErrorCheck.BlockIndex(file.Document, template) : null;

    /// <summary>The safe fixes of the files that have fixable issues, grouped
    /// by file in profile order (AUD-06). Built from a live scan per file, so
    /// the old/new texts describe the current document. The files come from the rows
    /// themselves, because the Diagnostics list is capped.</summary>
    public async Task<IReadOnlyList<BatchFixPreviewItem>> CreateBatchFixPreviewAsync()
    {
        var profile = _activeProfile;
        var items = new List<BatchFixPreviewItem>();
        var slice = Stopwatch.StartNew();
        var files = _allRows.GroupBy(r => r.Entry.File)
            .Where(g => g.Any(r => r.StoredIssues.Any(i => i.FixKind != DiagnosticFixKind.None)))
            .Select(g => (File: g.Key, Rows: g.ToList())).ToList();
        foreach (var (file, rows) in files)
        {
            if (_templateService.FindForFile(file.EntryPath, _activeProfile?.Kind) is not { } template) continue;
            var document = file.Document;
            int revision = file.Revision;
            string? text = null;
            Dictionary<FaToken, int>? positions = null;
            var index = BatchIndex(file, template);
            var seen = new HashSet<(string, string, string?, string, FaToken?, FaToken?)>();
            foreach (var row in rows)
            {
                if (slice.ElapsedMilliseconds >= BatchSliceMilliseconds)
                {
                    await Task.Delay(1);
                    slice.Restart();
                    if (!ReferenceEquals(profile, _activeProfile)) return [];
                    // An edit in between would mix two states of the file.
                    if (file.Revision != revision) break;
                }

                foreach (var issue in ScanRow(row, template, index))
                {
                    // Entries of one file repeat its file-wide issues. Equal problems of
                    // two blocks or two lines are separate fixes.
                    if (!FileDiagnosticsService.IsSafeBatchFix(document, issue) ||
                        !seen.Add((issue.Code, issue.Location, issue.Key, issue.Message, issue.Token, issue.TargetBlock)))
                    {
                        continue;
                    }

                    text ??= file.CurrentText;
                    positions ??= document.Descendants().Select((token, i) => (token, i))
                        .ToDictionary(t => t.token, t => t.i);
                    var preview = FileDiagnosticsService.DescribeBatchFix(document, issue);
                    items.Add(new BatchFixPreviewItem(file, issue, preview.OldText, preview.NewText, DiagnosticFileLabel(file))
                    {
                        BlockIndex = row.Entry.BlockIndex,
                        Document = document,
                        Text = text,
                        TokenPosition = issue.Token == null ? -1 : positions.GetValueOrDefault(issue.Token, -1),
                        TargetPosition = issue.TargetBlock == null ? -1 : positions.GetValueOrDefault(issue.TargetBlock, -1)
                    });
                }
            }
        }

        return items;
    }

    /// <summary>State of one file while a batch runs.</summary>
    private sealed record BatchFile(string BeforeText, IReadOnlyList<string> BlockKeysBefore,
        IReadOnlyList<EntryRowViewModel> Rows, FaDocument Document, IReadOnlyList<FaToken> Tokens);

    /// <summary>The issue of a fresh scan that reports the previewed occurrence, or null
    /// when that occurrence is gone or no longer has the problem.</summary>
    private DiagnosticIssue? FindFreshBatchIssue(BatchFile state, BatchFixPreviewItem item)
    {
        var wanted = item.Issue;
        FaToken? token = wanted.Token, target = wanted.TargetBlock;
        if (!ReferenceEquals(state.Document, item.Document))
        {
            if (state.BeforeText != item.Text) return null;
            token = token == null ? null : state.Tokens.ElementAtOrDefault(item.TokenPosition);
            target = target == null ? null : state.Tokens.ElementAtOrDefault(item.TargetPosition);
        }

        if ((token == null) != (wanted.Token == null) || (target == null) != (wanted.TargetBlock == null)) return null;
        var row = state.Rows.FirstOrDefault(r => r.Entry.BlockIndex == item.BlockIndex);
        if (row == null || _templateService.FindForFile(item.File.EntryPath, _activeProfile?.Kind) is not { } template) return null;

        var candidates = ScanRow(row, template, BatchIndex(item.File, template))
            .Where(i => i.FixKind == wanted.FixKind && i.Code == wanted.Code &&
                        i.Location == wanted.Location && i.Key == wanted.Key &&
                        ReferenceEquals(i.Token, token) && ReferenceEquals(i.TargetBlock, target))
            .ToList();
        return candidates.FirstOrDefault(i => i.Message == wanted.Message) ?? candidates.FirstOrDefault();
    }

    private static string OriginalDecodedText(GameFile file) =>
        file.Encoding.GetString(file.RawBytes, file.BomLength, file.RawBytes.Length - file.BomLength);

    /// <summary>Applies the chosen fixes one at a time, scanning the entry
    /// again before each because a fix can change other issues (AUD-06). A fix
    /// that no longer applies, or is no longer safe, is skipped and reported.
    /// Files stay unsaved; their pre-batch text is kept for the batch undo, also
    /// when the batch stops half way. The UI gets regular turns, so that the caller
    /// can show <paramref name="progress"/> (fixes handled) and cancel.</summary>
    public async Task<BatchFixResult> ApplyBatchFixesAsync(IReadOnlyList<BatchFixPreviewItem> items,
        Action<int>? progress = null, CancellationToken cancellation = default)
    {
        var profile = _activeProfile;
        var messages = new List<string>();
        int applied = 0;
        int skipped = 0;
        bool cancelled = false;
        var files = new Dictionary<GameFile, BatchFile>();
        var changed = new HashSet<GameFile>();
        var rows = _allRows.ToLookup(r => r.Entry.File);
        var slice = Stopwatch.StartNew();

        try
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (slice.ElapsedMilliseconds >= BatchSliceMilliseconds)
                {
                    progress?.Invoke(i);
                    await Task.Delay(1);
                    slice.Restart();
                }

                var item = items[i];
                string label = $"{item.FileLabel} / {item.Issue.Location}";
                if (cancellation.IsCancellationRequested)
                {
                    cancelled = true;
                    skipped += items.Count - i;
                    messages.Add("Cancelled; the remaining fixes were not applied.");
                    break;
                }

                if (profile == null || !ReferenceEquals(profile, _activeProfile) || !profile.Files.Contains(item.File))
                {
                    skipped++;
                    messages.Add($"{label}: file is no longer in the profile.");
                    continue;
                }

                var file = item.File;
                using (file.DocumentLock.EnterScope())
                {
                    // The whole batch is one undo step per file (AUD-18),
                    // recorded in the finally below; recording per fix would
                    // serialize the file for every applied fix.
                    using var suppressUndo = file.SuppressUndoRecording();
                    if (!files.TryGetValue(file, out var state))
                    {
                        state = new BatchFile(file.CurrentText, BlockKeys(file.Document).ToList(), rows[file].ToList(),
                            file.Document, file.Document.Descendants().ToList());
                        files[file] = state;
                    }

                    bool applying = false;
                    try
                    {
                        var fresh = FindFreshBatchIssue(state, item);
                        if (fresh == null)
                        {
                            skipped++;
                            messages.Add($"{label}: no longer applies.");
                        }
                        else if (!FileDiagnosticsService.IsSafeBatchFix(file.Document, fresh))
                        {
                            skipped++;
                            messages.Add($"{label}: no longer safe to apply automatically.");
                        }
                        else
                        {
                            applying = true;
                            if (FileDiagnosticsService.ApplyFix(file.Document, fresh, null))
                            {
                                file.MarkEdited();
                                applied++;
                                changed.Add(file);
                            }
                            else
                            {
                                skipped++;
                                messages.Add($"{label}: could not be applied.");
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        // One bad fix must not lose the undo of the others.
                        skipped++;
                        messages.Add($"{label}: could not be applied. {ex.Message}");
                        if (applying)
                        {
                            file.MarkEdited();
                            changed.Add(file);
                        }
                    }
                }
            }
        }
        finally
        {
            if (changed.Count > 0 && ReferenceEquals(profile, _activeProfile))
            {
                var undo = changed.Select(file =>
                    new BatchUndo(file, files[file].BeforeText, file.CurrentText,
                        files[file].BlockKeysBefore, BlockKeys(file.Document).ToList())).ToList();
                foreach (var entry in undo)
                {
                    entry.File.RecordUndoEntry(entry.BeforeText, entry.AfterText,
                        $"Apply safe fixes in {entry.File.FileName}");
                }

                _batchUndos.Add(undo);
                if (_batchUndos.Count > MaxBatchUndos) _batchUndos.RemoveAt(0);
                CanUndoBatchFix = true;
                RefreshAfterBatch(changed, undo.Any(u => IsStructuralChangeKeys(
                    u.BlockKeysBefore, u.BlockKeysAfter, u.BeforeText, u.AfterText, u.File.Extension)));
                ShowTransientStatus(
                    $"Applied {applied} safe fix{(applied == 1 ? "" : "es")} in {changed.Count} file{(changed.Count == 1 ? "" : "s")}. " +
                    "Files are unsaved; undo is available in Profile diagnostics.");
            }
        }

        return new BatchFixResult(applied, skipped, messages, cancelled);
    }

    /// <summary>Restores every file of the newest batch to its pre-batch text,
    /// through the raw-edit path, unless the file changed since the batch. The status
    /// bar reports the outcome. Changed files stay undoable in case the user takes
    /// that change back; restored and unloaded files are done. When no file of the newest
    /// batch can be restored, the one before it is tried, unless <paramref name="newestOnly"/>.</summary>
    public BatchUndoResult UndoLastBatchFix(bool newestOnly = false)
    {
        if (_batchUndos.Count == 0)
        {
            return new BatchUndoResult(0, 0, []);
        }

        var messages = new List<string>();
        var skipped = new HashSet<GameFile>();
        int restored = 0;
        bool canRetry = false;
        for (int i = _batchUndos.Count - 1; i >= 0 && restored == 0; i--)
        {
            var remaining = new List<BatchUndo>();
            restored = UndoBatch(_batchUndos[i], remaining, skipped, messages);
            if (i == _batchUndos.Count - 1) canRetry = remaining.Count > 0;
            if (remaining.Count > 0) _batchUndos[i] = remaining;
            else _batchUndos.RemoveAt(i);
            if (newestOnly) break;
        }

        CanUndoBatchFix = _batchUndos.Count > 0;
        string status = $"Undid the batch fixes in {restored} file{(restored == 1 ? "" : "s")}.";
        if (skipped.Count > 0)
        {
            status += $" Skipped {skipped.Count}: {string.Join("; ", messages.Take(3))}" +
                (messages.Count > 3 ? $"; and {messages.Count - 3} more" : "");
        }

        ShowTransientStatus(status);
        return new BatchUndoResult(restored, skipped.Count, messages, canRetry);
    }

    /// <summary>Restores the files of one batch and returns how many. Each skipped file is
    /// reported once, also when several batches changed it.</summary>
    private int UndoBatch(IReadOnlyList<BatchUndo> undo, List<BatchUndo> remaining,
        HashSet<GameFile> skipped, List<string> messages)
    {

        var changed = new HashSet<GameFile>();
        bool structural = false;
        foreach (var record in undo)
        {
            var file = record.File;
            string label = DiagnosticFileLabel(file);
            if (_activeProfile == null || !_activeProfile.Files.Contains(file))
            {
                if (skipped.Add(file)) messages.Add($"{label}: file is no longer in the profile.");
                continue;
            }

            if (file.CurrentText != record.AfterText)
            {
                remaining.Add(record);
                if (skipped.Add(file)) messages.Add($"{label}: changed since the batch, left as it is.");
                continue;
            }

            if (IsStructuralChangeKeys(record.BlockKeysAfter, record.BlockKeysBefore,
                    record.AfterText, record.BeforeText, file.Extension))
            {
                structural = true;
            }

            file.LabelNextEdit($"Undo batch fixes in {file.FileName}", null);
            if (record.BeforeText == OriginalDecodedText(file))
            {
                file.RevertToOriginal();
            }
            else
            {
                file.ReplaceDocument(file.ParseText(record.BeforeText));
            }

            changed.Add(file);
        }

        if (changed.Count > 0) RefreshAfterBatch(changed, structural);
        return changed.Count;
    }

    private void RefreshAfterBatch(IReadOnlyCollection<GameFile> changedFiles, bool structural)
    {
        if (structural || changedFiles.Count > MaxSingleFileRefreshes)
        {
            // Blocks were added or removed, so row identity can change.
            RebuildChangedRows();
        }
        else
        {
            foreach (var file in changedFiles)
            {
                RefreshFileRowValues(file);
            }
            if (changedFiles.Any(LinkedFileDiagnostics.IsSource))
                LinkedFileDiagnostics.Rebuild(_allRows);

            if (SelectedRow is { } row && changedFiles.Contains(row.Entry.File))
            {
                _formGeneration++;
                IsFormLoading = false;
                Form = BuildFormCore(row.Entry, _activeProfile);
                Editor.IsEnabled = IsRawEditableFor(row);
                Editor.Text = row.Entry.File.RawDisplayText;
                RefreshAnimationRanges();
                SelectionPreview.RefreshEditor();
            }
        }

        RefreshDiagnostics();
        UpdateStatus();
    }

    /// <summary>Opens the batch-fix preview (AUD-06). Cancelling it applies
    /// nothing; applying happens only from the dialog's Apply button.</summary>
    private async Task PreviewBatchFixesAsync()
    {
        if (IsBusy) return;
        if (!CanPreviewBatchFixes)
        {
            ShowTransientStatus("Files are still being checked. Try again when the checks are done.");
            return;
        }

        IReadOnlyList<BatchFixPreviewItem> preview;
        IsBusy = true;
        try
        {
            preview = await CreateBatchFixPreviewAsync();
        }
        finally
        {
            IsBusy = false;
        }

        if (preview.Count == 0)
        {
            ShowTransientStatus("No safe fixes are available. Fixes that need a guess stay single fixes in Diagnostics.");
            return;
        }

        var dialog = new BatchFixDialogViewModel(preview, ApplyBatchFixesAsync,
            () => Task.FromResult(UndoLastBatchFix(newestOnly: true)));
        await InteractionHelper.ShowBatchFixDialogAsync(dialog);
        UpdateStatus();
    }
}
