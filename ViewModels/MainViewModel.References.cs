using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed record ReferenceOccurrence(EntryRowViewModel Row, FoundReference Match, int Number)
{
    public string Label => $"{Number}. {Match.Location}";
    public string AccessibleName => $"Go to {Row.DisplayName}, {Label}";
}

/// <summary>An entry that refers to the selected one, and the fields it does so in.</summary>
public sealed record ReferenceItem(EntryRowViewModel Row, IReadOnlyList<ReferenceOccurrence> Occurrences)
{
    public string Fields => string.Join(", ", Occurrences.Select(o => o.Match.Location).Distinct(StringComparer.OrdinalIgnoreCase));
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

    private EntryRowViewModel? _origin;
    private EntryRowViewModel? _destination;
    private List<ReferenceOccurrence> _matches = [];
    private int _position = -1;
    private bool _moving;
    private bool _refreshing;
    public bool FollowingReferences => _destination != null;
    public string ReferencePosition => _refreshing ? "Outdated results — searching…" :
        _matches.Count == 0 ? "No references" :
        _position < 0 ? $"{_matches.Count} remaining" : $"{_position + 1} of {_matches.Count}";
    public string? ReferenceOrigin => _origin?.DisplayName;
    public event Action<bool, FieldViewModel?>? ReferenceNavigationRequested;

    public bool ShowReferencesTab => (_origin ?? SelectedRow) is { } row &&
        AssetReferences.To(row.Entry, _activeProfile?.Kind.TemplateId()).Count > 0;

    private bool _referencesActive;
    public bool ReferencesActive
    {
        get => _referencesActive;
        set
        {
            if (_referencesActive == value) return;
            this.RaiseAndSetIfChanged(ref _referencesActive, value);
            if (!FollowingReferences) RefreshReferences();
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

    private void RefreshReferences(bool selectionChanged = false)
    {
        if (selectionChanged && FollowingReferences && SelectedRow == _destination) return;
        if (FollowingReferences && SelectedRow != _destination)
        {
            _destination = null;
            this.RaisePropertyChanged(nameof(FollowingReferences));
        }
        var selected = FollowingReferences ? _origin : ReferencesActive ? SelectedRow : null;
        _referenceSearch?.Cancel();
        if (_origin != selected)
        {
            _origin = selected;
            ReferenceItems = [];
            _matches = [];
            _position = -1;
            this.RaisePropertyChanged(nameof(ReferenceOrigin));
        }
        this.RaisePropertyChanged(nameof(ShowReferencesTab));
        _refreshing = _matches.Count > 0;
        this.RaisePropertyChanged(nameof(ReferencePosition));
        ReferenceSummary = selected == null ? "" : _refreshing ? ReferencePosition : "Searching…";
        if (selected == null) return;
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

            var byEntry = found.ToLookup(f => (f.File, f.Found.BlockIndex), f => f.Found);
            var items = _allRows.Where(r => r != selected && byEntry.Contains((r.Entry.File, r.Entry.BlockIndex)))
                .Select(r => new ReferenceItem(r, byEntry[(r.Entry.File, r.Entry.BlockIndex)]
                    .OrderBy(match => match.Start).Select((match, i) => new ReferenceOccurrence(r, match, i + 1)).ToList()))
                .OrderBy(i => i.Row.Extension, StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => i.Row.IsShadowed).ToList();
            var previous = _matches.ElementAtOrDefault(_position);
            _matches = items.SelectMany(item => item.Occurrences).ToList();
            _position = previous == null ? -1 : IndexOf(previous);
            _refreshing = false;
            this.RaisePropertyChanged(nameof(ReferencePosition));
            ReferenceItems = items;
            ReferenceSummary = items.Count == 0 ? "No references found" : $"Referenced by ({items.Count})";
        }
        catch (Exception ex)
        {
            if (!search.IsCancellationRequested)
            {
                _refreshing = false;
                this.RaisePropertyChanged(nameof(ReferencePosition));
                ReferenceSummary = $"Search failed: {ex.GetBaseException().Message}";
            }
        }
        finally
        {
            if (_referenceSearch == search) _referenceSearch = null;
        }
    }

    private int IndexOf(ReferenceOccurrence occurrence) =>
        _matches.FindIndex(o => o.Row == occurrence.Row && o.Number == occurrence.Number &&
            o.Match.Location == occurrence.Match.Location);

    private FieldCandidate? ReferenceField(GameFile file, FoundReference match)
    {
        if (Form is not { } form) return null;
        var template = _templateService.FindForFile(file.EntryPath, _activeProfile?.Kind);
        var document = file.Document;
        FieldCandidate? result = null;
        foreach (var candidate in FormFieldCandidates(form, file, template))
        {
            var field = candidate.Field;
            if (!field.IsVisible || !field.IsReference || !form.VisibleTabs.Contains(candidate.Tab)) continue;
            if (candidate.ScopeBlock == null && candidate.ScopeBlockKey != null) continue;
            // Compare the live binding with the scanner's range. A shadowed scalar
            // has the same key but its value lies outside the editor's token.
            var scope = candidate.ScopeBlock?.Children ?? document.Tokens;
            var token = field.FieldTemplate.PerOccurrence ? field.OccurrenceToken
                : FaDocument.FindEffective(scope, field.Key, field.LastValueWins);
            if (token == null) continue;
            int offset = document.OffsetOf(token);
            if (offset < 0) continue;
            int start = ReferenceIndex.ValueStart(offset, token);
            if (match.Start < start || match.Start + match.Length > start + token.Value.Length) continue;
            if (result != null) return null;
            result = candidate;
        }
        return result;
    }

    private bool CanLeaveReferenceField()
    {
        if (Form is not ({ HasPendingEdits: true } or { HasRejectedValue: true })) return true;
        Announce("Finish or correct the current form edit before navigating references.");
        return false;
    }

    public async Task NavigateReferenceAsync(int direction, ReferenceOccurrence? occurrence = null)
    {
        if (_moving || _origin is not { } origin || !CanLeaveReferenceField()) return;
        _moving = true;
        try
        {
            ApplyEditorText(Editor.Text);
            if (_origin != origin) return;
            if (_matches.Any(o => o.Row.Entry.File.Revision != o.Match.Revision) && ReferenceSearch.IsCompleted)
                RefreshReferences();
            await ReferenceSearch;
            if (_origin != origin || !ReferenceSearch.IsCompleted || !CanLeaveReferenceField()) return;
            int index = occurrence != null ? IndexOf(occurrence) :
                _position < 0 ? (direction > 0 ? 0 : _matches.Count - 1) : _position + direction;
            if (occurrence == null && _matches.Count > 0) index = (index + _matches.Count) % _matches.Count;
            if (_matches.ElementAtOrDefault(index) is not { } target ||
                target.Row.Entry.File.Revision != target.Match.Revision)
            {
                Announce("Reference no longer available");
                return;
            }

            _destination = target.Row;
            _position = index;
            this.RaisePropertyChanged(nameof(FollowingReferences));
            this.RaisePropertyChanged(nameof(ReferencePosition));
            if (!await OpenEntryAsync(target.Row) || SelectedRow != target.Row || _origin != origin) return;
            if (target.Row.Entry.File.Revision != target.Match.Revision)
            {
                Announce("Reference no longer available");
                return;
            }
            SetRawSelection(target.Match.Start, target.Match.Length);
            Editor.NotifySelected();
            var candidate = ReferenceField(target.Row.Entry.File, target.Match);
            if (candidate != null) Form!.SelectedTab = candidate.Tab;
            Announce($"Reference {ReferencePosition}, {target.Row.DisplayName}, {target.Match.Location}");
            ReferenceNavigationRequested?.Invoke(false, candidate?.Field);
        }
        finally
        {
            _moving = false;
        }
    }

    /// <summary>Selects one literal found by the asset browser, unless its document changed since.</summary>
    private async Task OpenLiteralAsync(LiteralOccurrence hit)
    {
        var file = hit.File;
        var row = _allRows.FirstOrDefault(r => r.Entry.File == file && r.Entry.BlockIndex == hit.BlockIndex)
            ?? _allRows.FirstOrDefault(r => r.Entry.File == file);
        if (row == null || !hit.IsCurrent)
        {
            ShowTransientStatus("The reference is no longer available. Search again.");
            return;
        }
        if (!await OpenEntryAsync(row) || SelectedRow != row) return;
        if (!hit.IsCurrent)
        {
            ShowTransientStatus("The reference is no longer available. Search again.");
            return;
        }
        SetRawSelection(hit.Start, hit.Length);
        Editor.NotifySelected();
        var candidate = ReferenceField(file, new(hit.BlockIndex, "", new(hit.Kind, hit.Spelling),
            hit.Start, hit.Length, hit.Revision));
        if (candidate != null) Form!.SelectedTab = candidate.Tab;
        Announce($"Reference to {hit.GamePath}, {row.DisplayName}");
        ReferenceNavigationRequested?.Invoke(false, candidate?.Field);
    }

    public async Task BackToReferencesAsync()
    {
        if (_moving || !FollowingReferences || _origin is not { } origin || !CanLeaveReferenceField()) return;
        ApplyEditorText(Editor.Text);
        if (_origin != origin) return;
        _destination = origin;
        if (!await OpenEntryAsync(origin) || SelectedRow != origin) return;
        ReferencesActive = true;
        _destination = null;
        this.RaisePropertyChanged(nameof(FollowingReferences));
        Announce($"References to {origin.DisplayName}");
        ReferenceNavigationRequested?.Invoke(true, null);
    }

    /// <summary>Raised for models, skins, sounds and images, which only the Assets window lists.</summary>
    public event Action<AssetSource>? AssetRequested;

    /// <summary>Selects the entry a reference names, or asks the view to show the asset.</summary>
    internal Services.Audio.SoundOptions Sounds { get; set; } = new();

    private GameEntry? FindReferenceEntry(AssetReference reference) =>
        AssetReferences.FindEntry(_allRows.Select(r => r.Entry), reference);

    public async Task OpenReferenceAsync(AssetReference reference)
    {
        if (_activeProfile is not { } profile) return;
        if (FindReferenceEntry(reference) is { } entry)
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
