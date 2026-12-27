using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

/// <summary>Read-only access to the settings of one .mbch class. The first of several equal keys counts.</summary>
internal sealed class ClassInfoValues
{
    /// <summary>The class parser has slots 0 to 44 for purchasable skills.</summary>
    public const int SkillSlots = 45;

    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

    public ClassInfoValues(FaDocument document)
    {
        var scope = document.FindBlock("ClassInfo")?.Children ?? document.Tokens;
        foreach (var token in scope.OfType<FaKeyValueToken>())
        {
            _values.TryAdd(token.Key, token.Value);
        }
    }

    public string this[string key] => _values.GetValueOrDefault(key, string.Empty).Trim();

    public int Int(string key, int fallback = 0) => int.TryParse(this[key], out int value) ? value : fallback;

    /// <summary>Entries of a pipe list, without the names that stand for "nothing".</summary>
    public IEnumerable<(string Name, string Level)> List(string key)
    {
        foreach (string entry in this[key].Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = entry.Split(',', 2, StringSplitOptions.TrimEntries);
            if (entry != "0" && !parts[0].Equals("WP_NONE", StringComparison.OrdinalIgnoreCase))
            {
                yield return (parts[0], parts.Length > 1 ? parts[1] : string.Empty);
            }
        }
    }

    /// <summary>The skill of a slot, or null. As in the game, a <c>c_att_N</c> line replaces the
    /// four separate keys of its slot.</summary>
    public PurchasableSkill? Skill(int slot)
    {
        string line = this[$"c_att_{slot}"];
        string[] parts = line.Split('|', 4, StringSplitOptions.TrimEntries);
        string Part(int index, string key) =>
            line.Length == 0 ? this[$"{key}_{slot}"] : parts.ElementAtOrDefault(index) ?? string.Empty;

        string attribute = Part(0, "c_att_skill");
        return attribute.Length == 0 || attribute == "-1" ||
               attribute.Equals("MB_ATT_INVALID", StringComparison.OrdinalIgnoreCase)
            ? null
            : new PurchasableSkill(attribute, Part(1, "c_att_names"), Part(2, "c_att_ranks"));
    }
}

internal sealed record PurchasableSkill(string Attribute, string Title, string Costs);
