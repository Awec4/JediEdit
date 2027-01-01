using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed record DuplicateItem(EntryRowViewModel Row, string Relationship)
{
    public string Location => Describe(Row.Entry);
    public string Name => Row.Entry.DisplayName;
    public string Status => Row.DuplicateDisplay;
    public string Reason { get; init; } = "";
    public bool Modified => Row.IsModified;

    public static string Describe(GameEntry entry)
    {
        var file = entry.File;
        string source = file.SourceLocation;
        if (file.ArchiveIndex is int index) source += $" · #{index + 1}";
        if (file.LoosePath != null) source += $" → {file.EntryPath}";
        return entry.BlockIndex < 0 ? source : $"{source} · block {entry.BlockIndex + 1}";
    }
}

public sealed partial class MainViewModel
{
    public bool ShowDuplicatesTab => SelectedRow is { } row && (row.HasDuplicates || RendererAlternative(row.Entry));
    private static bool RendererAlternative(GameEntry entry) =>
        entry.RendererNotes.Any(n => SameMaterial(entry, n.Related));

    // Renderer diagnostics also point to unrelated definitions omitted by a whole-file replacement.
    private static bool SameMaterial(GameEntry entry, GameEntry? other) =>
        entry.BlockPath != null && other?.BlockPath != null && other.File != entry.File &&
        string.Equals(ShaderResolver.Normalize(entry.BlockPath), ShaderResolver.Normalize(other.BlockPath),
            System.StringComparison.OrdinalIgnoreCase);
    private EntryRowViewModel? _winner;
    public bool HasWinner => _winner != null;
    public string WinnerDetails => _winner == null ? "" : $"Winner: {DuplicateItem.Describe(_winner.Entry)}";
    public string SelectedPriority => SelectedRow == null ? "" : string.Join(" · ",
        new[] { SelectedRow.DuplicateDisplay, Reason(SelectedRow.Entry) }.Where(s => s.Length > 0));

    public async Task GoToWinnerAsync()
    {
        if (_winner != null) await OpenEntryAsync(_winner);
    }

    private string Reason(GameEntry entry)
    {
        if (!entry.File.IsMaterialFile || entry.BlockPath == null || _activeProfile == null)
            return entry.PriorityReason;
        string Describe(GameRenderer renderer) => _activeProfile.Shaders.Resolve(entry.BlockPath, renderer) is { } winner
            ? DuplicateItem.Describe(winner) : "no definition";
        return string.Join("\n", new[] { entry.PriorityReason,
            $"First loaded definition · Classic/Vulkan: {Describe(GameRenderer.Classic)}",
            $"Rend2: {Describe(GameRenderer.Rend2)}" }
            .Concat(entry.RendererNotes.Select(n => n.Message)).Where(s => s.Length > 0));
    }
    public string SelectedLocation => SelectedRow == null ? string.Empty : DuplicateItem.Describe(SelectedRow.Entry);

    private bool _duplicatesActive;
    public bool DuplicatesActive
    {
        get => _duplicatesActive;
        set
        {
            if (_duplicatesActive == value) return;
            this.RaiseAndSetIfChanged(ref _duplicatesActive, value);
            RefreshDuplicateDetails();
        }
    }

    private IReadOnlyList<DuplicateItem> _duplicateItems = [];
    public IReadOnlyList<DuplicateItem> DuplicateItems
    {
        get => _duplicateItems;
        private set => this.RaiseAndSetIfChanged(ref _duplicateItems, value);
    }

    private void RefreshDuplicateDetails()
    {
        this.RaisePropertyChanged(nameof(ShowDuplicatesTab));
        this.RaisePropertyChanged(nameof(SelectedLocation));
        _winner = null;
        if (DuplicatesActive && ShowDuplicatesTab && SelectedRow is { } current)
        {
            var entry = current.Entry;
            if (entry.File.IsMaterialFile && entry.BlockPath != null)
            {
                var target = _activeProfile?.Shaders.Resolve(entry.BlockPath,
                    entry.Extension == ".mtr" ? GameRenderer.Rend2 : GameRenderer.Classic);
                _winner = _allRows.FirstOrDefault(r => r.Entry == target);
            }
            if (_winner == null && entry.PathWinner is { } file)
                _winner = _allRows.Where(r => r.Entry.File == file)
                    .OrderByDescending(r => string.Equals(r.Entry.BlockPath, entry.BlockPath, System.StringComparison.OrdinalIgnoreCase))
                    .ThenByDescending(r => r.Entry.BlockIndex == entry.BlockIndex).FirstOrDefault();
        }
        this.RaisePropertyChanged(nameof(HasWinner));
        this.RaisePropertyChanged(nameof(WinnerDetails));
        this.RaisePropertyChanged(nameof(SelectedPriority));
        if (!DuplicatesActive || !ShowDuplicatesTab || SelectedRow is not { } selected)
        {
            DuplicateItems = [];
            return;
        }

        var anchor = selected.Entry;
        // A block-based file may have hundreds of rows. Prefer its matching
        // definition, keeping separate definitions of the same material distinct.
        var related = _allRows.Where(r => r != selected && anchor.IsRelatedTo(r.Entry));
        var items = new List<DuplicateItem>();
        foreach (var file in related.GroupBy(r => r.Entry.File))
        {
            var definitions = file.Where(r => anchor.DefinesSameMaterial(r.Entry)).ToList();
            if (definitions.Count > 0)
            {
                foreach (var definition in definitions)
                    items.Add(new DuplicateItem(definition, file.Key == anchor.File
                        ? "Another definition in this file" : Relationship(definition)));
                continue;
            }
            if (file.Key == anchor.File) continue;
            var row = file.FirstOrDefault(r => r.Entry.BlockPath == anchor.BlockPath &&
                r.Entry.BlockIndex == anchor.BlockIndex)
                ?? file.FirstOrDefault(r => string.Equals(r.Entry.BlockPath, anchor.BlockPath,
                    System.StringComparison.OrdinalIgnoreCase))
                ?? file.First();
            items.Add(new DuplicateItem(row, Relationship(row)));
        }
        var ordered = items.OrderByDescending(i => i.Row.IsWinner)
            .ThenByDescending(i => i.Row.Entry.ContentKey == anchor.ContentKey).ToList();
        if (selected.Similarities.Count > 0)
        {
            var rows = _allRows.ToDictionary(r => r.Entry);
            foreach (var match in selected.Similarities)
            {
                var row = rows[match.Entry];
                int existing = ordered.FindIndex(i => i.Row == row);
                if (existing < 0) ordered.Add(new(row, match.Reason));
                else ordered[existing] = new(row, $"{ordered[existing].Relationship} · {match.Reason}");
            }
        }
        foreach (var note in anchor.RendererNotes)
            if (SameMaterial(anchor, note.Related) && _allRows.FirstOrDefault(r => r.Entry == note.Related) is { } other &&
                other != selected && ordered.All(i => i.Row != other))
                ordered.Add(new(other, "Renderer alternative"));
        DuplicateItems = ordered.OrderByDescending(i => i.Row == _winner)
            .Select(item => item with { Reason = Reason(item.Row.Entry) }).ToArray();

        string Relationship(EntryRowViewModel row) =>
            row.Entry.File.IsUnavailable || anchor.File.IsUnavailable ||
            row.Entry.File.IsUnloadedBinary || anchor.File.IsUnloadedBinary ? "Contents not loaded" :
            row.Entry.ContentKey == anchor.ContentKey ? "Identical contents" : "Different contents";
    }
}
