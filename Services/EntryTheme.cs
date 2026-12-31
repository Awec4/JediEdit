using System;
using System.Globalization;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services;

public sealed record EntryTheme(string Name, string Format, string Conditions, string[] Include, string[] Exclude)
{
    public static EntryTheme[] Examples =>
    [
        new("Duelist", "mbch", "weapons has WP_SABER", [], []),
        new("Marksman", "mbch", "weapons has WP_DISRUPTOR", [], []),
        new("Heavy", "mbch", "maxarmor >= 100", [], []),
        new("Force user", "mbch", "forcepowers has *", [], [])
    ];

    public override string ToString() => $"{Name} (.{Format})";

    public static string Reference(GameEntry entry) => entry.File.NormalizedPath +
        (entry.BlockIndex < 0 ? "" : $"#{entry.BlockIndex}:{entry.BlockPath}");

    internal static string[] Lines(string text) =>
        text.Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private static bool Number(string text, out double n) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out n) && double.IsFinite(n);

    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Format) || Conditions == null ||
            Include == null || Exclude == null || Include.Any(string.IsNullOrWhiteSpace) ||
            Exclude.Any(string.IsNullOrWhiteSpace)) return "Specify a name and format.";
        if (Include.Intersect(Exclude, StringComparer.OrdinalIgnoreCase).Any()) return "A member cannot be both included and excluded.";
        foreach (var line in Lines(Conditions))
        {
            var parts = line.Split(' ', 3, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 3 || parts[1] is not ("=" or "has" or ">=" or "<=") ||
                parts[1] is ">=" or "<=" && !Number(parts[2], out _)) return $"Invalid condition: {line}";
        }
        return null;
    }

    public bool Matches(GameEntry entry)
    {
        if (!entry.File.Extension.TrimStart('.').Equals(Format, StringComparison.OrdinalIgnoreCase) ||
            entry.File.IsUnavailable || Validate() != null) return false;
        string id = Reference(entry);
        if (Exclude.Contains(id, StringComparer.OrdinalIgnoreCase)) return false;
        if (Include.Contains(id, StringComparer.OrdinalIgnoreCase)) return true;
        var conditions = Lines(Conditions);
        if (conditions.Length == 0) return false;
        using var guard = entry.File.DocumentLock.EnterScope();
        var document = entry.File.Document;
        var scope = entry.ResolveBlock()?.Children ?? document.FindBlock("ClassInfo")?.Children ??
            document.FindBlock("GeneralBotInfo")?.Children ?? document.Tokens;
        foreach (var line in conditions)
        {
            var parts = line.Split(' ', 3, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var fields = scope.OfType<FaKeyValueToken>().Where(t => t.Key.Equals(parts[0], StringComparison.OrdinalIgnoreCase));
            var token = entry.BlockIndex < 0 ? fields.FirstOrDefault() : fields.LastOrDefault();
            if (token == null) return false;
            string value = token.Value.Trim(), operand = parts[2];
            bool match = parts[1] switch
            {
                "=" => value.Equals(operand, StringComparison.OrdinalIgnoreCase),
                "has" => fields.Any(t => t.Value.Split('|', StringSplitOptions.TrimEntries).Any(item =>
                {
                    var pair = item.Split(',', 2, StringSplitOptions.TrimEntries);
                    return pair[0] is not ("" or "0") && (pair.Length == 1 || pair[1] != "0") &&
                        (operand == "*" || pair[0].Equals(operand, StringComparison.OrdinalIgnoreCase));
                })),
                _ => Number(value, out double n) && Number(operand, out double limit) && (parts[1] == ">=" ? n >= limit : n <= limit)
            };
            if (!match) return false;
        }
        return true;
    }
}
