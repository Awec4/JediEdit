using System;

namespace JediEdit.Services;

internal static class WeaponPower
{
    internal static readonly PowerComponentDefinition[] Definitions =
    [
        new("damagePerSecond", "Main damage per second", PowerComponentKind.StatFloat, .2, 1000, 0),
        new("energypershot", "Shots per ammo unit", PowerComponentKind.StatFloat, 10, 1, 0),
        new("spread", "Accuracy (1 / (1 + spread))", PowerComponentKind.StatFloat, 10, 1, 0)
    ];

    internal static int? Score(WeaponAttack attack, PowerProfile? profile, Action<string, double, bool>? report = null)
    {
        if (attack.DamagePerSecond is not double rate) return null;
        if (profile?.Format != "wpn") profile = PowerProfile.ForFormat("wpn");
        double total = 0;
        foreach (var definition in Definitions)
        {
            var setting = profile.EffectiveComponent(definition);
            double? units = definition.Id switch
            {
                "energypershot" => 1 / attack.Energy.Value,
                "spread" => 1 / (1 + attack.Spread.Value),
                _ => rate
            };
            double contribution = Math.Min(units ?? 0, setting.Cap ?? double.PositiveInfinity) * setting.Weight;
            total += contribution;
            report?.Invoke(definition.Id, contribution, units == null);
        }
        return PowerEstimate.RoundScore(total);
    }
}
