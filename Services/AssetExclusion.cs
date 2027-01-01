using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal sealed record AssetExclusion(string Origin, string Pattern, string Reason, bool Shared, bool Disabled, Regex Matcher)
{
    internal string Description => $"{(Shared ? "Shared" : "Profile")} · {Origin} · {Pattern} · {Reason}";

    internal static IEnumerable<AssetExclusion> Parse(string? text, string origin)
    {
        foreach (string line in (text ?? "").Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            bool disabled = line.StartsWith('#');
            string rule = disabled ? line[1..].TrimStart() : line;
            bool shared = rule.StartsWith("shared ", StringComparison.OrdinalIgnoreCase);
            if (shared) rule = rule[7..].TrimStart();
            var parts = rule.Split('|', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || parts[1].Length == 0 ||
                AssetIndex.GamePath(parts[0]) is not { Length: <= 256 } path ||
                path.IndexOfAny(['?', '[', ']', '<', '>', '"']) >= 0 || path.Any(char.IsControl) ||
                path.Split('/').Any(p => p.Contains("**") && p != "**"))
                throw new ArgumentException("Use a relative game path or glob followed by | and a reason. Use ** as a whole directory.");
            yield return new(origin, path, parts[1], shared, disabled, StatisticsInventory.CompileGlob(path));
        }
    }

    internal static string Error(string text)
    {
        try { _ = Parse(text, "").ToArray(); return ""; }
        catch (ArgumentException ex) { return ex.Message; }
    }
}
