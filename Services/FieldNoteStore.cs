using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Game;

namespace JediEdit.Services;

public sealed record FieldNoteKey(string GamePath, string Source, int? Member, string Entry, int EntryIndex,
    string Block, string Field, int Occurrence)
{
    public override string ToString() =>
        $"{GamePath} · {Entry}{(EntryIndex >= 0 ? $" #{EntryIndex + 1}" : "")} · {Block} / {Field}" +
        (Occurrence > 0 ? $" #{Occurrence + 1}" : "");
}

public sealed record FieldNote(FieldNoteKey Target, string Reason, string OldValue, string NewValue, DateTimeOffset Date);

internal sealed class FieldNoteStore
{
    private readonly string _path;
    internal IReadOnlyList<FieldNote> Notes { get; private set; }
    internal string? Problem { get; }

    internal FieldNoteStore(Guid profile, string? directory = null)
    {
        _path = Path.Combine(directory ?? ProfileStore.StoreDirectory, $"field-notes-{profile:N}.json");
        Notes = JsonStore.Load<List<FieldNote>>(_path, out string? problem, notes =>
        {
            if (notes.Any(n => n?.Target is not { GamePath: not null, Source: not null, Entry: not null,
                    Block: not null, Field: not null } || string.IsNullOrWhiteSpace(n.Reason) ||
                    n.OldValue == null || n.NewValue == null || n.Date == default) ||
                notes.DistinctBy(n => n.Target).Count() != notes.Count)
                throw new InvalidDataException("Damaged or repeated field note.");
        }) ?? [];
        Problem = problem;
    }

    internal bool Change(FieldNote? previous, FieldNote? replacement)
    {
        if (Problem != null) return false;
        var notes = Notes.ToList();
        if (previous != null && !notes.Remove(previous)) return false;
        if (replacement != null)
        {
            if (string.IsNullOrWhiteSpace(replacement.Reason) || notes.Any(n => n.Target == replacement.Target)) return false;
            notes.Add(replacement);
        }
        if (!JsonStore.Save(_path, notes)) return false;
        Notes = notes;
        return true;
    }
}
