using System;
using System.Collections.Generic;
using System.Linq;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed class ActiveFilter(string label, Action remove)
{
    public string Label => label;
    public string RemoveLabel => $"Remove {label}";
    public void Remove() => remove();
}

public sealed class GridValueFilter(string label, Func<IEnumerable<string>> values, Action changed) : ViewModelBase
{
    public string Label => label;
    public string SearchLabel => $"Search {label.ToLowerInvariant()}";
    private string _search = "";
    public string Search
    {
        get => _search;
        set
        {
            if (_search == value) return;
            this.RaiseAndSetIfChanged(ref _search, value);
            this.RaisePropertyChanged(nameof(Options));
        }
    }

    public IEnumerable<string> Options => values()
        .Where(v => !string.IsNullOrWhiteSpace(v) && v.Contains(Search, StringComparison.OrdinalIgnoreCase))
        .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);

    private string? _selected;
    public string? Selected
    {
        get => _selected;
        set
        {
            // Filtering the list can clear its visual selection without removing the filter.
            if (value == null || value.Equals(_selected, StringComparison.OrdinalIgnoreCase)) return;
            this.RaiseAndSetIfChanged(ref _selected, value);
            changed();
        }
    }

    internal bool Matches(string value) => _selected == null || _selected.Equals(value, StringComparison.OrdinalIgnoreCase);

    public void Remove()
    {
        Reset();
        changed();
    }

    internal void Reset()
    {
        Search = "";
        this.RaiseAndSetIfChanged(ref _selected, null, nameof(Selected));
    }

    internal void Reload()
    {
        Search = "";
        if (_selected != null && !values().Any(Matches)) Reset();
        this.RaisePropertyChanged(nameof(Options));
    }
}
