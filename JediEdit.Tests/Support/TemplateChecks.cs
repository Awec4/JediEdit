using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.Tests;

/// <summary>AUD-23: strictness checks over the shipped templates, run only in tests.
/// Production loading keeps ignoring unknown properties, so user overlay files
/// (TPL-01) are never rejected for a typo the app itself tolerates.</summary>
internal static class TemplateChecks
{
    private static HashSet<string> AllowedNames(Type type, params string[] extra)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0)
                continue;
            // Unconditional JsonIgnore also blocks reading; a WhenWriting condition
            // (FieldVisibilityCondition.Empty) still binds, so it stays allowed.
            if (property.GetCustomAttribute<JsonIgnoreAttribute>()?.Condition == JsonIgnoreCondition.Always)
                continue;
            names.Add(property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? property.Name);
        }

        names.UnionWith(extra);
        return names;
    }

    private static readonly HashSet<string> FormatNames = AllowedNames(typeof(FormatTemplate));
    private static readonly HashSet<string> HeaderNames = AllowedNames(typeof(TemplateHeaderRef));
    private static readonly HashSet<string> FieldNames = AllowedNames(typeof(FieldTemplate), "SectionPart", "FieldsRef", "Repeat");
    private static readonly HashSet<string> ConditionNames = AllowedNames(typeof(FieldVisibilityCondition), "OneOfRange");
    private static readonly HashSet<string> RelationNames = AllowedNames(typeof(FieldRelationTemplate));
    private static readonly HashSet<string> RelationConditionNames = AllowedNames(typeof(FieldRelationCondition));
    private static readonly HashSet<string> RangeNames = new(StringComparer.OrdinalIgnoreCase) { "From", "To" };
    private static readonly HashSet<string> GridNames = AllowedNames(typeof(TemplateGrid));
    private static readonly HashSet<string> GridColumnNames = AllowedNames(typeof(GridColumnTemplate));
    private static readonly HashSet<string> SectionNames = AllowedNames(typeof(TemplateSection), "FieldsRef", "Parameters");
    private static readonly HashSet<string> ComputedNames = AllowedNames(typeof(ComputedFieldTemplate));
    private static readonly HashSet<string> DynamicFieldNames = AllowedNames(typeof(DynamicFieldTemplate));
    private static readonly HashSet<string> EnumNames = AllowedNames(typeof(EnumData));
    private static readonly HashSet<string> EnumValueNames = AllowedNames(typeof(EnumValue));
    // EnumComposer.Entry binds the EnumValue inputs plus its authoring shortcuts.
    private static readonly HashSet<string> EnumEntryNames = AllowedNames(typeof(EnumValue),
        "ValuesRef", "DescribedBy", "LevelEffects", "SpecialBinding", "DefaultSpecials",
        "DefaultMeleeSpecials", "DefaultResource", "Regeneration");
    private static readonly HashSet<string> LevelNames = AllowedNames(typeof(EnumLevelDoc));
    private static readonly HashSet<string> SpecialBindingNames = AllowedNames(typeof(SpecialBinding));
    private static readonly HashSet<string> SpecialBindingExceptionNames = AllowedNames(typeof(SpecialBindingException));
    private static readonly HashSet<string> RegenNames = AllowedNames(typeof(ResourceRegen));
    private static readonly HashSet<string> RegenRateNames = AllowedNames(typeof(RegenRate));

    /// <summary>Every property in the raw shipped JSON that the loaders do not bind.</summary>
    public static IReadOnlyList<string> UnknownProperties(string templatesRoot)
    {
        var problems = new List<string>();
        foreach (string path in Directory.EnumerateFiles(templatesRoot, "*.json", SearchOption.AllDirectories)
                     .Order(StringComparer.Ordinal))
        {
            string relative = Path.GetRelativePath(templatesRoot, path).Replace('\\', '/');
            if (JsonNode.Parse(File.ReadAllText(path)) is not JsonObject root)
            {
                problems.Add($"{relative}: expected a JSON object");
                continue;
            }

            string[] parts = relative.Split('/');
            switch (parts[0])
            {
                case "asset-categories":
                    // The category loader also rejects unknown properties in nested rules.
                    CheckObject(root, relative, AllowedNames(parts.Length == 2 ? typeof(CategoryFile) : typeof(SharedRules)), problems);
                    break;
                case "formats":
                    CheckFormat(root, relative, problems);
                    break;
                case "sections":
                    CheckFragment(root, relative, problems, groupsAreFields: true);
                    break;
                case "blocks":
                    CheckObject(root, relative, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Fields" }, problems);
                    CheckFieldArray(root["Fields"], $"{relative}:Fields", problems);
                    break;
                case "enums":
                    CheckEnumDefinition(root, relative, problems);
                    break;
                case "enum-values":
                    CheckFragment(root, relative, problems, groupsAreFields: false);
                    break;
                default:
                    problems.Add($"{relative}: unexpected template directory");
                    break;
            }
        }

        return problems;
    }

    private static void CheckObject(JsonObject obj, string where, IReadOnlySet<string> allowed, List<string> problems)
    {
        foreach (var (key, _) in obj)
        {
            if (!allowed.Contains(key))
                problems.Add($"{where}: unknown property '{key}'");
        }
    }

    private static JsonObject? ChildObject(JsonObject obj, string key) =>
        obj[key] as JsonObject;

    private static void CheckFormat(JsonObject obj, string where, List<string> problems)
    {
        CheckObject(obj, where, FormatNames, problems);
        if (ChildObject(obj, "Header") is { } header)
            CheckObject(header, $"{where}:Header", HeaderNames, problems);
        CheckFieldArray(obj["Fields"], $"{where}:Fields", problems);
        if (obj["Sections"] is JsonArray sections)
        {
            for (int i = 0; i < sections.Count; i++)
            {
                if (sections[i] is not JsonObject section)
                    continue;
                string at = $"{where}:Sections[{i}]";
                CheckObject(section, at, SectionNames, problems);
                // Parameters keys are author-chosen names, checked by the composer.
            }
        }

        if (ChildObject(obj, "Grid") is { } grid)
        {
            CheckObject(grid, $"{where}:Grid", GridNames, problems);
            if (grid["Columns"] is JsonArray columns)
            {
                for (int i = 0; i < columns.Count; i++)
                {
                    if (columns[i] is JsonObject column)
                        CheckObject(column, $"{where}:Grid:Columns[{i}]", GridColumnNames, problems);
                }
            }
        }

        if (obj["Computed"] is JsonArray computed)
        {
            for (int i = 0; i < computed.Count; i++)
            {
                if (computed[i] is JsonObject item)
                    CheckObject(item, $"{where}:Computed[{i}]", ComputedNames, problems);
            }
        }

        if (obj["DynamicFields"] is JsonArray dynamics)
        {
            for (int i = 0; i < dynamics.Count; i++)
            {
                if (dynamics[i] is not JsonObject dynamic)
                    continue;
                string at = $"{where}:DynamicFields[{i}]";
                CheckObject(dynamic, at, DynamicFieldNames, problems);
                if (ChildObject(dynamic, "Field") is { } field)
                    CheckField(field, $"{at}:Field", problems);
            }
        }
    }

    private static void CheckFragment(JsonObject obj, string where, List<string> problems, bool groupsAreFields)
    {
        CheckObject(obj, where,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Fields", "Groups", "Values", "Incomplete" }, problems);
        if (groupsAreFields)
        {
            CheckFieldArray(obj["Fields"], $"{where}:Fields", problems);
        }
        else if (obj["Values"] is JsonArray values)
        {
            CheckEnumEntries(values, $"{where}:Values", problems);
        }

        if (obj["Groups"] is JsonObject groups)
        {
            foreach (var (name, group) in groups)
            {
                if (groupsAreFields)
                    CheckFieldArray(group, $"{where}:Groups.{name}", problems);
                else if (group is JsonArray entries)
                    CheckEnumEntries(entries, $"{where}:Groups.{name}", problems);
            }
        }
    }

    private static void CheckFieldArray(JsonNode? node, string where, List<string> problems)
    {
        if (node is not JsonArray fields)
            return;
        for (int i = 0; i < fields.Count; i++)
        {
            if (fields[i] is JsonObject field)
                CheckField(field, $"{where}[{i}]", problems);
        }
    }

    private static void CheckField(JsonObject obj, string where, List<string> problems)
    {
        CheckObject(obj, where, FieldNames, problems);
        if (ChildObject(obj, "Repeat") is { } repeat)
            CheckObject(repeat, $"{where}:Repeat", RangeNames, problems);
        foreach (string key in new[] { "VisibleWhen", "RequiredWhen", "OptionalWhen", "UniqueIgnoreWhen" })
        {
            if (ChildObject(obj, key) is { } condition)
                CheckCondition(condition, $"{where}:{key}", problems);
        }

        if (obj["Relations"] is JsonArray relations)
        {
            for (int i = 0; i < relations.Count; i++)
            {
                if (relations[i] is not JsonObject relation)
                    continue;
                string at = $"{where}:Relations[{i}]";
                CheckObject(relation, at, RelationNames, problems);
                foreach (string key in new[] { "When", "AndWhen" })
                {
                    if (ChildObject(relation, key) is { } condition)
                        CheckObject(condition, $"{at}:{key}", RelationConditionNames, problems);
                }
            }
        }

        CheckFieldArray(obj["Fields"], $"{where}:Fields", problems);
        if (obj["StandaloneValues"] is JsonArray standalone)
        {
            for (int i = 0; i < standalone.Count; i++)
            {
                if (standalone[i] is JsonObject value)
                {
                    string at = $"{where}:StandaloneValues[{i}]";
                    CheckObject(value, at, EnumValueNames, problems);
                    CheckEnumValueChildren(value, at, problems);
                }
            }
        }
    }

    private static void CheckCondition(JsonObject obj, string where, List<string> problems)
    {
        CheckObject(obj, where, ConditionNames, problems);
        if (ChildObject(obj, "OneOfRange") is { } range)
            CheckObject(range, $"{where}:OneOfRange", RangeNames, problems);
    }

    private static void CheckEnumDefinition(JsonObject obj, string where, List<string> problems)
    {
        CheckObject(obj, where, new HashSet<string>(EnumNames, StringComparer.OrdinalIgnoreCase) { "LabelRules" }, problems);
        if (obj["Values"] is JsonArray values)
            CheckEnumEntries(values, $"{where}:Values", problems);
        if (obj["LabelRules"] is JsonArray rules)
        {
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i] is JsonObject rule)
                    CheckObject(rule, $"{where}:LabelRules[{i}]",
                        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Prefix", "ReplaceWith", "Case" }, problems);
            }
        }
    }

    private static void CheckEnumEntries(JsonArray entries, string where, List<string> problems)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i] is JsonObject entry)
            {
                string at = $"{where}[{i}]";
                CheckObject(entry, at, EnumEntryNames, problems);
                CheckEnumValueChildren(entry, at, problems);
            }
        }
    }

    private static void CheckEnumValueChildren(JsonObject obj, string where, List<string> problems)
    {
        if (obj["Levels"] is JsonArray levels)
        {
            for (int i = 0; i < levels.Count; i++)
            {
                if (levels[i] is JsonObject level)
                    CheckObject(level, $"{where}:Levels[{i}]", LevelNames, problems);
            }
        }

        if (ChildObject(obj, "SpecialBinding") is { } binding)
        {
            CheckObject(binding, $"{where}:SpecialBinding", SpecialBindingNames, problems);
            if (binding["Unless"] is JsonArray unless)
            {
                for (int i = 0; i < unless.Count; i++)
                {
                    if (unless[i] is JsonObject item)
                        CheckObject(item, $"{where}:SpecialBinding:Unless[{i}]", SpecialBindingExceptionNames, problems);
                }
            }
        }

        if (ChildObject(obj, "Regeneration") is { } regen)
        {
            CheckObject(regen, $"{where}:Regeneration", RegenNames, problems);
            if (regen["Rates"] is JsonArray rates)
            {
                for (int i = 0; i < rates.Count; i++)
                {
                    if (rates[i] is JsonObject rate)
                        CheckObject(rate, $"{where}:Regeneration:Rates[{i}]", RegenRateNames, problems);
                }
            }
        }
    }

    // ------------------------------------------------------------------
    // Composed-template checks.

    internal static IEnumerable<FieldTemplate> Flatten(IEnumerable<FieldTemplate> fields)
    {
        foreach (var field in fields)
        {
            yield return field;
            foreach (var child in Flatten(field.Fields))
                yield return child;
        }
    }

    private static List<FieldTemplate> AllFields(FormatTemplate template) =>
        [.. Flatten(template.Fields), .. Flatten(template.DynamicFields.Select(d => d.Field))];

    /// <summary>Missing enums, dangling or unsatisfiable conditions, inverted limits,
    /// out-of-limit defaults and invalid patterns in the composed templates.</summary>
    public static IReadOnlyList<string> Validate(IReadOnlyList<FormatTemplate> templates, EnumDataService enums)
    {
        var problems = new List<string>();
        foreach (var template in templates)
        {
            string format = string.IsNullOrWhiteSpace(template.Format) ? "(unnamed)" : template.Format;
            var fields = AllFields(template);
            foreach (var dynamic in template.DynamicFields)
            {
                try
                {
                    _ = new Regex(dynamic.Pattern);
                }
                catch (ArgumentException ex)
                {
                    problems.Add($"{format}: invalid dynamic field pattern '{dynamic.Pattern}': {ex.Message}");
                }
            }

            IReadOnlyList<string> games = template.Games.Count > 0
                ? template.Games
                : Enum.GetValues<GameKind>().Select(k => k.TemplateId()).ToArray();
            var universeByGame = games.ToDictionary(
                game => game,
                game => fields.Where(f => f.IsForGame(game))
                    .SelectMany(f => (f.Aliases ?? []).Prepend(f.Field))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase),
                StringComparer.OrdinalIgnoreCase);
            var byNameByGame = games.ToDictionary(
                game => game,
                game => ByName(fields.Where(f => f.IsForGame(game))),
                StringComparer.OrdinalIgnoreCase);

            foreach (var field in fields)
            {
                string label = $"{format}/{field.Field}";
                if (field.EnumRef != null && enums.GetEnum(field.EnumRef) == null)
                    problems.Add($"{label}: missing enum '{field.EnumRef}'");
                if (field.Min is { } min && field.Max is { } max && min > max)
                    problems.Add($"{label}: Min {min} is above Max {max}");
                if (field.WarningMin is { } warningMin && field.WarningMax is { } warningMax && warningMin > warningMax)
                    problems.Add($"{label}: WarningMin {warningMin} is above WarningMax {warningMax}");
                if (field.NumberListCount is <= 0)
                    problems.Add($"{label}: NumberListCount must be positive");
                if (field.NumberListSeparator is { } separator && separator.Length != 1)
                    problems.Add($"{label}: NumberListSeparator must be one character");
                if (field.NumericEnum && enums.GetEnum(field.EnumRef) is { } numericValues &&
                    numericValues.Values.Any(v => !long.TryParse(v.Value,
                        System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture, out _)))
                {
                    problems.Add($"{label}: NumericEnum values must be whole numbers");
                }
                if (field.Default != null
                    && double.TryParse(field.Default, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double fallback)
                    && ((field.Min is { } lo && fallback < lo) || (field.Max is { } hi && fallback > hi)))
                {
                    problems.Add($"{label}: Default '{field.Default}' is outside its limits");
                }

                if (field.Regex != null)
                {
                    try
                    {
                        _ = new Regex(field.Regex);
                    }
                    catch (ArgumentException ex)
                    {
                        problems.Add($"{label}: invalid Regex '{field.Regex}': {ex.Message}");
                    }
                }

                foreach (var (conditionName, condition) in ConditionsOf(field))
                {
                    foreach (string game in games.Where(field.IsForGame))
                    {
                        if (!universeByGame[game].Contains(condition.Field))
                        {
                            problems.Add($"{label}: {conditionName} references field '{condition.Field}' " +
                                         $"which does not exist for game '{game}'");
                            continue;
                        }

                        var referenced = byNameByGame[game].GetValueOrDefault(condition.Field);
                        if (referenced != null && !CanBeMet(condition, referenced, enums, game))
                        {
                            problems.Add($"{label}: {conditionName} on '{condition.Field}' cannot be met " +
                                         $"for game '{game}'");
                        }
                    }
                }

                if (field.Relations is { } relations)
                {
                    foreach (var relation in relations)
                    {
                        if (string.IsNullOrWhiteSpace(relation.Message) && relation.FallsBackTo == null)
                        {
                            problems.Add($"{label}: relation without a message or FallsBackTo");
                        }

                        foreach (var (part, condition) in RelationConditionsOf(relation))
                        {
                            if (string.IsNullOrWhiteSpace(condition.Field))
                            {
                                continue;
                            }

                            foreach (string game in games.Where(field.IsForGame))
                            {
                                if (!universeByGame[game].Contains(condition.Field))
                                {
                                    problems.Add($"{label}: relation {part} references field '{condition.Field}' " +
                                                 $"which does not exist for game '{game}'");
                                }
                            }
                        }

                        foreach (string? named in new[] { relation.JumpTo, relation.FallsBackTo })
                        {
                            if (named == null)
                            {
                                continue;
                            }

                            foreach (string game in games.Where(field.IsForGame))
                            {
                                if (!universeByGame[game].Contains(named))
                                {
                                    problems.Add($"{label}: relation references field '{named}' " +
                                                 $"which does not exist for game '{game}'");
                                }
                            }
                        }
                    }
                }
            }
        }

        return problems;
    }

    // Conditions may name a field by an alias (FieldTemplate.Matches), so the
    // satisfiability lookup must resolve aliases to the canonical field too.
    private static Dictionary<string, FieldTemplate> ByName(IEnumerable<FieldTemplate> fields)
    {
        var index = new Dictionary<string, FieldTemplate>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields)
        {
            index.TryAdd(field.Field, field);
            if (field.Aliases != null)
            {
                foreach (string alias in field.Aliases)
                    index.TryAdd(alias, field);
            }
        }

        return index;
    }

    private static IEnumerable<(string Name, FieldRelationCondition Condition)> RelationConditionsOf(
        FieldRelationTemplate relation)
    {
        yield return ("When", relation.When);
        if (relation.AndWhen is { } andWhen)
        {
            yield return ("AndWhen", andWhen);
        }
    }

    private static IEnumerable<(string Name, FieldVisibilityCondition Condition)> ConditionsOf(FieldTemplate field)
    {
        if (field.VisibleWhen is { } visible)
            yield return ("VisibleWhen", visible);
        if (field.RequiredWhen is { } required)
            yield return ("RequiredWhen", required);
        if (field.OptionalWhen is { } optional)
            yield return ("OptionalWhen", optional);
        if (field.UniqueIgnoreWhen is { } uniqueIgnore)
            yield return ("UniqueIgnoreWhen", uniqueIgnore);
    }

    private static bool CanBeMet(FieldVisibilityCondition condition, FieldTemplate referenced,
        EnumDataService enums, string game)
    {
        if (condition.NotEmpty && condition.Empty)
            return false;
        if (condition.Equal != null && condition.OneOf is { Count: > 0 }
            && !condition.OneOf.Contains(condition.Equal, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        // Production ANDs every clause, with Empty/NotEmpty testing the trimmed
        // value, so a blankness clause must agree with the value clause.
        var candidates = condition.Equal != null ? [condition.Equal]
            : condition.OneOf is { Count: > 0 } ? condition.OneOf : null;
        if (candidates != null)
        {
            if (condition.Empty && candidates.All(c => c.Trim().Length > 0))
                return false;
            if (condition.NotEmpty && candidates.All(c => c.Trim().Length == 0))
                return false;
        }

        // Mirror MbchValidator.ValidateValue: only a whole `string` or `enum`
        // value is restricted to enum names (string suggestions stop applying
        // with AllowOtherValues, weapon-class references accept class tokens,
        // and a StoreEnumIndex enum holds positions, not names). Composite
        // types (enumFlags, enumLevels, bitmask, ranges) are not single names.
        var scope = GameKindFor(game) is { } kind ? enums.ForGame(kind) : enums;
        var data = referenced.EnumRef == null ? null : scope.GetEnum(referenced.EnumRef);
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (data != null)
            allowed.UnionWith(data.Values.Select(v => v.Value));
        if (referenced.StandaloneValues is { } standalone)
            allowed.UnionWith(standalone.Select(v => v.Value));

        bool AllowedValue(string candidate)
        {
            if (referenced.Type is not ("string" or "enum"))
                return true;
            if (referenced.Type == "string" && referenced.AllowOtherValues)
                return true;
            if (WeaponNames.Accepts(referenced, candidate, scope.Game))
                return true;
            if (referenced.Type == "enum" && referenced.StoreEnumIndex)
            {
                return data == null
                    || int.TryParse(candidate, System.Globalization.NumberStyles.Integer,
                           System.Globalization.CultureInfo.InvariantCulture, out int index)
                       && index >= 0 && index < data.Values.Count;
            }

            return allowed.Count == 0 || allowed.Contains(candidate);
        }

        if (condition.Equal != null && !AllowedValue(condition.Equal))
            return false;
        if (condition.OneOf is { Count: > 0 } && !condition.OneOf.Any(AllowedValue))
            return false;

        bool Number(string text, out double value) => double.TryParse(text,
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value);
        bool Outside(double value) =>
            (referenced.Min is { } lo && value < lo) || (referenced.Max is { } hi && value > hi);
        if (condition.Equal != null && Number(condition.Equal, out double equal) && Outside(equal))
            return false;
        if (condition.OneOf is { Count: > 0 } && condition.OneOf.All(v => Number(v, out double n)) 
            && condition.OneOf.All(v => Number(v, out double n) && Outside(n)))
        {
            return false;
        }

        return true;
    }

    private static GameKind? GameKindFor(string gameId) => gameId.ToLowerInvariant() switch
    {
        "ja" => GameKind.JA,
        "mb2" => GameKind.MB2,
        "swgl" => GameKind.SWGL,
        _ => null
    };

    private static readonly Regex RangeInDescription = new(
        @"\b\d+(?:\.\d+)?\s*(?:to|through|–|—|\.\.)\s*\d+(?:\.\d+)?\b"
        + @"|\bbetween\s+\d+(?:\.\d+)?\s+and\s+\d+(?:\.\d+)?\b"
        // Tight hyphens only: "-16 -16 -2" example components are not a range.
        + @"|\b\d+(?:\.\d+)?-\d+(?:\.\d+)?\b",
        RegexOptions.IgnoreCase);

    /// <summary>Fields whose description states a number range but which carry no
    /// Min/Max — the AUD-10 candidate list. Ids are `format/field`. Warning bounds and
    /// the blade-colour decimal rule count as limits, since both check the range.</summary>
    public static IReadOnlyList<string> RangeWithoutLimit(FormatTemplate template)
    {
        var ids = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var field in AllFields(template))
        {
            if (field.Min == null && field.Max == null && field.WarningMin == null && field.WarningMax == null &&
                !field.BladeColor && field.Description is { } description
                && RangeInDescription.IsMatch(description))
            {
                ids.Add($"{template.Format}/{field.Field}");
            }
        }

        return ids.ToArray();
    }
}
