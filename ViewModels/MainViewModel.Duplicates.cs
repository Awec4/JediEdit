using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Game;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed record DuplicateItem(EntryRowViewModel Row, string Relationship)
{
    public string Location => Describe(Row.Entry);
    public string Name => Row.Entry.DisplayName;
    public string Status => Row.DuplicateDisplay;
    public bool Modified => Row.IsModified;

    public static string Describe(GameEntry entry)
    {
        string source = entry.File.SourceLocation;
        return entry.BlockIndex < 0 ? source : $"{source} · block {entry.BlockIndex + 1}";
    }
}

public sealed partial class MainViewModel
{
    public bool ShowDuplicatesTab => SelectedRow?.HasDuplicates == true;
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
        if (!DuplicatesActive || SelectedRow is not { HasDuplicates: true } selected)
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
        DuplicateItems = ordered;

        string Relationship(EntryRowViewModel row) =>
            row.Entry.File.IsUnavailable || anchor.File.IsUnavailable ||
            row.Entry.File.IsUnloadedBinary || anchor.File.IsUnloadedBinary ? "Contents not loaded" :
            row.Entry.ContentKey == anchor.ContentKey ? "Identical contents" : "Different contents";
    }
}
