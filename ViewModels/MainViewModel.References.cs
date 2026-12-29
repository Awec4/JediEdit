using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>An entry that refers to the selected one, and the fields it does so in.</summary>
public sealed record ReferenceItem(EntryRowViewModel Row, string Fields)
{
    public string Name => Row.DisplayName;
    public string Location => DuplicateItem.Describe(Row.Entry);
    public string Status => Row.DuplicateDisplay;
    public bool Modified => Row.IsModified;
}

/// <summary>Lists what refers to the selected entry and follows references from its form.</summary>
public sealed partial class MainViewModel
{
    private readonly ReferenceIndex _references;
    private CancellationTokenSource? _referenceSearch;

    public bool ShowReferencesTab => SelectedRow != null &&
        AssetReferences.To(SelectedRow.Entry, _activeProfile?.Kind.TemplateId()).Count > 0;

    private bool _referencesActive;
    public bool ReferencesActive
    {
        get => _referencesActive;
        set
        {
            if (_referencesActive == value) return;
            this.RaiseAndSetIfChanged(ref _referencesActive, value);
            RefreshReferences();
        }
    }

    private IReadOnlyList<ReferenceItem> _referenceItems = [];
    public IReadOnlyList<ReferenceItem> ReferenceItems
    {
        get => _referenceItems;
        private set => this.RaiseAndSetIfChanged(ref _referenceItems, value);
    }

    private string _referenceSummary = string.Empty;
    public string ReferenceSummary
    {
        get => _referenceSummary;
        private set => this.RaiseAndSetIfChanged(ref _referenceSummary, value);
    }

    /// <summary>Completes once the References tab is up to date. Never faults.</summary>
    public Task ReferenceSearch { get; private set; } = Task.CompletedTask;

    private void RefreshReferences()
    {
        this.RaisePropertyChanged(nameof(ShowReferencesTab));
        _referenceSearch?.Cancel();
        ReferenceItems = [];
        ReferenceSummary = string.Empty;
        if (!ReferencesActive || SelectedRow is not { } selected) return;
        ReferenceSummary = "Searching…";
        ReferenceSearch = FindReferencesAsync(selected);
    }

    private async Task FindReferencesAsync(EntryRowViewModel selected)
    {
        // As with row checks, a superseding request can still be canceling this source.
        var search = new CancellationTokenSource();
        _referenceSearch = search;
        try
        {
            string? gameId = _activeProfile?.Kind.TemplateId();
            var found = await _references.FindAsync(
                _allRows.Select(r => r.Entry.File), AssetReferences.To(selected.Entry, gameId), gameId, search.Token);
            if (search.IsCancellationRequested) return;

            var byEntry = found.ToLookup(f => (f.File, f.Found.BlockIndex), f => f.Found.Location);
            var items = _allRows.Where(r => r != selected && byEntry.Contains((r.Entry.File, r.Entry.BlockIndex)))
                .Select(r => new ReferenceItem(r, string.Join(", ",
                    byEntry[(r.Entry.File, r.Entry.BlockIndex)].Distinct(StringComparer.OrdinalIgnoreCase))))
                .OrderBy(i => i.Row.Extension, StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => i.Row.IsShadowed).ToList();
            ReferenceItems = items;
            ReferenceSummary = items.Count == 0 ? "No references found" : $"Referenced by ({items.Count})";
        }
        catch (Exception ex)
        {
            if (!search.IsCancellationRequested) ReferenceSummary = $"Search failed: {ex.GetBaseException().Message}";
        }
        finally
        {
            if (_referenceSearch == search) _referenceSearch = null;
        }
    }

    /// <summary>Raised for models, skins, sounds and images, which only the Assets window lists.</summary>
    public event Action<AssetSource>? AssetRequested;

    /// <summary>Selects the entry a reference names, or asks the view to show the asset.</summary>
    public async Task OpenReferenceAsync(AssetReference reference)
    {
        if (_activeProfile is not { } profile) return;
        if (AssetReferences.FindEntry(_allRows.Select(r => r.Entry), reference) is { } entry)
        {
            await OpenEntryAsync(_allRows.First(r => r.Entry == entry));
        }
        else if (AssetReferences.FindSource(profile, reference) is { } source)
        {
            AssetRequested?.Invoke(source);
        }
        else
        {
            ShowTransientStatus($"'{reference.Name}' was not found in this profile.");
        }
    }
}
