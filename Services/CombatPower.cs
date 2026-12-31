using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal static class CombatPower
{
    private static PowerComponentDefinition Stat(string key, string label, double weight, double cap) =>
        new(key, label, PowerComponentKind.Stat, weight, cap, 0);

    internal static readonly PowerComponentDefinition[] Npc =
    [
        Stat("health", "Health", .1, 600),
        Stat("armor", "Armor", .1, 400),
        Stat("reactions", "Reactions", 3, 5),
        Stat("move", "Movement skill", 2, 5),
        Stat("runSpeed", "Run speed", .03, 500),
        Stat("aim", "Aim", 3, 5),
        Stat("aggression", "Aggression", 1, 5),
        Stat("evasion", "Evasion", 2, 5),
        Stat("abilities", "Total Force ranks", 2, 24),
        Stat("equipment", "Distinct weapons and sabers", 6, 3)
    ];

    internal static readonly PowerComponentDefinition[] Vehicle =
    [
        Stat("armor", "Armor / role baseline", 30, 3),
        Stat("shields", "Shields / role baseline", 15, 3),
        Stat("speedMax", "Top speed / role baseline", 20, 3),
        Stat("armament", "Distinct weapons / role baseline", 20, 3)
    ];

    internal static int Score(FaBlockToken block, PowerProfile profile, Action<string, double, bool>? report = null,
        AssetIndex? assets = null, Action<string>? note = null)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var token in block.Children.OfType<FaKeyValueToken>()) fields[token.Key] = token.Value.Trim();
        string Read(string key) => fields.GetValueOrDefault(key, "");
        static double Number(string text) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && double.IsFinite(n)
                ? Math.Max(0, n) : 0;

        double total = 0;
        void Add(string key, double units, bool missing)
        {
            var definition = profile.Definitions.First(d => d.Id == key);
            var setting = profile.EffectiveComponent(definition);
            double amount = Math.Min(units, setting.Cap ?? double.PositiveInfinity) * setting.Weight;
            total += amount;
            report?.Invoke(key, amount, missing);
        }

        // Count declared equipment even when the asset is unavailable. Loading another
        // archive must not silently change a cap or make the grid disagree with preview.
        var equipment = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Include(string key, AssetKind kind, string name)
        {
            if (name.ToLowerInvariant() is "" or "none" or "0" or "wp_none") return;
            if (!equipment.Add(name) || note == null) return;
            if (kind == AssetKind.Weapon && name.StartsWith("WP_", StringComparison.OrdinalIgnoreCase)) return;
            if (assets?.GetNames(kind).Contains(name, StringComparer.OrdinalIgnoreCase) != true)
                note($"Unresolved {key} '{name}' (counted by name)");
        }

        if (profile.Format == "npc")
        {
            foreach (var d in Npc)
                if (d.Id is not ("abilities" or "equipment")) Add(d.Id, Number(Read(d.Id)), Read(d.Id).Length == 0);
            var ranks = fields.Where(p => p.Key.StartsWith("FP_", StringComparison.OrdinalIgnoreCase)).ToArray();
            Add("abilities", ranks.Sum(p => Number(p.Value)), ranks.Length == 0);
            foreach (var token in block.Children.OfType<FaKeyValueToken>())
                if (token.Key.Equals("weapon", StringComparison.OrdinalIgnoreCase))
                    foreach (string name in token.Value.Split('|', StringSplitOptions.TrimEntries))
                        Include("weapon", AssetKind.Weapon, name);
            Include("saber", AssetKind.Saber, Read("saber"));
            Include("saber2", AssetKind.Saber, Read("saber2"));
            Add("equipment", equipment.Count, equipment.Count == 0);
        }
        else
        {
            string role = Read("type").ToUpperInvariant();
            var (armor, shields, speed, weapons) = role switch
            {
                "VH_FIGHTER" => (1100, 500, 2950, 2),
                "VH_WALKER" or "VH_DEKA" => (3300, 150, 305, 2),
                "VH_SPEEDER" => (600, 150, 900, 1),
                "VH_ANIMAL" or "VH_FLIER" => (350, 150, 350, 1),
                _ => (1000, 250, 500, 1)
            };
            note?.Invoke(role is "VH_FIGHTER" or "VH_WALKER" or "VH_DEKA" or "VH_SPEEDER" or "VH_ANIMAL" or "VH_FLIER"
                ? role : "Missing or unknown role (generic baseline)");
            Add("armor", Number(Read("armor")) / armor, Read("armor").Length == 0);
            Add("shields", Number(Read("shields")) / shields, Read("shields").Length == 0);
            Add("speedMax", Number(Read("speedMax")) / speed, Read("speedMax").Length == 0);
            foreach (string key in new[] { "weap1", "weap2", "turret1Weap", "turret2Weap" })
                Include(key, AssetKind.VehicleWeapon, Read(key));
            Add("armament", (double)equipment.Count / weapons, equipment.Count == 0);
        }
        return PowerEstimate.RoundScore(total);
    }
}
