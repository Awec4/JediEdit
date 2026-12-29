using System;
using System.Linq;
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
        RefreshVehicleFields();
        bool changed = false;
        string? firstError = null;

        foreach (var tab in AllTabs)
        {
            switch (tab)
            {
                case FormSectionViewModel section:
                    foreach (var field in section.Fields)
                    {
                        changed |= field.Commit(document, blockKey, _enums, _targetBlock);
                        if (firstError == null && field.Error.Length > 0)
                        {
                            firstError = $"{field.Label}: {field.Error}";
                        }
                    }

                    break;

                case FormBlockViewModel block:
                    changed |= block.Commit(document, _enums);
                    if (firstError == null)
                    {
                        firstError = FindBlockError(block);
                    }

                    break;

                case FormBlockListViewModel blockList:
                    changed |= blockList.Commit(document, _enums);
                    if (firstError == null)
                    {
                        firstError = FindBlockListError(string.Empty, blockList);
                    }

                    break;

                case FormRawBlockListViewModel rawBlockList:
                    changed |= rawBlockList.Commit(document);
                    break;

                case FormClassListViewModel classList:
                    changed |= classList.Commit(document, _enums);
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
            _file.MarkEdited();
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

        // The character readout is computed from CurrentText; commit may have
        // changed it without a rebuild.
        this.RaisePropertyChanged(nameof(CharacterCount));
        RefreshValidation(index);
        Error = firstError ?? string.Empty;
    }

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
