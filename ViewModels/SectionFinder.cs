using System;
using System.Collections.Generic;
using System.Linq;

namespace JediEdit.ViewModels;

public interface IFormTab
{
    string Title { get; }
    IEnumerable<FieldViewModel> TabFields => [];
}

public sealed record SectionMatch(IFormTab Tab, FieldViewModel? Field, string Details, bool Available)
{
    public string Title => Field == null ? Tab.Title : $"{Field.AccessibleName} ({Field.Key})";
    public string AccessibleName => $"{Title}. {Details}";
}

public sealed partial class EntryFormViewModel
{
    internal IEnumerable<SectionMatch> FindSections(string? query)
    {
        string term = query?.Trim() ?? "";
        bool Matches(string text) => text.Contains(term, StringComparison.OrdinalIgnoreCase);

        foreach (var tab in AllTabs)
        {
            var fields = tab.TabFields.ToArray();
            bool available = VisibleTabs.Contains(tab);
            if (Matches(tab.Title))
            {
                string counts = $"{fields.Count(f => f.IsEdited)} edited, {fields.Count(f => f.HasError)} invalid, " +
                    $"{fields.Count(f => !f.IsVisible)} hidden";
                yield return new(tab, null, available ? counts : $"Unavailable - all fields hidden. {counts}", available);
            }

            if (term.Length == 0) continue;
            foreach (var field in fields.Where(f => Matches(f.Label) || Matches(f.Key)))
            {
                bool visible = available && field.IsVisible;
                yield return new(tab, field, visible ? tab.Title : $"{tab.Title} - unavailable, field hidden", visible);
            }
        }
    }
}
