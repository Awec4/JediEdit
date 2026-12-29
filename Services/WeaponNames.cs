using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Game;

namespace JediEdit.Services;

/// <summary>Weapon names in SWGL. The game first looks for a built-in <c>WP_*</c> token and then
/// for the <c>weaponclass</c> of a weapon loaded from weapons.dat or a .wpn file.</summary>
public static class WeaponNames
{
    public const string RefKind = "weapon";
    internal const string NotLoaded = "No loaded .wpn file or weapons.dat has this weapon.";

    /// <summary>What the game picks from for a random clone weapon.</summary>
    private static readonly string[] CloneWeapons = ["weapon_z6", "weapon_clonecarbine", "weapon_clonerifle"];

    internal static bool IsClass(string token) => token.StartsWith("weapon_", StringComparison.OrdinalIgnoreCase);

    private static bool IsBuiltIn(string token) => token.StartsWith("WP_", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("NULL", StringComparison.OrdinalIgnoreCase);

    /// <summary>The game compares names with every loaded class, whatever they start with. Only the
    /// item tag, an <c>enum</c>, has to start with weapon_.</summary>
    private static bool CanBeClass(FieldTemplate field, string token) =>
        IsClass(token) || field.Type != "enum" && !IsBuiltIn(token);

    /// <summary>True when a field also takes this token as the class of a loaded weapon.</summary>
    internal static bool Accepts(FieldTemplate field, string token, GameKind? game) =>
        field.RefKind == RefKind && field.IsReferenceForGame(game?.TemplateId()) && CanBeClass(field, token);

    /// <summary>A warning for an accepted class without the usual prefix, which is often a typing mistake.</summary>
    internal static ValidationIssue? UnusualClass(string fieldKey, string token) => IsClass(token) ? null
        : new ValidationIssue(fieldKey, $"'{token}' does not start with 'weapon_'. It only works if a loaded weapon has exactly this Weapon Class.", DiagnosticCodes.UnusualWeaponClass, false);

    /// <summary>The class behind a built-in token, or null for other tokens.</summary>
    internal static string? StockClass(string token) => token.ToUpperInvariant() switch
    {
        "WP_NONE" or "WP_CLONERANDOM" => null,
        "WP_CONCUSSION" => "weapon_concussion_rifle",
        "WP_RAPID_FIRE_CONC" => "weapon_rapid_concussion",
        var name when name.StartsWith("WP_", StringComparison.Ordinal) => "weapon_" + name[3..].ToLowerInvariant(),
        _ => null
    };

    /// <summary>The weapon classes that a token of a list field stands for.</summary>
    internal static IReadOnlyList<string> Classes(FieldTemplate field, string token) =>
        IsClass(token) || !CanBeClass(field, token) ? Classes(token) : [token];

    private static IReadOnlyList<string> Classes(string token)
    {
        if (token.Equals("WP_CLONERANDOM", StringComparison.OrdinalIgnoreCase)) return CloneWeapons;
        if (IsClass(token)) return token.Equals("weapon_none", StringComparison.OrdinalIgnoreCase) ? [] : [token];
        return StockClass(token) is { } stock ? [stock] : [];
    }

    /// <summary>As <see cref="Classes"/>, for the NPC_Weapon key of a map's spawner. Only there does
    /// the game also read weapon_clonerandom as a random choice.</summary>
    internal static IReadOnlyList<string> SpawnerClasses(string token) =>
        token.Equals("weapon_clonerandom", StringComparison.OrdinalIgnoreCase) ? CloneWeapons
        : IsClass(token) || IsBuiltIn(token) ? Classes(token) : token.Length > 0 ? [token] : [];

    /// <summary>The options of a list field: its enum values, then the classes in its current value
    /// and those of loaded weapons. Weapons that already have a built-in token are not repeated.</summary>
    internal static IReadOnlyList<EnumValue> Options(
        FieldTemplate field, string value, EnumDataService enums, AssetIndex? assets)
    {
        var values = enums.GetEnum(field.EnumRef)?.Values ?? [];
        if (assets == null || field.RefKind != RefKind || !field.IsReferenceForGame(enums.Game?.TemplateId())) return values;

        var options = values.ToList();
        var known = values.Select(v => v.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var loaded = assets.GetNames(AssetKind.Weapon);
        var stock = enums.GetEnum("swgl_weapon_classes");
        foreach (string token in value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!CanBeClass(field, token) || !known.Add(token)) continue;
            bool exists = loaded.Contains(token, StringComparer.OrdinalIgnoreCase) || stock?.Contains(token) == true;
            options.Add(exists ? Loaded(token)
                : new EnumValue(token, token + " (not loaded)", NotLoaded));
        }

        known.UnionWith(values.Select(v => StockClass(v.Value)).OfType<string>());
        options.AddRange(loaded.Where(name => CanBeClass(field, name) && known.Add(name)).Select(Loaded));
        return options;

        static EnumValue Loaded(string name) => new(name, name, "Weapon class from a .wpn file or weapons.dat.");
    }
}
