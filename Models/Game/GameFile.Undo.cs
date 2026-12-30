using System;
using System.Collections.Generic;
using System.Text;
using JediEdit.Models.Fa;

namespace JediEdit.Models.Game;

/// <summary>One recorded edit of a file (AUD-18): the text before and after,
/// what caused it, and when. Consecutive quick edits of one field of one
/// entry share a coalesce key and merge into a single entry.</summary>
internal sealed record UndoHistoryEntry(
    string BeforeText, string AfterText, string Description, DateTimeOffset Time,
    string? CoalesceKey, long BeforeBytes, long AfterBytes)
{
    internal long TextBytes => BeforeBytes + AfterBytes;

    /// <summary>When the step came onto its current stack, by edit, undo or redo.
    /// Comparable across files, unlike <see cref="Time"/>, which can repeat.</summary>
    internal long Order { get; init; }
}

public sealed partial class GameFile
{
    /// <summary>Undo steps kept per file; the oldest drops beyond this.</summary>
    internal const int MaxUndoSteps = 100;

    /// <summary>Stored undo text per file, in encoded bytes.</summary>
    internal const long MaxUndoBytes = 16 * 1024 * 1024;

    private static readonly TimeSpan UndoCoalesceWindow = TimeSpan.FromSeconds(10);

    private readonly List<UndoHistoryEntry> _undoStack = [];
    private readonly List<UndoHistoryEntry> _redoStack = [];
    private long _undoBytes;
    private string? _historyText;
    private long _historyTextBytes = -1;
    private string? _pendingUndoDescription;
    private string? _pendingCoalesceKey;
    private int _suppressUndoRecording;
    private static long _historyClock;

    /// <summary>Order of the last recorded edit across all files, so an edit made
    /// after another file's undo can be recognized. A redo is not a new edit.</summary>
    internal long LastEditOrder { get; private set; }

    private static long NextHistoryOrder() => System.Threading.Interlocked.Increment(ref _historyClock);

    /// <summary>Raised after the undo or redo stacks change, on the editing thread.</summary>
    internal event Action? UndoHistoryChanged;

    internal int UndoStepCount => _undoStack.Count;
    internal long UndoHistoryBytes => _undoBytes;
    internal UndoHistoryEntry? PeekUndoEntry => _undoStack.Count > 0 ? _undoStack[^1] : null;
    internal UndoHistoryEntry? PeekRedoEntry => _redoStack.Count > 0 ? _redoStack[^1] : null;

    private long HistoryTextBytes =>
        _historyTextBytes >= 0 ? _historyTextBytes : _historyTextBytes = Encoding.GetByteCount(_historyText!);

    private void SetHistoryText(string text, long? bytes = null)
    {
        _historyText = text;
        _historyTextBytes = bytes ?? -1;
    }

    /// <summary>Labels the next recorded edit and, with a coalesce key, joins it
    /// to the previous entry when that entry carries the same key and happened
    /// moments ago (typing one field in steps). Consumed by the next edit.</summary>
    internal void LabelNextEdit(string description, string? coalesceKey = null)
    {
        _pendingUndoDescription = description;
        _pendingCoalesceKey = coalesceKey;
    }

    /// <summary>Edits made inside the scope (undo and redo restores, and each
    /// fix of a batch) move through <see cref="MarkEdited"/> and
    /// <see cref="RevertToOriginal"/> without being recorded; the caller
    /// records the whole change afterwards (see <see cref="RecordUndoEntry"/>).</summary>
    internal IDisposable SuppressUndoRecording()
    {
        _suppressUndoRecording++;
        return new SuppressUndoScope(this);
    }

    private sealed class SuppressUndoScope(GameFile file) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            file._suppressUndoRecording--;
        }
    }

    /// <summary>Records the edit that <see cref="MarkEdited"/> follows: the text
    /// since the last recorded one becomes an entry. Every edit path ends in
    /// MarkEdited, so form commits, raw edits, fixes and block changes are all
    /// captured here with their pending label.</summary>
    private void RecordUndoPoint()
    {
        string? description = _pendingUndoDescription;
        string? coalesceKey = _pendingCoalesceKey;
        _pendingUndoDescription = null;
        _pendingCoalesceKey = null;

        if (_historyText == null)
        {
            SetHistoryText(DecodedText);
        }

        string historyText = _historyText!;
        if (_suppressUndoRecording > 0)
        {
            return;
        }

        string current;
        try
        {
            current = _document?.Serialize() ?? historyText;
        }
        catch (Exception ex) when (ex is NullReferenceException or InvalidOperationException)
        {
            // A half-finished document (a null token while a form rebuilds)
            // cannot be recorded; the history text stays at the last good
            // text, so the next successful edit still chains from it.
            return;
        }

        if (string.Equals(current, historyText, StringComparison.Ordinal))
        {
            return;
        }

        DateTimeOffset now = DateTimeOffset.UtcNow;
        long afterBytes = Encoding.GetByteCount(current);
        if (coalesceKey != null && _redoStack.Count == 0 && _undoStack.Count > 0 &&
            _undoStack[^1].CoalesceKey == coalesceKey && now - _undoStack[^1].Time <= UndoCoalesceWindow)
        {
            var top = _undoStack[^1];
            LastEditOrder = NextHistoryOrder();
            if (string.Equals(current, top.BeforeText, StringComparison.Ordinal))
            {
                // The field is back where the step began: nothing is left to undo.
                _undoStack.RemoveAt(_undoStack.Count - 1);
                _undoBytes -= top.TextBytes;
                SetHistoryText(current, afterBytes);
                if (string.Equals(current, DecodedText, StringComparison.Ordinal))
                {
                    // Without a step, Undo could no longer clear the modified flag.
                    _editedSinceLoad = HasPendingEdits = false;
                }

                UndoHistoryChanged?.Invoke();
                return;
            }

            var merged = top with
            {
                AfterText = current,
                Description = description ?? top.Description,
                Time = now,
                AfterBytes = afterBytes,
                Order = LastEditOrder
            };
            _undoStack[^1] = merged;
            _undoBytes += merged.TextBytes - top.TextBytes;
            SetHistoryText(current, afterBytes);
            TrimUndoStack();
            UndoHistoryChanged?.Invoke();
            return;
        }

        PushUndoEntry(new UndoHistoryEntry(
            historyText, current, description ?? $"Edit {FileName}", now, coalesceKey,
            HistoryTextBytes, afterBytes));
        SetHistoryText(current, afterBytes);
    }

    /// <summary>Records a change the caller made under
    /// <see cref="SuppressUndoRecording"/> as one entry (a whole batch of
    /// fixes), chaining from the recorded before text to the final text.</summary>
    internal void RecordUndoEntry(string beforeText, string afterText, string description)
    {
        _pendingUndoDescription = null;
        _pendingCoalesceKey = null;
        if (_suppressUndoRecording > 0)
        {
            return;
        }

        if (string.Equals(beforeText, afterText, StringComparison.Ordinal))
        {
            SetHistoryText(afterText);
            return;
        }

        long afterBytes = Encoding.GetByteCount(afterText);
        PushUndoEntry(new UndoHistoryEntry(
            beforeText, afterText, description, DateTimeOffset.UtcNow, null,
            Encoding.GetByteCount(beforeText), afterBytes));
        SetHistoryText(afterText, afterBytes);
    }

    /// <summary>Records a revert to the original text, unless suppressed.</summary>
    private void RecordRevert()
    {
        string? description = _pendingUndoDescription;
        string? coalesceKey = _pendingCoalesceKey;
        _pendingUndoDescription = null;
        _pendingCoalesceKey = null;

        string original = DecodedText;
        if (_historyText == null)
        {
            SetHistoryText(original);
        }

        string historyText = _historyText!;
        if (_suppressUndoRecording > 0)
        {
            SetHistoryText(original);
            return;
        }

        if (string.Equals(historyText, original, StringComparison.Ordinal))
        {
            return;
        }

        long afterBytes = Encoding.GetByteCount(original);
        PushUndoEntry(new UndoHistoryEntry(
            historyText, original, description ?? $"Revert changes in {FileName}",
            DateTimeOffset.UtcNow, coalesceKey, HistoryTextBytes, afterBytes));
        SetHistoryText(original, afterBytes);
    }

    /// <summary>Keeps the next edit out of the newest step, so a saved state
    /// stays reachable by undo.</summary>
    private void EndUndoCoalescing()
    {
        if (_undoStack.Count > 0)
        {
            _undoStack[^1] = _undoStack[^1] with { CoalesceKey = null };
        }
    }

    private void PushUndoEntry(UndoHistoryEntry entry)
    {
        LastEditOrder = NextHistoryOrder();
        _redoStack.Clear();
        _undoStack.Add(entry with { Order = LastEditOrder });
        _undoBytes += entry.TextBytes;
        TrimUndoStack();
        UndoHistoryChanged?.Invoke();
    }

    private void TrimUndoStack()
    {
        while (_undoStack.Count > 0 && (_undoStack.Count > MaxUndoSteps || _undoBytes > MaxUndoBytes))
        {
            _undoBytes -= _undoStack[0].TextBytes;
            _undoStack.RemoveAt(0);
        }
    }

    /// <summary>Pops the newest undo entry onto the redo stack without touching
    /// the document; the caller restores <see cref="UndoHistoryEntry.BeforeText"/>
    /// through <see cref="RestoreHistoryText"/>.</summary>
    internal UndoHistoryEntry? TakeUndoEntry()
    {
        if (_undoStack.Count == 0)
        {
            return null;
        }

        var entry = _undoStack[^1];
        _undoStack.RemoveAt(_undoStack.Count - 1);
        _undoBytes -= entry.TextBytes;
        _redoStack.Add(entry with { Order = NextHistoryOrder() });
        UndoHistoryChanged?.Invoke();
        return entry;
    }

    /// <summary>Pops the newest redo entry back onto the undo stack.</summary>
    internal UndoHistoryEntry? TakeRedoEntry()
    {
        if (_redoStack.Count == 0)
        {
            return null;
        }

        var entry = _redoStack[^1];
        _redoStack.RemoveAt(_redoStack.Count - 1);
        _undoStack.Add(entry with { Order = NextHistoryOrder() });
        _undoBytes += entry.TextBytes;
        TrimUndoStack();
        UndoHistoryChanged?.Invoke();
        return entry;
    }

    /// <summary>Restores a recorded text through the raw-edit path (reparse and
    /// rebuild, or drop the document when it is the original again) without
    /// recording the restore itself.</summary>
    internal void RestoreHistoryText(string text) => RestoreHistoryText(ParseText(text), text);

    /// <summary>As <see cref="RestoreHistoryText(string)"/> with the target
    /// already parsed, so a restore parses its text once.</summary>
    internal void RestoreHistoryText(FaDocument restored, string text)
    {
        using (SuppressUndoRecording())
        {
            if (string.Equals(text, DecodedText, StringComparison.Ordinal))
            {
                RevertToOriginal();
            }
            else
            {
                ReplaceDocument(restored);
            }
        }

        SetHistoryText(text);
    }
}
