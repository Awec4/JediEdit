using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Services;

namespace JediEdit.ViewModels;

internal sealed record PresetTarget(string Name, int Occurrence, IFormTab Tab, IReadOnlyList<FieldViewModel> Fields);

public sealed record PresetChange(PresetGroup Group, PresetValue Pair, FieldViewModel? Field, string? Reason)
{
    public string? OldValue { get; } = Field?.Value;
    public bool Changes => Reason == null && OldValue != Pair.Value;
    public string Description => $"{Group.Destination} / {Pair.Field}   " + (Reason != null ? $"skipped ({Reason})" :
        Field == null ? Pair.Value : Changes ? $"{OldValue} → {Pair.Value}" : $"{Pair.Value} (unchanged)");
}

public sealed partial class EntryFormViewModel
{
    internal FormatTemplate PresetTemplate => _template;

    internal IEnumerable<PresetTarget> PresetTargets()
    {
        foreach (var section in Sections)
            yield return new(section.Title, 0, section, section.Fields);

        foreach (var list in BlockLists.Where(l => l.BlockName is "WeaponInfo" or "ForceInfo"))
        {
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var instance in list.Instances)
            {
                string name = instance.Block.Key;
                counts[name] = counts.GetValueOrDefault(name) + 1;
                yield return new(name, counts[name], list, instance.Fields);
            }
        }
    }

    internal List<PresetChange> PreviewPreset(FormPreset preset)
    {
        var targets = PresetTargets().ToList();
        var changes = new List<PresetChange>();
        foreach (var group in preset.Groups)
        {
            var scope = targets.FirstOrDefault(s => s.Occurrence == group.BlockOccurrence &&
                s.Name.Equals(group.Scope, StringComparison.OrdinalIgnoreCase));
            foreach (var pair in group.Fields)
            {
                var field = scope?.Fields.FirstOrDefault(f =>
                    f.FieldTemplate.Field.Equals(pair.Field, StringComparison.OrdinalIgnoreCase));
                string? reason = preset.Template != _template.Format ? "different template" :
                    scope == null ? $"missing {group.Destination}" :
                    field == null || !PresetDraft.Supports(field.FieldTemplate) ? "unavailable in this template" :
                    !IsForActiveGame(field.FieldTemplate) ? "unavailable in this game" :
                    !field.IsVisible ? "hidden" : !field.CanEdit ? "read-only" :
                    pair.Value.Contains('"') ? "invalid double quote" : null;
                changes.Add(new(group, pair, field, reason));
            }
        }
        return changes;
    }

    internal string? ApplyPreset(FormPreset preset)
    {
        if (HasRejectedValue) return "Correct the rejected edit before applying a preset.";
        var changes = PreviewPreset(preset).Where(c => c.Changes).ToList();
        if (changes.Count == 0) return "No fields to change.";
        var tab = AllTabs.First(t => t.TabFields.Contains(changes[0].Field!));
        foreach (var change in changes) change.Field!.Value = change.Pair.Value;
        Commit();
        string? error = HasRejectedValue ? Error : null;
        RebuildFromDocument();
        SelectedTab = VisibleTabs.FirstOrDefault(t => t.Title == tab.Title) ?? SelectedTab;
        return error;
    }
}
