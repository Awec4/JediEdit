using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

public sealed partial class EntryFormViewModel
{
    private void RefreshVehicleFields()
    {
        if (_file.Extension != ".veh" || _profile == null) return;
        var tags = _profile.Vehicles.Resolve(FindFieldValue("model") ?? "",
            string.Equals(FindFieldValue("type"), "VH_FIGHTER", StringComparison.OrdinalIgnoreCase));
        foreach (var field in Sections.SelectMany(section => section.Fields))
        {
            field.TagRestriction = tags.Requirement(field.Key, field.Value.Trim());
            field.CanEdit = tags.Requirement(field.Key, "") == null;
            if (field.Key.Equals("model", StringComparison.OrdinalIgnoreCase) || VehicleTags.IsWeaponSlot(field.Key, out _))
            {
                string note = tags.FieldNote(field.Key) ?? "";
                if (field.Note != note) field.Note = note;
            }
        }
    }

    // ---- Conditional visibility (M10) -----------------------------------------

    private void HookField(FieldViewModel field, ObservableCollection<FieldViewModel>? siblings = null)
    {
        field.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FieldViewModel.Value))
            {
                if (siblings != null && field.FieldTemplate is { Type: "directive", PerOccurrence: true }
                    && !string.IsNullOrWhiteSpace(field.Value))
                {
                    var matching = siblings.Where(f => f.FieldTemplate == field.FieldTemplate).ToList();
                    if (matching.LastOrDefault() == field)
                    {
                        var next = new TextFieldViewModel(field.FieldTemplate, "", field.IsTopLevel, _changed);
                        next.BindOccurrence(null, matching.Count + 1);
                        HookField(next, siblings);
                        siblings.Insert(siblings.IndexOf(field) + 1, next);
                    }
                }
                EvaluateVisibility();
                if (_file.Extension == ".veh") RefreshVehicleFields();
            }
            else if (e.PropertyName == nameof(FieldViewModel.IsDirty))
            {
                // The first edit raises Value before the field counts as dirty.
                RefreshResourceRates();
            }
        };
    }

    /// <summary>Re-evaluates every field's visibility rule. Hidden fields keep
    /// their pending edits and their document values; nothing is committed.</summary>
    private void EvaluateVisibility()
    {
        foreach (var tab in AllTabs)
        {
            switch (tab)
            {
                case FormSectionViewModel section:
                    EvaluateFields(section.Fields);
                    break;

                case FormBlockViewModel block:
                    EvaluateFields(block.AllFields);
                    foreach (var list in block.BlockLists)
                    {
                        EvaluateBlockListVisibility(list);
                    }

                    break;

                case FormBlockListViewModel blockList:
                    EvaluateBlockListVisibility(blockList);
                    break;
            }
        }

        RefreshResourceRates();
        RefreshVisibleTabs();
    }

    /// <summary>Rebuilds <see cref="VisibleTabs"/> after a visibility pass: a
    /// section tab whose fields are all hidden (and which links no related
    /// files) drops out of the strip and returns when a field shows again.
    /// When the selected tab disappears, selection moves to the next visible
    /// tab, or the previous one, or nothing when no tab remains.</summary>
    private void RefreshVisibleTabs()
    {
        var desired = AllTabs
            .Where(tab => tab is not FormSectionViewModel section || section.HasVisibleContent)
            .ToList();

        object? replacement = SelectedTab;
        if (SelectedTab != null && !desired.Contains(SelectedTab))
        {
            replacement = null;
            int index = AllTabs.IndexOf(SelectedTab);
            if (index >= 0)
            {
                replacement = AllTabs.Skip(index + 1).FirstOrDefault(desired.Contains)
                    ?? AllTabs.Take(index).LastOrDefault(desired.Contains);
            }

            replacement ??= desired.FirstOrDefault();
        }

        for (int i = VisibleTabs.Count - 1; i >= 0; i--)
        {
            if (!desired.Contains(VisibleTabs[i]))
            {
                VisibleTabs.RemoveAt(i);
            }
        }

        for (int i = 0; i < desired.Count; i++)
        {
            if (VisibleTabs.Contains(desired[i]))
            {
                continue;
            }

            int insertAt = VisibleTabs.Count;
            for (int j = 0; j < VisibleTabs.Count; j++)
            {
                if (desired.IndexOf(VisibleTabs[j]) > i)
                {
                    insertAt = j;
                    break;
                }
            }

            VisibleTabs.Insert(insertAt, desired[i]);
        }

        if (!VisibleTabs.SequenceEqual(desired))
        {
            VisibleTabs.Clear();
            foreach (var tab in desired)
            {
                VisibleTabs.Add(tab);
            }
        }

        if (!ReferenceEquals(replacement, SelectedTab))
        {
            SelectedTab = replacement;
        }
    }

    private void EvaluateFields(IEnumerable<FieldViewModel> fields)
    {
        foreach (var field in fields)
        {
            field.IsVisible = IsFieldVisible(field);
        }
    }

    private void EvaluateBlockListVisibility(FormBlockListViewModel blockList)
    {
        foreach (var instance in blockList.Instances)
        {
            EvaluateFields(instance.Fields);
            foreach (var child in instance.BlockLists)
            {
                EvaluateBlockListVisibility(child);
            }
        }
    }

    /// <summary>Shows the regeneration rates under the .mbch resource field, including unsaved edits.</summary>
    private void RefreshResourceRates()
    {
        var fields = Sections.SelectMany(s => s.Fields).ToList();
        var resource = fields.FirstOrDefault(f => f.FieldTemplate.EnumRef == "resources");
        if (resource == null)
        {
            return;
        }

        var pending = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields.Where(f => f.IsDirty))
        {
            pending[field.Key] = field.Value;
        }

        var result = ResourceRegeneration.Calculate(_file.Document, _enums, pendingValues: pending);
        resource.Note = ResourceRegeneration.Describe(
            result, _enums, FindFieldValue("isCustomBuild")?.Trim() == "1");
        resource.NoteHelp = "Assumes the default server rate (sv_fps 40). Leaves out temporary effects such as " +
            "poison, being airborne, an active jetpack or cloak, and Rage gained from damage.";
    }

    private bool IsForActiveGame(FieldTemplate template) =>
        template.IsForGame(_profile?.Kind.TemplateId());

    private bool IsFieldVisible(FieldViewModel field)
    {
        if (!IsForActiveGame(field.FieldTemplate))
        {
            return false;
        }

        if (field.FieldTemplate.VisibleWhen != null && !IsConditionMet(field.FieldTemplate.VisibleWhen))
        {
            return false;
        }

        if (field.FieldTemplate.VariantGroup != null && !IsVariantSlotVisible(field))
        {
            return false;
        }

        return true;
    }

    private bool IsConditionMet(FieldVisibilityCondition condition)
    {
        string current = FindFieldValue(condition.Field) ?? string.Empty;
        if (condition.NotEmpty && current.Trim().Length == 0)
        {
            return false;
        }

        if (condition.Empty && current.Trim().Length > 0)
        {
            return false;
        }

        if (condition.Equal != null &&
            !current.Equals(condition.Equal, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (condition.OneOf is { Count: > 0 } &&
            condition.OneOf.All(v => !v.Equals(current, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return true;
    }

    /// <summary>Variant chain rule (M10): slot N of a variant family (model_2 in
    /// group "model") shows only when slot N-1 of the same family is populated;
    /// slot 1 is always visible.</summary>
    private bool IsVariantSlotVisible(FieldViewModel field)
    {
        string group = field.FieldTemplate.VariantGroup!;
        var match = System.Text.RegularExpressions.Regex.Match(
            field.Key, @"^(?<family>.+)_(?<slot>\d+)$");
        if (!match.Success)
        {
            return true; // unnumbered member of the family: always visible
        }

        if (!match.Groups["family"].Value.Equals(group, StringComparison.OrdinalIgnoreCase))
        {
            return true; // group ids may differ from the field family; no chaining
        }

        int slot = int.Parse(match.Groups["slot"].Value, System.Globalization.CultureInfo.InvariantCulture);
        if (slot <= 1)
        {
            return true;
        }

        string previousKey = $"{match.Groups["family"].Value}_{slot - 1}";
        return (FindFieldValue(previousKey) ?? string.Empty).Trim().Length > 0;
    }

    private List<FaToken>? HeaderScope(FaDocument document)
    {
        if (_template.IsBlockEntries)
        {
            return _targetBlock?.Children;
        }

        return _template.IsTopLevel
            ? document.Tokens
            : document.FindBlock(_template.HeaderBlock!)?.Children;
    }

    /// <summary>Looks up another field's current value: live editor values first
    /// (so the rule follows unsaved edits), then the document.</summary>
    private string? FindFieldValue(string fieldKey)
    {
        foreach (var tab in AllTabs)
        {
            switch (tab)
            {
                case FormSectionViewModel section:
                {
                    var field = section.Fields.FirstOrDefault(f =>
                        f.Key.Equals(fieldKey, StringComparison.OrdinalIgnoreCase));
                    if (field != null)
                    {
                        return field.Value;
                    }

                    break;
                }

                case FormBlockViewModel block:
                {
                    var field = block.Fields.FirstOrDefault(f =>
                        f.Key.Equals(fieldKey, StringComparison.OrdinalIgnoreCase));
                    if (field != null)
                    {
                        return field.Value;
                    }

                    break;
                }

                case FormBlockListViewModel blockList:
                {
                    foreach (var instance in blockList.Instances)
                    {
                        var field = instance.Fields.FirstOrDefault(f =>
                            f.Key.Equals(fieldKey, StringComparison.OrdinalIgnoreCase));
                        if (field != null)
                        {
                            return field.Value;
                        }
                    }

                    break;
                }
            }
        }

        List<FaToken>? scope = HeaderScope(_file.Document);
        return scope == null ? null : FaDocument.FindEffective(scope, fieldKey, _template.LastValueWins)?.Value;
    }
}
