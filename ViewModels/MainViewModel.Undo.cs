using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Game;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

/// <summary>General undo and redo across form and raw edits (AUD-18). The
/// history lives in each <see cref="GameFile"/>; this picks the file to act
/// on, restores through the raw-edit path so forms, grid and diagnostics
/// rebuild, and keeps the ribbon state in step through the file event.</summary>
public sealed partial class MainViewModel
{
    public ReactiveCommand<RxVoid, RxVoid> UndoCommand { get; private set; } = null!;
    public ReactiveCommand<RxVoid, RxVoid> RedoCommand { get; private set; } = null!;

    private bool _canUndo;
    public bool CanUndo
    {
        get => _canUndo;
        private set => this.RaiseAndSetIfChanged(ref _canUndo, value);
    }

    private bool _canRedo;
    public bool CanRedo
    {
        get => _canRedo;
        private set => this.RaiseAndSetIfChanged(ref _canRedo, value);
    }

    private string _nextUndoText = "Nothing to undo";
    /// <summary>What <see cref="UndoCommand"/> will undo, for the ribbon tooltip.</summary>
    public string NextUndoText
    {
        get => _nextUndoText;
        private set => this.RaiseAndSetIfChanged(ref _nextUndoText, value);
    }

    private string _nextRedoText = "Nothing to redo";
    /// <summary>What <see cref="RedoCommand"/> will redo, for the ribbon tooltip.</summary>
    public string NextRedoText
    {
        get => _nextRedoText;
        private set => this.RaiseAndSetIfChanged(ref _nextRedoText, value);
    }

    private readonly HashSet<GameFile> _historyHookedFiles = [];

    // Command gates as plain observables: the usual WhenAnyValue needs
    // ReactiveUI's scheduler, which view-model tests construct without
    // initializing. A button's IsEnabled also cannot be bound portably
    // beside a command, so the gate lives here.
    private readonly BoolState _canUndoState = new(false);
    private readonly BoolState _canRedoState = new(false);

    private sealed class BoolState(bool initial) : IObservable<bool>
    {
        private readonly List<IObserver<bool>> _observers = [];
        private bool _value = initial;

        public IDisposable Subscribe(IObserver<bool> observer)
        {
            _observers.Add(observer);
            observer.OnNext(_value);
            return new Unsubscriber(_observers, observer);
        }

        public void Set(bool value)
        {
            if (_value == value)
            {
                return;
            }

            _value = value;
            foreach (var observer in _observers.ToArray())
            {
                observer.OnNext(value);
            }
        }

        private sealed class Unsubscriber(List<IObserver<bool>> observers, IObserver<bool> observer) : IDisposable
        {
            private bool _disposed;

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                observers.Remove(observer);
            }
        }
    }

    /// <summary>Subscribes once per file instance, so every edit path keeps the
    /// ribbon state current. Reloading replaces the file instance, which is
    /// also what clears its history.</summary>
    internal void HookUndoHistory(GameFile file)
    {
        if (_historyHookedFiles.Add(file))
        {
            file.UndoHistoryChanged += RefreshUndoState;
        }
    }

    /// <summary>Drops every subscription when the profile switches, so a reload
    /// does not keep the previous profile's files (and their history texts)
    /// alive for the rest of the session.</summary>
    private void UnhookUndoHistory()
    {
        foreach (var file in _historyHookedFiles)
        {
            file.UndoHistoryChanged -= RefreshUndoState;
        }

        _historyHookedFiles.Clear();
    }

    /// <summary>Drops subscriptions for files the new rows no longer contain
    /// (a reload replaced the instances, or the profile was cleared), so their
    /// raw bytes and history texts are not retained for the session.</summary>
    private void PruneUnhookedFiles(HashSet<GameFile> currentFiles)
    {
        foreach (var file in _historyHookedFiles.Where(f => !currentFiles.Contains(f)).ToList())
        {
            file.UndoHistoryChanged -= RefreshUndoState;
            _historyHookedFiles.Remove(file);
        }
    }

    /// <summary>The file Undo or Redo would act on: the selected entry's file
    /// when it has a step, otherwise the file with the latest edit, or undo for a redo. An edit of the
    /// selected file ends redo there, also for steps that were undone in other files
    /// before it, so that a click on Redo cannot move on to a file it did not name.</summary>
    private (GameFile File, UndoHistoryEntry Entry)? HistoryTarget(bool redo)
    {
        var selected = _selectedRow?.Entry.File;
        var selectedEntry = redo ? selected?.PeekRedoEntry : selected?.PeekUndoEntry;
        if (selected != null && selectedEntry != null)
        {
            return (selected, selectedEntry);
        }

        (GameFile File, UndoHistoryEntry Entry)? best = null;
        foreach (var file in _activeProfile?.Files ?? [])
        {
            var entry = redo ? file.PeekRedoEntry : file.PeekUndoEntry;
            if (entry == null || (redo && selected != null && selected.LastEditOrder > entry.Order))
            {
                continue;
            }

            if (best == null || entry.Order > best.Value.Entry.Order)
            {
                best = (file, entry);
            }
        }

        return best;
    }

    private void RefreshUndoState()
    {
        var undo = HistoryTarget(redo: false);
        CanUndo = undo != null;
        _canUndoState.Set(CanUndo);
        NextUndoText = undo == null
            ? "Nothing to undo"
            : $"Undo: {undo.Value.Entry.Description}{(ReferenceEquals(undo.Value.File, _selectedRow?.Entry.File) ? "" : $" in {undo.Value.File.FileName}")}";

        var redo = HistoryTarget(redo: true);
        CanRedo = redo != null;
        _canRedoState.Set(CanRedo);
        NextRedoText = redo == null
            ? _activeProfile?.Files.FirstOrDefault(f => f.PeekRedoEntry != null) is { } blocked
                ? $"Nothing to redo here. Select {blocked.FileName} to redo its undone edit"
                : "Nothing to redo"
            : $"Redo: {redo.Value.Entry.Description}{(ReferenceEquals(redo.Value.File, _selectedRow?.Entry.File) ? "" : $" in {redo.Value.File.FileName}")}";
    }

    /// <summary>Undoes the newest edit of the selected file (or of the most
    /// recently edited file when the selected one has nothing to undo).</summary>
    public bool Undo()
    {
        if (IsBusy)
        {
            return false;
        }

        // A pending form or raw edit becomes the newest step first, so undoing
        // takes this last change back too.
        CommitPendingEditorEdits();
        if (Form?.HasRejectedValue == true && _selectedRow is { } row)
        {
            // A refused value is the newest change but has no step of its own.
            // Discard only that, not the accepted edit before it.
            _formGeneration++;
            IsFormLoading = false;
            Form = BuildFormCore(row.Entry, _activeProfile);
            ShowTransientStatus($"Discarded the value that was not accepted in {row.Entry.File.FileName}.");
            return true;
        }

        return RestoreHistoryStep(redo: false);
    }

    /// <summary>Redoes the newest undone edit. A pending form or raw edit is
    /// committed first and, like any new edit, ends redo instead of being lost.</summary>
    public bool Redo()
    {
        if (IsBusy)
        {
            return false;
        }

        var target = HistoryTarget(redo: true)?.Entry;
        CommitPendingEditorEdits();
        if (Form?.HasRejectedValue == true)
        {
            ShowTransientStatus("Nothing was redone: correct or undo the value that was not accepted first.");
            return false;
        }

        if (target != null && !ReferenceEquals(target, HistoryTarget(redo: true)?.Entry))
        {
            ShowTransientStatus("Nothing was redone: the edit you just made replaced the undone one.");
            return false;
        }

        return RestoreHistoryStep(redo: true);
    }

    private bool RestoreHistoryStep(bool redo)
    {
        if (HistoryTarget(redo) is not (var file, _))
        {
            return false;
        }

        var entry = redo ? file.TakeRedoEntry() : file.TakeUndoEntry();
        if (entry == null)
        {
            return false;
        }

        string target = redo ? entry.AfterText : entry.BeforeText;
        var before = file.Document;
        var restored = file.ParseText(target);
        bool structural = _templateService.FindForFile(file.EntryPath, _activeProfile?.Kind)?.IsBlockEntries == true &&
            IsStructuralChange(before, restored,
                file.Extension == ".mtr" ? file.CurrentText : string.Empty, target, file.Extension);
        int? moved = structural && ReferenceEquals(_selectedRow?.Entry.File, file) && _selectedRow != null
            ? MovedBlockIndex(before, restored, _selectedRow.Entry.BlockIndex)
            : null;

        file.RestoreHistoryText(restored, target);
        if (!redo) DropUndoneBatchStep(file, entry);
        SetRawSelection(null);

        if (structural)
        {
            RebuildChangedRows(moved);
        }
        else
        {
            RefreshAfterBatch([file], structural: false);
        }

        if (ChangedOnlyFilter)
        {
            // Undo can make the file clean, and redo can make it modified again.
            if (!Rows.SequenceEqual(FilteredRows())) ApplyFilter();
        }
        else
        {
            RefreshFilteredMembership();
        }

        WarnIfShadowed(SelectedRow);
        ShowTransientStatus(
            $"{(redo ? "Redid" : "Undid")}: {entry.Description} in {file.FileName}.");
        RefreshUndoState();
        return true;
    }

    /// <summary>The one structural-change test shared by raw edits, undo and
    /// redo restores, batch applies and undos, and comparison reverts: the
    /// top-level block keys changed (add, remove, rename or reorder), or a
    /// `.mtr` flipped between empty and non-empty (Rend2 ignores an empty
    /// `.mtr`, but comments alone replace the whole `.shader` file). Callers
    /// gate it on block-entry templates where rows derive from blocks.</summary>
    private static bool IsStructuralChange(Models.Fa.FaDocument before, Models.Fa.FaDocument after,
        string beforeText, string afterText, string extension) =>
        IsStructuralChangeKeys(BlockKeys(before), BlockKeys(after), beforeText, afterText, extension);

    /// <summary>The key-list form, for callers that snapshot block keys without
    /// reparsing (batch apply and undo).</summary>
    private static bool IsStructuralChangeKeys(IEnumerable<string> beforeKeys, IEnumerable<string> afterKeys,
        string beforeText, string afterText, string extension) =>
        !beforeKeys.SequenceEqual(afterKeys) ||
        (extension == ".mtr" && afterText.Length == 0 != (beforeText.Length == 0));
}
