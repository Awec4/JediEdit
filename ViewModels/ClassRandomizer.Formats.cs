using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.ViewModels;

public sealed partial class ClassRandomizer
{
    private void AddFormatFields()
    {
        void Add(FieldViewModel field, int low, int high, string[]? choices = null,
            FaBlockToken? block = null, string step = "1")
        {
            var template = field.FieldTemplate;
            int floor = template.Field == "speedMin" ? int.MinValue : Math.Max(0, (int)Math.Ceiling(template.Min ?? 0));
            int ceiling = choices?.Length ?? (int)Math.Floor(template.Max ?? int.MaxValue);
            if (template.Field == "attributes") floor = 1;
            if (template.Type == "bool") ceiling = 1;
            if (template.Field == "camper") ceiling = 2;
            if (template.Field == "forceinfo") ceiling = ForceInfo.Ranks.Count - 1;
            if (ceiling < floor) return;
            (IsMbch ? ExtraFields : Fields).Add(new(field, Math.Clamp(low, floor, ceiling),
                Math.Clamp(high, floor, ceiling), floor, ceiling)
                { Block = block, Choices = choices ?? [], Step = step });
        }

        string type = _form.Sections.SelectMany(s => s.Fields).FirstOrDefault(f => f.Key == "type")?.Value.ToUpperInvariant() ?? "";
        var (speed, shields, acceleration, turn) = type switch
        {
            "VH_FIGHTER" => (1200, 500, 300, 10),
            "VH_SPEEDER" => (800, 150, 200, 20),
            "VH_WALKER" or "VH_DEKA" => (250, 350, 80, 12),
            "VH_ANIMAL" or "VH_FLIER" => (400, 50, 100, 25),
            _ => (500, 200, 100, 15)
        };
        foreach (var field in _form.Sections.SelectMany(s => s.Fields).Where(f => f.CanEdit && f.IsVisible))
        {
            string key = field.FieldTemplate.Field;
            switch (_file.Extension, key)
            {
                case (".scl", "starthealth" or "startarmor"): Add(field, 0, 100); break;
                case (".scl", "weapons" or "saberstyle" or "classflags"):
                case (".mbch", "attributes" or "weapons" or "saberstyle"):
                    string[] pool = _enums.GetFieldValues(field.FieldTemplate)
                        .Where(v => !v.IsIncomplete && v.Value != "0" && !field.FieldTemplate.IsStandalone(v.Value))
                        .Select(v => v.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    if (pool.Length > 0) Add(field, 1, 3, pool);
                    break;
                case (".mbch", "saberDamage" or "saberThrowDamage"): Add(field, 0, 200); break;
                case (".mbch", "saberSpecialDamage"): Add(field, 0, 2, step: "0.05"); break;
                case (".veh", "shields"): Add(field, 0, shields); break;
                case (".veh", "shieldRechargeMS"): Add(field, 0, 1000); break;
                case (".veh", "speedMin"): Add(field, -speed / 4, 0); break;
                case (".veh", "speedIdle"): Add(field, 0, speed / 4); break;
                case (".veh", "speedMax"): Add(field, speed / 2, speed); break;
                case (".veh", "acceleration" or "accelIdle"): Add(field, 1, acceleration); break;
                case (".veh", "turningSpeed"): Add(field, 1, turn, step: "0.1"); break;
                case (".veh", "armor" or "malfunctionArmorLevel"): Add(field, 0, 500); break;
                case (".wpn", "ammolowcount"): Add(field, 0, 200); break;
                case (".npc", "health" or "armor"): Add(field, 0, 200); break;
                case (".npc", "reactions" or "move" or "aggression" or "aim" or "evasion" or "intelligence"):
                    Add(field, 0, 5); break;
                case (".npc", "walkSpeed" or "runSpeed" or "yawSpeed" or "acceleration"):
                    Add(field, 50, 250); break;
                case (".npc", "weapon") when _profile?.Kind == GameKind.SWGL:
                    Add(field, 0, 0, _profile.Assets.GetNames(AssetKind.Weapon).ToArray()); break;
                case (".npc", "saber" or "saber2"):
                    Add(field, 0, 0, _profile?.Assets.GetNames(AssetKind.Saber).ToArray() ?? []); break;
                case (".jkb", "camper"): Add(field, 0, 2); break;
                case (".jkb", "perfectaim" or "chatability" or "saberspecialist"): Add(field, 0, 1); break;
                case (".jkb", "chatfrequency" or "hatelevel"): Add(field, 0, 10); break;
                case (".jkb", "reflex"): Add(field, 100, 1000); break;
                case (".jkb", "accuracy" or "maxturn"): Add(field, 0, 30, step: "0.1"); break;
                case (".jkb", "turnspeed" or "turnspeed_combat"): Add(field, 0, 1, step: "0.05"); break;
                case (".jkb", "forceinfo"): Add(field, 0, 7); break;
            }
        }
        if (IsWeapon)
            foreach (var block in _form.Blocks.Where(b => b.Block.HeaderValue.ToLowerInvariant() is "main" or "alt"))
                foreach (var field in block.Fields.Where(f => f.CanEdit && f.IsVisible))
                    switch (field.FieldTemplate.Field)
                    {
                        case "damage": Add(field, 1, 100, block: block.Block); break;
                        case "fireTime": Add(field, 50, 1000, block: block.Block); break;
                        case "spread": Add(field, 0, 5, block: block.Block, step: "0.05"); break;
                    }
        if (IsBot)
            foreach (var block in _form.Blocks.Where(b => b.Block.Key.Equals("BotWeaponWeights", StringComparison.OrdinalIgnoreCase)))
                foreach (var weight in block.Fields.Where(f => f.CanEdit))
                    Add(weight, 0, 20, block: block.Block);
        if (IsMbch)
            foreach (var block in _form.BlockLists.SelectMany(l => l.Instances))
                foreach (var ammo in block.Fields.Where(f => f.CanEdit && f.FieldTemplate.Field == "customAmmo"))
                    Add(ammo, 0, 200, block: block.Block, step: "10");
    }

    private static string RollForce(Random random, int rank, int side)
    {
        int[] levels = new int[ForceInfo.PowerCount];
        var order = Enumerable.Range(0, levels.Length).ToArray();
        random.Shuffle(order);
        foreach (int i in order)
        {
            if (!ForceInfo.MatchesSide(ForceInfo.Powers[i].Alignment, side)) continue;
            levels[i] = random.Next(4);
            while (ForceInfo.ComputeUsedPoints(levels) > ForceInfo.AllowedPoints(rank)) levels[i]--;
        }
        return ForceInfo.Format(rank, side, levels);
    }

    private string? Conflict()
    {
        string Read(string key)
        {
            var field = _form.Sections.SelectMany(s => s.Fields).FirstOrDefault(f => f.FieldTemplate.Field == key);
            return field == null ? "" : Values.GetValueOrDefault(field, field.Value);
        }
        bool Changed(string key) => Values.Keys.Any(f => f.FieldTemplate.Field == key);
        bool Above(string start, string max, int? fallback = null)
        {
            if (!Changed(start) && !Changed(max)) return false;
            if (!decimal.TryParse(Read(start), NumberStyles.Float, CultureInfo.InvariantCulture, out var initial)) return false;
            decimal? limit = decimal.TryParse(Read(max), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : fallback;
            if (max == "maxarmor" && limit == 0 && _file.Extension == ".scl") return false;
            return initial > limit;
        }
        if (_file.Extension == ".veh" && (Above("speedMin", "speedIdle") ||
            Above("speedIdle", "speedMax") || Above("speedMin", "speedMax")))
            return "Minimum speed must be at most idle speed, and idle speed at most maximum speed.";
        if (_file.Extension == ".veh" && Above("malfunctionArmorLevel", "armor", 0))
            return "Malfunction threshold cannot exceed armor.";
        if (_file.Extension == ".npc")
        {
            if (Above("walkSpeed", "runSpeed")) return "Walk speed cannot exceed run speed.";
            if (Changed("saber2") && Read("saber").Trim().ToLowerInvariant() is "" or "none" or "0") return "Select a primary saber first.";
        }
        if (_file.Extension is ".mbch" or ".scl" && (Above("starthealth", "maxhealth", 100) || Above("startarmor", "maxarmor")))
            return "Starting health and armor must fit their maxima.";
        return null;
    }
}
