using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;

namespace JediEdit.ViewModels;

/// <summary>Applies text from the raw editor and follows blocks that it moves.</summary>
public sealed partial class MainViewModel
{
    /// <summary>Applies editor text (on focus loss): reparses and marks the file dirty.
    /// Rebuilds the form afterwards so its editors cannot overwrite this raw edit.</summary>
    public void ApplyEditorText(string? text)
    {
        var row = SelectedRow;
        var file = row?.Entry.File;
        if (file == null || text == null || !IsRawEditableFor(row))
        {
            return;
        }

        // Saving re-applies the editor text, so a stale copy would undo this edit.
        Editor.Text = text;
        if (text == file.CurrentText)
        {
            return;
        }

        _diagnosticRawOffset = null;
        var document = file.ParseText(text);
        bool blocksChanged = _templateService.FindForFile(file.EntryPath)?.IsBlockEntries == true &&
            (!BlockKeys(file.Document).SequenceEqual(BlockKeys(document)) ||
             // Rend2 ignores an empty .mtr, but comments alone replace the whole .shader file.
             (file.Extension == ".mtr" && text.Length == 0 != (file.CurrentText.Length == 0)));
        int? movedIndex = blocksChanged ? MovedBlockIndex(file.Document, document, row!.Entry.BlockIndex) : null;
        file.ReplaceDocument(document);
        if (blocksChanged)
        {
            _movedBlockIndex = movedIndex;
            try
            {
                RebuildChangedRows();
            }
            finally
            {
                _movedBlockIndex = null;
            }

            WarnIfShadowed(SelectedRow);
            return;
        }
        RefreshFileRows(file);
        _formGeneration++;
        IsFormLoading = false;
        Form = BuildFormCore(row!.Entry, _activeProfile);
        Editor.IsEnabled = IsRawEditableFor(row);
        SelectionPreview.RefreshEditor();
        RefreshDiagnostics();
        WarnIfShadowed(row);
        RefreshFilteredMembership();
        UpdateStatus();
    }

    /// <summary>Applies pending raw text before a grid click is handled. The edit
    /// can replace every row, so this returns the row that now stands for the
    /// clicked one (the same instance when no rows were replaced).</summary>
    public EntryRowViewModel? ApplyEditorTextBeforeClick(EntryRowViewModel clicked)
    {
        var file = SelectedRow?.Entry.File;
        if (file == null || !IsRawEditableFor(SelectedRow)) return clicked;
        var before = file.Document;
        int generation = _rowGeneration;
        ApplyEditorText(Editor.Text);
        if (generation == _rowGeneration) return clicked;

        var entry = clicked.Entry;
        int index = ReferenceEquals(entry.File, file)
            ? MovedBlockIndex(before, file.Document, entry.BlockIndex) ?? entry.BlockIndex
            : entry.BlockIndex;
        return Rows.FirstOrDefault(r => ReferenceEquals(r.Entry.File, entry.File) && r.Entry.BlockIndex == index)
            ?? SelectedRow;
    }

    private void WarnIfShadowed(EntryRowViewModel? row)
    {
        if (row?.Entry.IsShadowed == true)
        {
            ShowTransientStatus($"Warning: shadowed copy - the winning duplicate will be used by the game. ({row.Entry.DuplicateSummary})");
        }
    }

    /// <summary>Keys of the top-level blocks that decide which rows a file has.
    /// Anonymous blocks count too, because rows address blocks by position.</summary>
    private static IEnumerable<string> BlockKeys(FaDocument document) =>
        document.Tokens.OfType<FaBlockToken>().Select(b => b.Key);

    /// <summary>Where the selected block ends up after a raw edit that adds or
    /// removes blocks, found by matching the unchanged blocks around the edit.</summary>
    private static int? MovedBlockIndex(FaDocument before, FaDocument after, int index)
    {
        var old = before.Tokens.OfType<FaBlockToken>().Select(b => b.RawText).ToList();
        var edited = after.Tokens.OfType<FaBlockToken>().Select(b => b.RawText).ToList();
        if (index < 0 || index >= old.Count) return null;

        int limit = Math.Min(old.Count, edited.Count);
        int prefix = 0;
        while (prefix < limit && old[prefix] == edited[prefix]) prefix++;
        if (index < prefix) return index;

        int suffix = 0;
        while (suffix < limit - prefix && old[^(suffix + 1)] == edited[^(suffix + 1)]) suffix++;
        return index >= old.Count - suffix
            ? index + edited.Count - old.Count
            : Math.Min(index, Math.Max(0, edited.Count - 1));
    }

    private int? _movedBlockIndex;
}
