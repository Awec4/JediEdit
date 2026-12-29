using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

/// <summary>
/// Finds MB2 abilities that can only be triggered from a class special slot but
/// are not bound to one. <c>SpecialBinding</c> on the attributes enum and
/// <c>DefaultSpecials</c> and <c>DefaultMeleeSpecials</c> on the classes enum supply the game rules.
/// </summary>
public static class ClassSpecialBindings
{
    private static readonly Regex PointBuyKey = new(@"^c_att_(skill_)?\d+$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static IEnumerable<ValidationIssue> Check(FaDocument document, EnumDataService enums)
    {
        var children = document.FindBlock("ClassInfo")?.Children;
        if (children == null)
            yield break;

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in children.OfType<FaKeyValueToken>())
            values.TryAdd(kv.Key, kv.Value.Trim());

        var granted = GrantedAttributes(values);
        var bindings = (enums.GetEnum("attributes")?.Values ?? [])
            .Where(v => v.SpecialBinding != null && granted.ContainsKey(v.Value)).ToList();
        if (bindings.Count == 0)
            yield break;

        string mbClass = values.GetValueOrDefault("MBClass", "");
        var classInfo = enums.GetEnum("classes")?.Values
            .FirstOrDefault(v => v.Value.Equals(mbClass, StringComparison.OrdinalIgnoreCase));
        IReadOnlyList<string>? defaults = classInfo == null ? [] : classInfo.DefaultSpecials;
        var meleeDefaults = classInfo?.DefaultMeleeSpecials ?? [];
        var bound = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int slot = 1; slot <= 4; slot++)
        {
            if (values.TryGetValue($"special{slot}", out string? special))
                bound.Add(special);
            else if (defaults == null)
                yield break;
            else if (slot <= defaults.Count)
                bound.Add(defaults[slot - 1]);

            if (values.TryGetValue($"meleeSpecial{slot}", out string? melee))
                bound.Add(melee);
            else if (slot <= meleeDefaults.Count)
                bound.Add(meleeDefaults[slot - 1]);
        }

        foreach (var attribute in bindings)
        {
            var binding = attribute.SpecialBinding!;
            if (binding.Specials.Any(bound.Contains) ||
                binding.Unless?.Any(u => Matches(u, mbClass, granted)) == true)
            {
                continue;
            }

            yield return new ValidationIssue(granted[attribute.Value],
                $"{attribute.Value} has no class special binding and cannot be used. " +
                $"Set special1-4 or meleeSpecial1-4 to {string.Join(" or ", binding.Specials)}.", DiagnosticCodes.UnboundClassSpecial, false);
        }
    }

    private static Dictionary<string, string> GrantedAttributes(Dictionary<string, string> values)
    {
        var granted = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (values.TryGetValue("attributes", out string? attributes))
        {
            foreach (string token in attributes.Split('|', StringSplitOptions.RemoveEmptyEntries))
                granted.TryAdd(token.Split(',')[0].Trim(), "attributes");
        }

        if (values.GetValueOrDefault("isCustomBuild") == "1")
        {
            foreach (var (key, value) in values.Where(v => PointBuyKey.IsMatch(v.Key)))
                granted.TryAdd(value.Split('|', ',')[0].Trim(), key);
        }

        return granted;
    }

    private static bool Matches(SpecialBindingException exception, string mbClass, Dictionary<string, string> granted) =>
        (exception.Class == null || exception.Class.Equals(mbClass, StringComparison.OrdinalIgnoreCase)) &&
        (exception.Attribute == null || granted.ContainsKey(exception.Attribute));
}
