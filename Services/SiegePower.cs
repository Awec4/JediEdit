using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

internal static class SiegePower
{
    internal static readonly IReadOnlyList<PowerComponentDefinition> Definitions =
    [
        new("maxhealth", "Health (spawn and reserve)", PowerComponentKind.Stat, 0.2, 500, 0),
        new("maxarmor", "Armor (spawn and reserve)", PowerComponentKind.Stat, 0.15, 400, 0),
        new("weapons", "Weapons", PowerComponentKind.Count, 10, null, 0),
        new("holdables", "Holdables", PowerComponentKind.Count, 4, null, 0),
        new("powerups", "Powerups", PowerComponentKind.Count, 6, null, 0),
        new("forcepowers", "Force levels", PowerComponentKind.Levels, 3, 5, 3),
        new("saberstyle", "Saber styles", PowerComponentKind.Count, 4, null, 0),
        new("classflags", "Class flags", PowerComponentKind.Count, 2, null, 0)
    ];

    internal static int Score(FaDocument document, PowerProfile profile, Action<string, double, bool>? report = null)
    {
        var values = new ClassInfoValues(document);
        double Resource(string kind, int fallback)
        {
            int maximum = Math.Max(0, values.Int("max" + kind, fallback));
            int start = Math.Max(0, values.Int("start" + kind, maximum));
            if (kind == "armor" && maximum == 0) maximum = start;
            // Spawn resources count fully. Unfilled capacity counts at half weight.
            return (maximum + (double)Math.Min(start, maximum)) / 2;
        }

        double total = 0;
        foreach (var definition in Definitions)
        {
            string key = definition.Id;
            var setting = profile.EffectiveComponent(definition);
            double cap = setting.Cap ?? double.PositiveInfinity;
            double units = key switch
            {
                "maxhealth" => Resource("health", 100),
                "maxarmor" => Resource("armor", 0),
                "forcepowers" when values[key].Equals("FP_ALL", StringComparison.OrdinalIgnoreCase) =>
                    ForceInfo.PowerCount * Math.Min(3, cap),
                "forcepowers" => values.List(key).Sum(p => Math.Min(cap,
                    Math.Clamp(int.TryParse(p.Level, out int n) ? n : setting.DefaultLevel, 0, 5))),
                _ => values.List(key).Count()
            };
            double amount = (key == "forcepowers" ? units : Math.Min(cap, units)) * setting.Weight;
            total += amount;
            report?.Invoke(key, amount, values[key].Length == 0);
        }
        return PowerEstimate.RoundScore(total);
    }
}
