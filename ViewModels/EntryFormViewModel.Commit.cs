using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

public sealed partial class EntryFormViewModel
{
    // The synchronous change callback refreshes both the grid and the diagnostics pane.
    internal LoadErrorCheck.BlockIndex? CommitBlocks { get; private set; }

    /// <summary>Runs the template validator over the current document.</summary>
    private void RefreshValidation(LoadErrorCheck.BlockIndex? index = null)
    {
        var issues = MbchValidator.Validate(
            _file.Document, _template, _enums, _file.Document.Serialize(), _targetBlock, index);
        var parts = issues
            .OrderByDescending(i => i.IsMajor).ThenByDescending(i => i.IsError)
            .Select(i => (i.IsMajor ? "MAJOR " : i.IsError ? "ERROR " : "warning ") + i.Field + " (" + i.Code + "): " + i.Message);
        ValidationSummary = string.Join(Environment.NewLine, parts);
        ValidationHasErrors = issues.Any(i => i.IsError);
        this.RaisePropertyChanged(nameof(HasValidationIssuesWithoutErrors));
    }

    internal bool HasPendingEdits =>
        FieldScopes().Any(scope => scope.Any(f => f.IsEdited)) ||
        RawBlockLists.Any(list => list.Blocks.Any(block => block.IsEdited)) ||
        AllTabs.OfType<FormClassListViewModel>().Any(list => list.Classes.Any(item =>
            (item.IsDirty && item.Value != item.Token.Value) ||
            item.Subclasses.Any(sub => sub.IsDirty && sub.Value != sub.Token.Value)));

    /// <summary>Applies every field editor's content into the document.</summary>
    public void Commit()
    {
        using var documentLock = _file.DocumentLock.EnterScope();
        var document = _file.Document;
        // Raw edits can replace the document before a previous editor loses focus.
        if (_template.IsBlockEntries && _targetBlock != null && !document.Tokens.Contains(_targetBlock))
        {
            return;
        }

        string? blockKey = _template.IsBlockEntries
            ? _targetBlock?.Key
            : _template.HeaderBlock;
        // Block keys repeat per entry (every ClassInfo block shares its key),
        // so the entry index is part of the identity: quick edits of one
        // field in two entries must not coalesce into one undo step.
        // Most commits change nothing, so it is looked up on first use.
        int? cachedEntryIndex = null;
        int EntryIndex() => cachedEntryIndex ??= TopLevelBlockIndex(document, _targetBlock);
        RefreshVehicleFields();
        bool changed = false;
        string? firstError = null;
        // What this commit changed, for the undo history label (AUD-18). A
        // single field keeps its key so quick edits of it join into one step.
        var changedLabels = new List<string>();
        string? changedKey = null;

        void NoteChanged(string label, string? key)
        {
            changedLabels.Add(label);
            changedKey = changedLabels.Count == 1 ? key : null;
        }

        foreach (var tab in AllTabs)
        {
            switch (tab)
            {
                case FormSectionViewModel section:
                    foreach (var field in section.Fields)
                    {
                        bool fieldChanged = field.Commit(document, blockKey, _enums, _targetBlock);
                        changed |= fieldChanged;
                        if (fieldChanged)
                        {
                            NoteChanged(field.Label, $"form:{blockKey}#{EntryIndex()}:{field.Key}");
                        }

                        if (firstError == null && field.Error.Length > 0)
                        {
                            firstError = $"{field.Label}: {field.Error}";
                        }
                    }

                    break;

                case FormBlockViewModel block:
                    if (block.Commit(document, _enums))
                    {
                        changed = true;
                        NoteChanged(block.Title, null);
                    }

                    if (firstError == null)
                    {
                        firstError = FindBlockError(block);
                    }

                    break;

                case FormBlockListViewModel blockList:
                    if (blockList.Commit(document, _enums))
                    {
                        changed = true;
                        NoteChanged(blockList.Title, null);
                    }

                    if (firstError == null)
                    {
                        firstError = FindBlockListError(string.Empty, blockList);
                    }

                    break;

                case FormRawBlockListViewModel rawBlockList:
                    if (rawBlockList.Commit(document))
                    {
                        changed = true;
                        // Edits of two blocks must stay two undo steps.
                        NoteChanged(rawBlockList.Title, rawBlockList.CommittedBlock is { } committed
                            ? $"rawblock:{rawBlockList.Title}#{committed}"
                            : null);
                    }

                    break;

                case FormClassListViewModel classList:
                    if (classList.Commit(document, _enums))
                    {
                        changed = true;
                        NoteChanged(classList.Title, null);
                    }
                    foreach (var classItem in classList.Classes)
                    {
                        if (firstError == null && classItem.Error.Length > 0)
                        {
                            firstError = $"{classItem.Title}: {classItem.Error}";
                        }

                        foreach (var subclass in classItem.Subclasses)
                        {
                            if (firstError == null && subclass.Error.Length > 0)
                            {
                                firstError = $"{classItem.Title} / {subclass.Title}: {subclass.Error}";
                            }
                        }
                    }

                    break;
            }
        }

        LoadErrorCheck.BlockIndex? index = null;
        if (changed)
        {
            string entryLabel = _template.IsBlockEntries && EntryIndex() >= 0
                ? $"{BlockPath ?? FileName}#{EntryIndex()}"
                : BlockPath ?? FileName;
            _file.LabelNextEdit(
                changedLabels.Count == 1
                    ? $"Edit {changedLabels[0]} in {entryLabel}"
                    : $"Edit form in {entryLabel}",
                changedLabels.Count == 1 ? changedKey : null);
            _file.MarkEdited();
            foreach (var section in Sections) section.Skills?.Refresh(document, _power);
            if (_template.IsBlockEntries) index = new(document, _template);
            CommitBlocks = index;
            try
            {
                _changed();
            }
            finally
            {
                CommitBlocks = null;
            }
            RefreshLinksAfterRename();
        }

        RefreshFileSummary(index);
        Error = firstError ?? string.Empty;
    }

    private static int TopLevelBlockIndex(FaDocument document, FaBlockToken? target)
    {
        if (target == null) return -1;
        int index = 0;
        foreach (var token in document.Tokens)
        {
            if (ReferenceEquals(token, target)) return index;
            if (token is FaBlockToken) index++;
        }

        return -1;
    }

    /// <summary>True when the last commit refused a value, which therefore exists
    /// only in this form.</summary>
    internal bool HasRejectedValue => AllTabs.Any(tab => tab switch
    {
        FormSectionViewModel section => section.Fields.Any(f => f.IsRejected),
        FormBlockViewModel block => BlockFieldsRecursive(block).Any(f => f.IsRejected),
        FormBlockListViewModel list => BlockListFieldsRecursive(list).Any(f => f.IsRejected),
        FormClassListViewModel classes => classes.Classes.Any(c => c.IsRejected || c.Subclasses.Any(s => s.IsRejected)),
        _ => false
    });

    private static string? FindBlockError(FormBlockViewModel block)
    {
        foreach (var field in block.Fields)
        {
            if (field.Error.Length > 0)
            {
                return $"{block.Title} / {field.Label}: {field.Error}";
            }
        }

        foreach (var group in block.Groups)
        {
            if (FindBlockError(group) is { } error)
            {
                return $"{block.Title} / {error}";
            }
        }

        foreach (var list in block.BlockLists)
        {
            if (FindBlockListError(block.Title, list) is { } error)
            {
                return error;
            }
        }

        return null;
    }

    private static string? FindBlockListError(string prefix, FormBlockListViewModel blockList)
    {
        foreach (var instance in blockList.Instances)
        {
            string location = prefix.Length == 0 ? instance.Title : $"{prefix} / {instance.Title}";
            foreach (var field in instance.Fields)
            {
                if (field.Error.Length > 0)
                {
                    return $"{location} / {field.Label}: {field.Error}";
                }
            }

            foreach (var child in instance.BlockLists)
            {
                if (FindBlockListError(location, child) is { } error)
                {
                    return error;
                }
            }
        }

        return null;
    }
}
