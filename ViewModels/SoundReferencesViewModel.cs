using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

public enum SoundView { Selected, All, Problems, Unused, Unchecked }

/// <summary>One sound name in a document, a sound that no document names, or an input the scan skipped.</summary>
internal sealed record SoundItem(string Status, string Name, string Detail, LiteralOccurrence? Hit = null)
{
    public bool IsProblem => Status is SoundReferencesViewModel.Missing or SoundReferencesViewModel.Ambiguous;
    /// <summary>Names and paths only, so that a filter does not match the wording around them.</summary>
    internal bool Matches(string text) => (Hit is { } hit
        ? new[] { Name, hit.Spelling, hit.File.EntryPath, hit.Source.Source, hit.Winner?.Source ?? "" }
        : [Name, Detail]).Any(part => part.Contains(text, StringComparison.OrdinalIgnoreCase));
    public string AccessibleName => $"{Status}, {Name}, {Detail.Replace('\n', ' ')}";
}

/// <summary>Literal sound names in loaded documents and the copy that each one uses. Read-only.</summary>
internal sealed class SoundReferencesViewModel : ViewModelBase
{
    internal const string Missing = "Missing";
    internal const string Ambiguous = "Ambiguous";
    internal const string Overridden = "Overrides copies";
    internal const string Found = "Found";
    internal const string NoKnownUse = "No known use";
    internal const string NotChecked = "Not checked";

    private readonly SoundItem[] _uses;
    private readonly SoundItem[] _unused;
    private readonly SoundItem[] _gaps;
    private readonly AssetMember? _selected;
    private readonly string _selectedNote = "";

    private SoundReferencesViewModel(LiteralScan scan, ILookup<string, AssetMember> copies, AssetMember? selected,
        CancellationToken token)
    {
        var hits = scan.Occurrences.Where(h => h.Kind == "sound").ToArray();
        _uses = hits.Select(hit => Describe(hit, copies)).ToArray();
        token.ThrowIfCancellationRequested();
        var used = hits.Where(h => h.Winner != null).Select(h => h.GamePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _unused = copies.Where(group => !used.Contains(group.Key))
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => new SoundItem(NoKnownUse, group.Key, "Winner " + Winner(group).Origin)).ToArray();
        token.ThrowIfCancellationRequested();
        // A missing sound is already listed as a use. Image and model names do not concern this view.
        var listed = hits.Select(h => (h.Source, (int?)h.Start)).ToHashSet();
        _gaps = scan.Gaps.Where(gap => gap.Kind is null or "sound" && !listed.Contains((gap.Source, gap.Start)))
            .Select(gap => new SoundItem(NotChecked, gap.Name ?? gap.GamePath,
                $"{gap.Reason}\n{gap.GamePath} · {gap.Source.Source}")).ToArray();
        if (selected != null && copies[selected.GamePath].Contains(selected))
        {
            _selected = selected;
            var winner = Winner(copies[selected.GamePath]);
            _selectedNote = winner == selected ? "This copy wins. " : $"Overridden by {winner.Origin}. Uses play that copy. ";
        }
        _view = HasSelected ? SoundView.Selected : SoundView.All;
        Refresh();
    }

    internal static SoundReferencesViewModel Create(GameProfile profile, TemplateService templates,
        AssetMember? selected, CancellationToken token)
    {
        var scan = new ReferenceIndex(templates).ScanLiterals(profile, token);
        var loose = new List<AssetMember>();
        foreach (var (path, order) in profile.LooseSources)
        {
            token.ThrowIfCancellationRequested();
            if (!IsSound(path)) continue;
            try { loose.Add(AssetMember.Loose(path, order)); }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
        }
        var copies = profile.ArchiveMembers.Where(m => IsSound(m.GamePath)).Concat(loose)
            .ToLookup(m => m.GamePath, StringComparer.OrdinalIgnoreCase);
        return new(scan, copies, selected, token);
    }

    private static bool IsSound(string path) => EntryPaths.Extension(path).ToLowerInvariant() is ".wav" or ".mp3";

    private static AssetMember Winner(IEnumerable<AssetMember> copies) =>
        copies.Aggregate((best, next) => next.PriorityAgainst(best) > 0 ? next : best);

    private static SoundItem Describe(LiteralOccurrence hit, ILookup<string, AssetMember> copies)
    {
        string document = $"{hit.File.EntryPath} · {hit.Source.Source}\nWritten as {hit.Spelling} at offset {hit.Start:N0}";
        if (hit.Winner is not { } winner) return new(Missing, hit.GamePath, document, hit);
        // Members repeated inside the winning archive are ambiguous. Copies in other sources are overridden.
        int others = copies[hit.GamePath].Count(m => !ProfileSettings.PathComparer.Equals(m.Source, winner.Source));
        string status = hit.Alternatives.Count > 0 || hit.AmbiguousSource ? Ambiguous : others > 0 ? Overridden : Found;
        string reason = hit.Alternatives.Count > 0 ? $" · {hit.Alternatives.Count + 1} members share this path" : "";
        if (hit.AmbiguousSource) reason += " · Several documents share this path in the source";
        if (others > 0) reason += $" · {others} overridden";
        return new(status, hit.GamePath, $"{document}\nWinner {winner.Origin}{reason}", hit);
    }

    public bool HasSelected => _selected != null;

    private SoundView _view;
    public int ViewIndex
    {
        get => (int)_view;
        set
        {
            if (value < 0 || (int)_view == value) return;
            _view = (SoundView)value;
            this.RaisePropertyChanged();
            Refresh();
        }
    }

    private string _filter = "";
    public string Filter
    {
        get => _filter;
        set
        {
            if (_filter == (value ?? "")) return;
            _filter = value ?? "";
            this.RaisePropertyChanged();
            Refresh();
        }
    }

    private SoundItem? _current;
    public SoundItem? Current
    {
        get => _current;
        set
        {
            this.RaiseAndSetIfChanged(ref _current, value);
            this.RaisePropertyChanged(nameof(CanGo));
        }
    }

    public bool CanGo => Current?.Hit != null;
    public IReadOnlyList<SoundItem> Items { get; private set; } = [];
    public string Summary { get; private set; } = "";

    private void Refresh()
    {
        IEnumerable<SoundItem> items = _view switch
        {
            SoundView.Selected => _selected == null ? [] : _uses.Where(u => u.Hit!.Winner != null &&
                u.Name.Equals(_selected.GamePath, StringComparison.OrdinalIgnoreCase)),
            SoundView.All => _uses,
            SoundView.Problems => _uses.Where(u => u.IsProblem),
            SoundView.Unused => _unused,
            _ => _gaps
        };
        var all = items.ToArray();
        Items = _filter.Length == 0 ? all : all.Where(i => i.Matches(_filter)).ToArray();
        string count = _filter.Length == 0 ? $"{all.Length:N0}" : $"{Items.Count:N0} of {all.Length:N0}";
        string coverage = _gaps.Length == 0 ? "" : $" {_gaps.Length:N0} inputs or names were not checked.";
        Summary = _view switch
        {
            SoundView.Selected when _selected == null => "Select a loaded sound in Assets to list its uses.",
            SoundView.Selected => $"{_selected.GamePath}\n{_selectedNote}" + (all.Length == 0
                ? $"No known use. Scripts, maps and game code can still play it.{coverage}"
                : $"{count} known uses.{coverage}"),
            SoundView.Unused => $"{count} sounds with no known use. Scripts, maps and game code can still play them, " +
                $"so this does not show that a file is safe to delete.{coverage}",
            SoundView.Unchecked => $"{count} skipped inputs and names that are not literal paths.",
            SoundView.Problems => $"{count} missing or ambiguous uses.{coverage}",
            _ => $"{count} uses in loaded documents.{coverage}"
        };
        Current = null;
        this.RaisePropertyChanged(nameof(Items));
        this.RaisePropertyChanged(nameof(Summary));
    }
}

public sealed partial class AssetBrowserViewModel
{
    public bool CanFindSounds => profile != null;

    internal Task<SoundReferencesViewModel> FindSoundsAsync(CancellationToken token)
    {
        if (profile == null) throw new InvalidOperationException("Open a profile first.");
        var selected = Selected is { IsNew: false, IsRoot: false } row ? row.Member : null;
        return Task.Run(() => SoundReferencesViewModel.Create(profile, _templates, selected, token), token);
    }
}
