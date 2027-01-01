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
    private WeaponCatalog? _weapons;

    internal void UpdateWeaponNotes(WeaponCatalog? weapons = null)
    {
        if (_weapons == null || _targetBlock == null) return;
        _weapons = weapons ?? _weapons;
        var main = Blocks.FirstOrDefault(b => b.Block.HeaderValue.Equals("main", StringComparison.OrdinalIgnoreCase));
        if (main == null) return;
        string name = FindFieldValue("weaponclass") ?? "";
        var attack = _weapons.Preview(name, FindFieldValue("baseweapon") ?? "",
            key => main.Fields.FirstOrDefault(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.Value);
        foreach (var field in main.Fields)
        {
            var value = field.Key switch
            {
                "damage" => attack.Damage,
                "fireTime" => attack.FireTime,
                "energypershot" => attack.Energy,
                "spread" => attack.Spread,
                _ => null
            };
            if (value != null) field.Note = name.Length == 0 ? "" : $"Effective {value.Display}";
        }
    }

    private void RefreshVehicleFields()
    {
        if (_file.Extension != ".veh" || _profile == null) return;
        var tags = _profile.Vehicles.Resolve(FindFieldValue("model") ?? "",
            string.Equals(FindFieldValue("type"), "VH_FIGHTER", StringComparison.OrdinalIgnoreCase));
        foreach (var field in Sections.SelectMany(section => section.Fields))
        {
            field.TagRestriction = tags.Requirement(field.Key, field.Value.Trim())?.Message;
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
                EvaluateVisibility(field.Key);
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
    private void EvaluateVisibility(string? changedKey = null)
    {
        // Per-pass field cache: rebuilt lazily on first cross-scope lookup, so the
        // dozens of relation/condition lookups in one pass walk the form once.
        _fieldsByKey = null;
        if (_template.Format is "wpn" or "npc" or "itm" or "items" &&
            changedKey is null or "weaponclass" or "class" or "playerModel" or "itemname" or "type" or "tag")
        {
            this.RaisePropertyChanged(nameof(ShowCompanion));
            this.RaisePropertyChanged(nameof(CompanionLabel));
        }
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
        UpdateWeaponNotes();
        RefreshTargetSuggestions();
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

        IFormTab? replacement = SelectedTab;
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
        var list = fields.ToList();
        foreach (var field in list)
        {
            field.IsVisible = IsFieldVisible(field, list);
            RefreshFieldRelations(field, list);
        }
    }

    // ---- Connected-field relations (AUD-22) ------------------------------------

    /// <summary>Recomputes the notes of one field from its template relations. The
    /// sibling list is the field's own scope (section, block or block-list instance),
    /// so a relation never reads another instance's switch. Fields without relations
    /// keep whatever note their own editor set.</summary>
    private void RefreshFieldRelations(FieldViewModel field, IReadOnlyList<FieldViewModel> siblings)
    {
        if (field.FieldTemplate.Relations is not { Count: > 0 } relations)
        {
            return;
        }

        var notes = new List<string>();
        string? jumpTo = null;
        foreach (var relation in relations)
        {
            if (relation.FallsBackTo != null)
            {
                if (RankFallbackNote(field, siblings, relation.FallsBackTo) is { } fallback)
                {
                    notes.Add(fallback);
                    jumpTo ??= relation.JumpTo ?? relation.FallsBackTo;
                }

                continue;
            }

            if (RelationMatches(field, siblings, relation))
            {
                notes.Add(relation.Message);
                jumpTo ??= relation.JumpTo;
            }
        }

        field.Note = string.Join(" ", notes);
        field.RelationTarget = jumpTo == null ? null : ResolveRelationTarget(field, siblings, jumpTo);
    }

    private bool RelationMatches(FieldViewModel field, IReadOnlyList<FieldViewModel> siblings,
        FieldRelationTemplate relation) =>
        RelationConditionMatches(field, siblings, relation.When) &&
        (relation.AndWhen == null || RelationConditionMatches(field, siblings, relation.AndWhen));

    private bool RelationConditionMatches(FieldViewModel field, IReadOnlyList<FieldViewModel> siblings,
        FieldRelationCondition condition) =>
        EvaluateCondition(field, siblings, condition.Field, condition.Equal, condition.OneOf,
            condition.Empty, condition.NotEmpty, condition.GreaterThan, condition.EqualsNumber);

    /// <summary>The one condition evaluator shared by VisibleWhen rules and AUD-22
    /// relations: the field's own scope first (so a block-list instance reads its own
    /// fields), then the memoized form-wide lookup, then the document. Every clause
    /// that is set must hold, comparing trimmed tokens.</summary>
    private bool EvaluateCondition(FieldViewModel? self, IReadOnlyList<FieldViewModel>? siblings,
        string? fieldName, string? equal, IReadOnlyList<string>? oneOf, bool empty, bool notEmpty,
        double? greaterThan = null, double? equalsNumber = null)
    {
        string current = string.IsNullOrWhiteSpace(fieldName)
            ? self?.Value ?? string.Empty
            : siblings != null
                ? SiblingValue(siblings, fieldName) ?? string.Empty
                : FindFormField(fieldName)?.Value ?? FindFieldValue(fieldName) ?? string.Empty;
        string trimmed = current.Trim();
        if (empty && trimmed.Length > 0)
        {
            return false;
        }

        if (notEmpty && trimmed.Length == 0)
        {
            return false;
        }

        if (equal != null && !trimmed.Equals(equal.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (oneOf is { Count: > 0 } &&
            oneOf.All(v => !v.Trim().Equals(trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (greaterThan is { } greater &&
            !(TryRelationNumber(trimmed, out double above) && above > greater))
        {
            return false;
        }

        if (equalsNumber is { } equals &&
            !(TryRelationNumber(trimmed, out double number) && number == equals))
        {
            return false;
        }

        return true;
    }

    private static bool TryRelationNumber(string text, out double number) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out number) && double.IsFinite(number);

    private static FieldViewModel? FindSibling(IReadOnlyList<FieldViewModel> siblings, string key) =>
        siblings.FirstOrDefault(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase) ||
                                     f.FieldTemplate.Matches(key));

    private string? SiblingValue(IReadOnlyList<FieldViewModel> siblings, string key) =>
        FindSibling(siblings, key)?.Value ?? FindFormField(key)?.Value ?? FindFieldValue(key);

    private Dictionary<string, FieldViewModel>? _fieldsByKey;

    /// <summary>First form field for a template field name or authored key, resolved
    /// once per visibility pass (see <see cref="EvaluateVisibility"/>). First in tab
    /// order wins, matching <see cref="FindFieldValue"/>.</summary>
    private FieldViewModel? FindFormField(string key)
    {
        _fieldsByKey ??= BuildFieldsByKey();
        return _fieldsByKey.TryGetValue(key, out var field) ? field : null;
    }

    private Dictionary<string, FieldViewModel> BuildFieldsByKey()
    {
        var byKey = new Dictionary<string, FieldViewModel>(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, field) in AllFormFields())
        {
            byKey.TryAdd(field.FieldTemplate.Field, field);
            byKey.TryAdd(field.Key, field);
        }

        return byKey;
    }

    /// <summary>For a per-rank list (AUD-22): names the slots left empty and the base
    /// field value the game uses for them, read live so a base edit updates the note.
    /// Slots beyond the authored list count as missing too.</summary>
    private string? RankFallbackNote(FieldViewModel field, IReadOnlyList<FieldViewModel> siblings, string baseKey)
    {
        int count = field.FieldTemplate.NumberListCount ?? 3;
        string separator = field.FieldTemplate.NumberListSeparator ?? ",";
        string[] parts = separator == " "
            ? field.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            : field.Value.Split(separator);
        var missing = Enumerable.Range(1, count)
            .Where(slot => slot > parts.Length || parts[slot - 1].Trim().Length == 0)
            .ToList();
        if (missing.Count == 0)
        {
            return null;
        }

        string baseLabel = FindSibling(siblings, baseKey)?.Label
            ?? FindFormField(baseKey)?.Label
            ?? baseKey;
        string? baseValue = SiblingValue(siblings, baseKey)?.Trim();
        string slots = missing.Count == 1
            ? $"Rank {missing[0]}"
            : $"Ranks {string.Join(", ", missing.Take(missing.Count - 1))} and {missing[^1]}";
        string verb = missing.Count == 1 ? "is" : "are";
        string pronoun = missing.Count == 1 ? "it uses" : "they use";
        return string.IsNullOrEmpty(baseValue)
            ? $"{slots} {verb} missing: {pronoun} {baseLabel}."
            : $"{slots} {verb} missing: {pronoun} {baseLabel} ({baseValue}).";
    }

    private FieldViewModel? ResolveRelationTarget(FieldViewModel field,
        IReadOnlyList<FieldViewModel> siblings, string key) =>
        FindSibling(siblings, key) ?? FindFormField(key);

    /// <summary>Switches to the tab holding a relation note's target field. The pane
    /// then moves focus to that editor, like a diagnostic jump (EDIT-02).</summary>
    internal bool JumpToRelation(FieldViewModel source)
    {
        if (source.RelationTarget is not { } target)
        {
            return false;
        }

        foreach (var (tab, field) in AllFormFields())
        {
            if (ReferenceEquals(field, target))
            {
                SelectedTab = tab;
                return true;
            }
        }

        return false;
    }

    private IEnumerable<(IFormTab Tab, FieldViewModel Field)> AllFormFields() =>
        AllTabs.SelectMany(tab => tab.TabFields, (tab, field) => (tab, field));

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

    private bool IsFieldVisible(FieldViewModel field, IReadOnlyList<FieldViewModel> siblings)
    {
        if (!IsForActiveGame(field.FieldTemplate))
        {
            return false;
        }

        if (field.FieldTemplate.VisibleWhen is { } visible &&
            !EvaluateCondition(field, siblings, visible.Field, visible.Equal, visible.OneOf,
                visible.Empty, visible.NotEmpty))
        {
            return false;
        }

        if (field.FieldTemplate.VariantGroup != null && !IsVariantSlotVisible(field, siblings))
        {
            return false;
        }

        return true;
    }

    /// <summary>Variant chain rule (M10): slot N of a variant family (model_2 in
    /// group "model") shows only when slot N-1 of the same family is populated;
    /// slot 1 is always visible.</summary>
    private bool IsVariantSlotVisible(FieldViewModel field, IReadOnlyList<FieldViewModel> siblings)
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
        return (SiblingValue(siblings, previousKey) ?? string.Empty).Trim().Length > 0;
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
