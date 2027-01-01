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
    public Task<bool> TrySelectRowAsync(EntryRowViewModel? row) => TrySelectRowAsync(row, null);

    private Task<bool> TrySelectRowAsync(EntryRowViewModel? row, EntryFormViewModel? prepared)
    {
        // The grid selects its first row while its list is replaced; that is not
        // a choice by the user and must not override the row being restored.
        if (_replacingRows || ReferenceEquals(_selectedRow, row))
        {
            return Task.FromResult(true);
        }

        int selection = ++_formGeneration;
        SetRawSelection(null);
        _diagnosticReturnIssue = null;
        _diagnosticReturnProfileIssue = null;
        SelectedRow = row;
        Editor.Text = row?.Entry.File.RawDisplayText;
        Editor.IsEnabled = false;
        RefreshAnimationRanges();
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
        if (profile == null || prepared != null)
        {
            IsFormLoading = false;
            Form = prepared;
            Editor.IsEnabled = IsRawEditableFor(row);
            return Task.FromResult(true);
        }

        var file = row.Entry.File;
        IsFormLoading = true;
        Form = null;
        return BuildFormForSelectionAsync(row, file, profile, selection);
    }

    private int? _rawOffset;
    public int SelectedRawOffset => _rawOffset ?? EntryRawOffset();
    public int SelectedRawLength { get; private set; }

    private void SetRawSelection(int? offset, int length = 0)
    {
        _rawOffset = offset;
        SelectedRawLength = length;
    }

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
                var weapons = file.Extension == ".wpn" ? profile?.Weapons : null;
                var form = await Task.Run(async () =>
                {
                    if (FormBuildHookForTests is { } hook)
                    {
                        await hook(file);
                    }

                    lock (file.DocumentLock)
                    {
                        if (file.Revision != revision || isStale()) return null;
                        return BuildLockedForm(file, profile, links, targetBlock, entry.BlockPath, entry.BlockIndex, weapons);
                    }
                });

                if (isStale()) return null;
                if (file.Revision == revision && ReferenceEquals(file.Document, document) &&
                    ReferenceEquals(profile?.MapLinks, links) &&
                    (weapons == null || weapons == profile?.Weapons)) return form;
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
        string? blockPath = null, int blockIndex = -1, WeaponCatalog? weapons = null)
    {
        System.Diagnostics.Debug.Assert(file.DocumentLock.IsHeldByCurrentThread);
        if (file.IsUnavailable) return null;

        var template = _templateService.FindForFile(file.EntryPath, profile?.Kind);
        if (template?.Format == "holster" && file.IsRichText) return null;
        if (template != null && !template.MatchesShape(file.Document)) return null;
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
            template.Format == "bot" ? target => OpenPersonalityAsync(file, blockIndex, target) : OpenFileInFormAsync,
            targetBlock,
            blockPath,
            blockIndex,
            OpenReferenceAsync, Settings.ForFormat(file.Extension), weapons)
        {
            SoundOptions = Sounds,
            FindReferenceEntry = FindReferenceEntry,
            OpenOrCreateCompanion = OpenOrCreateCompanionAsync
        };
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

    private async Task OpenPersonalityAsync(GameFile bot, int index, GameFile personality)
    {
        if (!await OpenFileInFormAsync(personality) || SelectedRow?.Entry.File != personality ||
            Form?.Sections.FirstOrDefault() is not { } general) return;
        general.RelatedFiles.Add(new FormRelatedFileViewModel(bot, async () =>
        {
            var origin = _allRows.FirstOrDefault(r => r.Entry.File == bot && r.Entry.BlockIndex == index);
            if (origin != null) await OpenEntryAsync(origin);
        }));
    }

    public Task<bool> OpenEntryAsync(EntryRowViewModel row) => OpenEntryAsync(row, null);

    private async Task<bool> OpenEntryAsync(EntryRowViewModel row, EntryFormViewModel? prepared)
    {
        if (!_allRows.Contains(row))
        {
            return false;
        }

        if (!Rows.Contains(row))
        {
            var tab = _selectedFileTypeTab is { Id: not "all" }
                ? FileTypeTabs.FirstOrDefault(t => t.Id.Equals(row.FileTypeId, StringComparison.OrdinalIgnoreCase))
                : null;
            ResetFilters(RowFilter.All, tab);
        }

        bool selected = await TrySelectRowAsync(row, prepared);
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
            RefreshAnimationRanges();
            SelectionPreview.RefreshEditor();
        }

        RefreshFilteredMembership();
        UpdateStatus();
    }

    /// <summary>Template-driven form for the selected entry (null when the format has no template).</summary>
    private EntryFormViewModel? _form;
    private CancellationTokenSource? _mapTargetLoad;
    private async Task LoadTargetsAsync(EntryFormViewModel form)
    {
        using var load = new CancellationTokenSource();
        _mapTargetLoad = load;
        try { await form.LoadMapTargetsAsync(load.Token); }
        finally
        {
            if (_mapTargetLoad == load) _mapTargetLoad = null;
        }
    }

    internal Task MapTargetsLoaded { get; private set; } = Task.CompletedTask;
    public EntryFormViewModel? Form
    {
        get => _form;
        private set
        {
            _mapTargetLoad?.Cancel();
            _mapTargetLoad = null;
            this.RaiseAndSetIfChanged(ref _form, value);
            RaiseEditorState();
            UpdateDisplayedForm();
            if (value != null && SelectedRow?.Extension == ".siege")
            {
                MapTargetsLoaded = LoadTargetsAsync(value);
            }
        }
    }
}
