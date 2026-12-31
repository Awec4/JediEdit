using System;
using System.Collections.Generic;
using System.Linq;

namespace JediEdit.Services;

/// <summary>How PowerEstimate computes one component's contribution.</summary>
public enum PowerComponentKind
{
    /// <summary>Integer stat field value, capped, times the weight (maxhealth, maxarmor, forcepool).</summary>
    Stat,

    /// <summary>Float stat field value, capped, times the weight (forceregen — kept in float
    /// arithmetic to stay bit-compatible with the pre-M11 formula).</summary>
    StatFloat,

    /// <summary>Pipe-token count, capped, times the weight (weapons, holdables, powerups, classflags).</summary>
    Count,

    /// <summary>Per-token level (missing level uses DefaultLevel), capped per token, times the
    /// weight (forcepowers, attributes).</summary>
    Levels,

    /// <summary>(multiplier value − 1) times the weight (APmultiplier, BPmultiplier).</summary>
    Multiplier
}

/// <summary>
/// One known power-heuristic component: fixed identity/kind plus the default
/// weight, cap and default level that reproduce the pre-M11 hard-coded scores.
/// </summary>
public sealed record PowerComponentDefinition(
    string Id,
    string Label,
    PowerComponentKind Kind,
    double Weight,
    double? Cap,
    int DefaultLevel);

/// <summary>
/// Catalog of every tunable component (M11), in computation order. The order
/// matters: PowerEstimate sums the contributions sequentially, so it must match
/// the pre-M11 statement order for golden equality.
/// </summary>
public static class PowerComponentCatalog
{
    public static readonly IReadOnlyList<PowerComponentDefinition> Definitions =
    [
        new("maxhealth", "Max health", PowerComponentKind.Stat, 0.10, 500, 0),
        new("maxarmor", "Max armor", PowerComponentKind.Stat, 0.08, 400, 0),
        new("forcepool", "Force pool", PowerComponentKind.Stat, 0.20, 300, 0),
        new("forceregen", "Force regen", PowerComponentKind.StatFloat, 10, 10, 0),
        new("weapons", "Weapons (per entry)", PowerComponentKind.Count, 12, null, 0),
        new("holdables", "Holdables (per entry)", PowerComponentKind.Count, 6, null, 0),
        new("powerups", "Powerups (per entry)", PowerComponentKind.Count, 4, null, 0),
        new("forcepowers", "Force powers (per level)", PowerComponentKind.Levels, 14, null, 3),
        new("attributes", "Attributes (per level)", PowerComponentKind.Levels, 8, null, 1),
        new("classflags", "Class flags (per entry)", PowerComponentKind.Count, 5, null, 0),
        new("APmultiplier", "AP multiplier (per +1)", PowerComponentKind.Multiplier, 30, null, 0),
        new("BPmultiplier", "BP multiplier (per +1)", PowerComponentKind.Multiplier, 25, null, 0),
    ];
}

/// <summary>User-tuned values for one component. A null cap means uncapped;
/// DefaultLevel is only used by <see cref="PowerComponentKind.Levels"/> components.</summary>
public sealed class PowerComponentSetting
{
    public double Weight { get; set; }

    public double? Cap { get; set; }

    public int DefaultLevel { get; set; }
}

/// <summary>
/// User-editable power heuristic weights (M11). Serialized in settings.json
/// under PowerProfiles.mbch. Missing or corrupt values fall back to the catalog defaults,
/// which reproduce the pre-M11 hard-coded scores exactly.
/// </summary>
public sealed class PowerProfile
{
    public const int DefaultSlotsPerArchetype = 15;
    public const int DefaultMaxArchetypes = 3;

    public string Format { get; set => field = value?.TrimStart('.').ToLowerInvariant() ?? "mbch"; } = "mbch";
    internal IReadOnlyList<PowerComponentDefinition> Definitions =>
        Format switch
        {
            "scl" => SiegePower.Definitions,
            "npc" => CombatPower.Npc,
            "veh" => CombatPower.Vehicle,
            "wpn" => WeaponPower.Definitions,
            _ => PowerComponentCatalog.Definitions
        };

    public static PowerProfile ForFormat(string format)
    {
        var profile = new PowerProfile { Format = format };
        profile.Components = Defaults(profile.Definitions);
        return profile;
    }

    public static PowerProfile Siege() => ForFormat("scl");

    public Dictionary<string, PowerComponentSetting> Components { get; set; } = CreateDefaultComponents();

    public int SlotsPerArchetype { get; set; } = DefaultSlotsPerArchetype;

    public int MaxArchetypes { get; set; } = DefaultMaxArchetypes;

    public static PowerProfile CreateDefault() => new();

    public static Dictionary<string, PowerComponentSetting> CreateDefaultComponents() =>
        Defaults(PowerComponentCatalog.Definitions);

    private static Dictionary<string, PowerComponentSetting> Defaults(IEnumerable<PowerComponentDefinition> definitions) =>
        definitions.ToDictionary(
            d => d.Id,
            d => new PowerComponentSetting { Weight = d.Weight, Cap = d.Cap, DefaultLevel = d.DefaultLevel },
            StringComparer.Ordinal);

    /// <summary>True when the setting holds sane values (finite, non-negative).</summary>
    public static bool IsValid(PowerComponentSetting? setting) =>
        setting != null &&
        double.IsFinite(setting.Weight) && setting.Weight >= 0 &&
        (setting.Cap is null || (double.IsFinite(setting.Cap.Value) && setting.Cap.Value >= 0)) &&
        setting.DefaultLevel >= 0;

    /// <summary>Values for a catalog component, falling back to the catalog
    /// defaults when the stored entry is missing or holds invalid values.
    /// Compute paths use this so a partially corrupt profile degrades
    /// component-by-component instead of throwing.</summary>
    public PowerComponentSetting EffectiveComponent(PowerComponentDefinition definition)
    {
        if (Components != null && Components.TryGetValue(definition.Id, out var setting) && IsValid(setting))
        {
            return setting!;
        }

        return new PowerComponentSetting
        {
            Weight = definition.Weight,
            Cap = definition.Cap,
            DefaultLevel = definition.DefaultLevel
        };
    }

    /// <summary>Repairs a deserialized profile in place: every known component
    /// gets valid values (corrupt ones reset to catalog defaults), unknown ids
    /// are dropped, and out-of-range slot/archetype bounds reset to defaults.</summary>
    public void Normalize()
    {
        var normalized = new Dictionary<string, PowerComponentSetting>(StringComparer.Ordinal);
        foreach (var definition in Definitions)
        {
            normalized[definition.Id] = EffectiveComponent(definition);
        }

        Components = normalized;
        SlotsPerArchetype = SlotsPerArchetype >= 1 ? SlotsPerArchetype : DefaultSlotsPerArchetype;
        MaxArchetypes = MaxArchetypes >= 1 ? MaxArchetypes : DefaultMaxArchetypes;
    }
}
