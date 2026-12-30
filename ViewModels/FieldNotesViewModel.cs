using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

public sealed record FieldNoteRow(FieldNote Note, bool Missing)
{
    public override string ToString() => (Missing ? "Missing target · " : "") + Note.Target;
}

public sealed class FieldNotesViewModel : ViewModelBase
{
    private readonly FieldNoteStore _store;
    private readonly FieldNoteKey? _target;
    private readonly string _initialOld, _initialNew;
    private FieldNoteRow? _selected;
    private string _reason = "", _old = "", _new = "", _message = "";

    internal FieldNotesViewModel(FieldNoteStore store, HashSet<FieldNoteKey> found, FieldNoteKey? target,
        string oldValue, string newValue)
    {
        _store = store;
        _target = target;
        _initialOld = oldValue;
        _initialNew = newValue;
        if (target != null) found.Add(target);
        Rows = store.Notes.Select(n => new FieldNoteRow(n, !found.Contains(n.Target)))
            .OrderByDescending(r => r.Missing).ThenByDescending(r => r.Note.Date).ToList();
        _selected = target == null ? Rows.FirstOrDefault() : Rows.FirstOrDefault(r => r.Note.Target == target);
        DiscardChanges();
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Reason) or nameof(OldValue) or nameof(NewValue))
                this.RaisePropertyChanged(nameof(HasChanges));
        };
    }

    public IReadOnlyList<FieldNoteRow> Rows { get; }
    public string Destination => _target?.ToString() ?? "Open a field’s menu to add a note or assign a missing target.";
    public string Reason { get => _reason; set => this.RaiseAndSetIfChanged(ref _reason, value); }
    public string OldValue { get => _old; set => this.RaiseAndSetIfChanged(ref _old, value); }
    public string NewValue { get => _new; set => this.RaiseAndSetIfChanged(ref _new, value); }
    public string Message { get => _message; private set => this.RaiseAndSetIfChanged(ref _message, value); }
    public string Details => Selected is { Note: var n }
        ? $"{n.Target} · {n.Date:yyyy-MM-dd} · {n.Target.Source}" : Destination;
    public bool CanSave => _store.Problem == null && (Selected != null || _target != null);
    public bool CanAssign => _target != null && Selected?.Missing == true && !Rows.Any(r => r.Note.Target == _target);
    public bool HasChanges => Reason != (Selected?.Note.Reason ?? "") ||
        OldValue != (Selected?.Note.OldValue ?? _initialOld) || NewValue != (Selected?.Note.NewValue ?? _initialNew);

    public void DiscardChanges()
    {
        Reason = Selected?.Note.Reason ?? "";
        OldValue = Selected?.Note.OldValue ?? _initialOld;
        NewValue = Selected?.Note.NewValue ?? _initialNew;
        Message = _store.Problem ?? "";
    }

    public FieldNoteRow? Selected
    {
        get => _selected;
        set
        {
            if (HasChanges || value == _selected) return;
            this.RaiseAndSetIfChanged(ref _selected, value);
            DiscardChanges();
            this.RaisePropertyChanged(nameof(Details));
            this.RaisePropertyChanged(nameof(CanAssign));
            this.RaisePropertyChanged(nameof(CanSave));
        }
    }

    public bool Save(bool assign = false)
    {
        if (!CanSave || (assign && !CanAssign)) return false;
        if (string.IsNullOrWhiteSpace(Reason))
        {
            Message = "Enter a reason for the note.";
            return false;
        }
        var key = assign ? _target! : Selected?.Note.Target ?? _target!;
        return Apply(new FieldNote(key, Reason, OldValue, NewValue, DateTimeOffset.Now));
    }

    public bool Delete() => Selected != null && Apply(null);

    private bool Apply(FieldNote? replacement)
    {
        if (_store.Change(Selected?.Note, replacement)) return true;
        Message = _store.Problem ?? "Could not save the profile notes. Check the folder and try again.";
        return false;
    }
}
