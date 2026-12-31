using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;

namespace JediEdit.Services;

public sealed record PresetValue(string Field, string Value);

public sealed record PresetGroup(string Scope, int BlockOccurrence, IReadOnlyList<PresetValue> Fields)
{
    [JsonIgnore]
    public string Destination => BlockOccurrence == 0 ? Scope : $"{Scope} (#{BlockOccurrence})";

    [JsonIgnore]
    public string Section => BlockOccurrence == 0 ? Scope : Scope.TrimEnd("0123456789".ToCharArray());
}

public sealed record FormPreset(string Name, string Template, IReadOnlyList<PresetGroup> Groups, string Category = "")
{
    public override string ToString() => $"{Name} — {Template} / {string.Join(", ", Groups.Select(g => g.Destination))}";

    public bool Matches(string? category, string? section, string? search) =>
        (category == null || Category.Equals(category, StringComparison.OrdinalIgnoreCase)) &&
        (section == null || Groups.Any(g => g.Section.Equals(section, StringComparison.OrdinalIgnoreCase))) &&
        (string.IsNullOrWhiteSpace(search) || Name.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase));
}

public sealed class PresetStore
{
    // The original single-section format stored the first group at the top level.
    private sealed record StoredPreset(string Name, string Template, string? Category, List<PresetGroup>? Groups,
        string? Scope, int BlockOccurrence, List<PresetValue>? Fields);

    private readonly string? _path;
    public IReadOnlyList<FormPreset> Items { get; private set; } = [];
    public string? Problem { get; }

    public PresetStore(string? path)
    {
        _path = path;
        if (path == null) return;
        var items = new List<FormPreset>();
        JsonStore.Load<List<StoredPreset>>(path, out var problem, presets =>
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var preset in presets)
            {
                if (preset == null || string.IsNullOrWhiteSpace(preset.Name) || !names.Add(preset.Name) ||
                    string.IsNullOrWhiteSpace(preset.Template))
                    throw new InvalidDataException("Invalid or duplicate form preset.");
                var groups = preset.Groups ?? [new PresetGroup(preset.Scope ?? "", preset.BlockOccurrence, preset.Fields ?? [])];
                if (groups.Count == 0 || groups.Any(g => g == null || string.IsNullOrWhiteSpace(g.Scope) ||
                    g.BlockOccurrence < 0 || g.Fields is not { Count: > 0 } ||
                    g.Fields.Any(f => f == null || string.IsNullOrWhiteSpace(f.Field) || f.Value == null)))
                    throw new InvalidDataException("Invalid preset section.");
                items.Add(new(preset.Name, preset.Template, groups, preset.Category?.Trim() ?? ""));
            }
        });
        if (problem == null) Items = items;
        Problem = problem;
    }

    public string? Save(FormPreset preset)
    {
        if (preset.Groups.Count == 0 || preset.Groups.Any(g => g.Fields.Count == 0)) return "Select at least one field.";
        if (preset.Groups.SelectMany(g => g.Fields).Any(f => f.Value.Contains('"')))
            return "Values cannot contain double quotes.";
        return Update(null, preset with { Name = preset.Name.Trim(), Category = preset.Category.Trim() });
    }

    public string? Rename(FormPreset preset, string name, string? category = null) =>
        Update(preset, preset with { Name = name.Trim(), Category = category?.Trim() ?? preset.Category });
    public string? Delete(FormPreset preset) => Update(preset, null);

    private string? Update(FormPreset? original, FormPreset? replacement)
    {
        var next = Items.ToList();
        int index = original == null ? next.Count : next.IndexOf(original);
        if (index < 0) return "This preset no longer exists.";
        if (original != null) next.RemoveAt(index);
        if (replacement != null)
        {
            if (replacement.Name.Length == 0) return "Enter a preset name.";
            if (next.Any(p => p.Name.Equals(replacement.Name, StringComparison.OrdinalIgnoreCase)))
                return "A preset already has that name.";
            next.Insert(index, replacement);
        }

        if (_path != null && !JsonStore.Save(_path, next)) return "Could not save presets to " + _path;
        Items = next;
        return null;
    }
}
