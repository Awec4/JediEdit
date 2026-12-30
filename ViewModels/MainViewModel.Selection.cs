using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>Selects entries and builds their forms.</summary>
public sealed partial class MainViewModel
{
    /// <summary>
    /// Selects a grid row. Navigation never prompts (feature 1): pending edits
    /// stay on their files (persisting in memory) and the status bar tracks them.
    /// </summary>
    public Task<bool> TrySelectRowAsync(EntryRowViewModel? row)
    {
        // The grid selects its first row while its list is replaced; that is not
        // a choice by the user and must not override the row being restored.
        if (_replacingRows || ReferenceEquals(_selectedRow, row))
        {
            return Task.FromResult(true);
        }

        int selection = ++_formGeneration;
        _diagnosticRawOffset = null;
        _diagnosticReturnIssue = null;
        _diagnosticReturnProfileIssue = null;
        SelectedRow = row;
        Editor.Text = row?.Entry.File.RawDisplayText;
        Editor.IsEnabled = false;
        Editor.NotifySelected();
        RefreshDiagnostics();
        UpdateStatus();
        if (row == null)
        {
            IsFormLoading = false;
            Form = null;
            return Task.FromResult(true);
        }

        var profile = _activeProfile;
        if (profile == null)
        {
            IsFormLoading = false;
            Form = null;
            Editor.IsEnabled = IsRawEditableFor(row);
            return Task.FromResult(true);
        }

        var file = row.Entry.File;
        IsFormLoading = true;
        Form = null;
        return BuildFormForSelectionAsync(row, file, profile, selection);
    }

    /// <summary>Where the raw-text caret starts: the exact occurrence a
    /// diagnostic jump landed on (EDIT-02), else where the selected block
    /// starts; 0 for rows that stand for a whole file.</summary>
    public int SelectedRawOffset => _diagnosticRawOffset ?? EntryRawOffset();

    private int EntryRawOffset()
    {
        var entry = _selectedRow?.Entry;
        return entry?.ResolveBlock() is { } block ? Math.Max(0, entry.File.Document.OffsetOf(block)) : 0;
    }

    /// <summary>Test seam: runs on the form-build worker before the form is built,
    /// so a test can pause a build while selections and edits pile up behind it.</summary>
    internal Func<GameFile, Task>? FormBuildHookForTests { get; set; }

    internal Action<GameFile>? FormConstructionForTests { get; set; }
    internal Action<Task>? FormBuildWaitForTests { get; set; }

    // Queue background requests without blocking the UI. The per-file lock
    // also excludes synchronous builds and edits during actual construction.
    private readonly SemaphoreSlim _formBuildGate = new(1, 1);

    private async Task<bool> BuildFormForSelectionAsync(
        EntryRowViewModel row, GameFile file, GameProfile profile, int selection)
    {
        bool IsStale() => selection != _formGeneration ||
            !ReferenceEquals(_selectedRow, row) ||
            !ReferenceEquals(row.Entry.File, file) ||
            !ReferenceEquals(_activeProfile, profile);

        // Heavy form construction (hundreds of fields, enum/flag/level rows)
        // happens off the UI thread so selection stays responsive.
        var form = await BuildCurrentFormAsync(row.Entry, profile, IsStale);
        if (IsStale())
        {
            return false;
        }

        Form = form;
        Editor.IsEnabled = IsRawEditableFor(row);
        IsFormLoading = false;
        return true;
    }

    private async Task<EntryFormViewModel?> BuildCurrentFormAsync(
        GameEntry entry, GameProfile? profile, Func<bool> isStale)
    {
        var file = entry.File;
        var wait = _formBuildGate.WaitAsync();
        FormBuildWaitForTests?.Invoke(wait);
        await wait;
        try
        {
            while (!isStale())
            {
                // Prime lazy parsing on the UI thread only after reaching the
                // front of the queue. Revert and replacement both bump Revision.
                var document = file.Document;
                var targetBlock = entry.ResolveBlock();
                int revision = file.Revision;
                // Another file can change the links without changing this revision.
                // Only the UI thread may refresh the profile's cached snapshot.
                var links = profile?.MapLinks;
                var form = await Task.Run(async () =>
                {
                    if (FormBuildHookForTests is { } hook)
                    {
                        await hook(file);
                    }

                    lock (file.DocumentLock)
                    {
                        if (file.Revision != revision || isStale()) return null;
                        return BuildLockedForm(file, profile, links, targetBlock, entry.BlockPath, entry.BlockIndex);
                    }
                });

                if (isStale()) return null;
                if (file.Revision == revision && ReferenceEquals(file.Document, document) &&
                    ReferenceEquals(profile?.MapLinks, links)) return form;
            }

            return null;
        }
        finally
        {
            _formBuildGate.Release();
        }
    }

    public EntryFormViewModel? BuildForm(GameFile file)
    {
        lock (file.DocumentLock)
        {
            return BuildLockedForm(file, _activeProfile, _activeProfile?.MapLinks);
        }
    }

    private EntryFormViewModel? BuildFormCore(GameEntry entry, GameProfile? profile)
    {
        lock (entry.File.DocumentLock)
        {
            return BuildLockedForm(entry.File, profile, profile?.MapLinks, entry.ResolveBlock(), entry.BlockPath, entry.BlockIndex);
        }
    }

    private EntryFormViewModel? BuildLockedForm(
        GameFile file, GameProfile? profile, MapLink? links, FaBlockToken? targetBlock = null,
        string? blockPath = null, int blockIndex = -1)
    {
        System.Diagnostics.Debug.Assert(file.DocumentLock.IsHeldByCurrentThread);
        if (file.IsUnavailable) return null;

        var template = _templateService.FindForFile(file.EntryPath);
        if (template == null || profile == null)
        {
            return null;
        }

        FormConstructionForTests?.Invoke(file);
        return new EntryFormViewModel(
            file,
            template,
            _templateService.Enums,
            profile.Assets,
            () => OnFormChanged(file, blockIndex),
            links,
            profile,
            OpenFileInFormAsync,
            targetBlock,
            blockPath,
            blockIndex,
            OpenReferenceAsync, Power);
    }

    /// <summary>Selects a loaded file's row and opens it in the form view,
    /// clearing filters that would hide it. Used by preview and Identity links.</summary>
    public async Task<bool> OpenFileInFormAsync(GameFile file)
    {
        var row = _allRows.FirstOrDefault(r => ReferenceEquals(r.Entry.File, file))
                  ?? _allRows.FirstOrDefault(r =>
                      r.Entry.File.NormalizedPath.Equals(file.NormalizedPath, StringComparison.OrdinalIgnoreCase));
        return row != null && await OpenEntryAsync(row);
    }

    public async Task<bool> OpenEntryAsync(EntryRowViewModel row)
    {
        if (!_allRows.Contains(row))
        {
            return false;
        }

        if (!Rows.Contains(row))
        {
            EndRelatedView();
            if (_filterText.Length > 0)
            {
                FilterText = string.Empty;
            }

            if (!string.IsNullOrEmpty(_extensionFilter) && _extensionFilter != "All")
            {
                ExtensionFilter = "All";
            }

            SelectedRowFilter = RowFilter.All;
            SelectedCategory = AssetCategory.Any;

            if (_selectedFileTypeTab is { Id: not "all" })
            {
                var targetTab = FileTypeTabs.FirstOrDefault(t =>
                    t.Id.Equals(row.FileTypeId, StringComparison.OrdinalIgnoreCase));
                if (targetTab != null && !ReferenceEquals(targetTab, _selectedFileTypeTab))
                {
                    SelectedFileTypeTab = targetTab;
                }
            }

            if (!Rows.Contains(row))
            {
                ApplyFilter();
            }
        }

        bool selected = await TrySelectRowAsync(row);
        if (selected)
        {
            ScrollToRowRequested?.Invoke(row);
        }

        return selected;
    }

    /// <summary>Raised when navigation should scroll the grid to a row.</summary>
    public event Action<EntryRowViewModel>? ScrollToRowRequested;

    private void OnFormChanged(GameFile file, int blockIndex)
    {
        var index = SelectedRow?.Entry.File == file ? Form?.CommitBlocks : null;
        RefreshFileRows(file, blockIndex, index);
        RefreshDiagnostics(index);

        // Keep the raw editor in sync: a later Raw->Form tab switch would
        // otherwise apply the stale editor text over these edits.
        if (SelectedRow != null && ReferenceEquals(SelectedRow.Entry.File, file))
        {
            Editor.Text = file.RawDisplayText;
            SelectionPreview.RefreshEditor();
        }

        RefreshFilteredMembership();
        UpdateStatus();
    }

    /// <summary>Template-driven form for the selected entry (null when the format has no template).</summary>
    private EntryFormViewModel? _form;
    public EntryFormViewModel? Form
    {
        get => _form;
        private set
        {
            this.RaiseAndSetIfChanged(ref _form, value);
            RaiseEditorState();
            UpdateDisplayedForm();
        }
    }
}
