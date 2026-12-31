using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services;

public sealed record WeaponValue(double? Value, string Source)
{
    public string Display => Value.HasValue ? $"{Value:G} ({Source})" : $"– ({Source})";
}

public sealed record WeaponAttack(WeaponValue Damage, WeaponValue FireTime, WeaponValue Energy, WeaponValue Spread)
{
    public double? DamagePerSecond => PowerEstimate.DamagePerSecond(Damage.Value, FireTime.Value);
    public string RateText => DamagePerSecond?.ToString("0.##", CultureInfo.CurrentCulture) ?? "–";
}

/// <summary>Immutable profile winners for main attacks. Workers can resolve a detached preview
/// against this snapshot without reading any other live documents.</summary>
public sealed class WeaponCatalog
{
    private sealed record Definition(string Name, string Base, string?[] Values);
    private readonly Dictionary<string, Definition> _winners = new(StringComparer.OrdinalIgnoreCase);
    private static readonly string[] Keys = ["damage", "fireTime", "energypershot", "spread"];
    public static WeaponCatalog Empty { get; } = new([]);

    internal static bool IsSource(GameFile file) => file.Extension == ".wpn" || KnownFormats.IsWeaponData(file.EntryPath);

    internal WeaponCatalog(IEnumerable<GameFile> files)
    {
        var entries = new List<GameEntry>();
        foreach (var source in files)
        {
            if (source.IsUnavailable) { entries.Add(new GameEntry(source)); continue; }
            // Only this detached parse treats named attacks in weapons.dat as blocks.
            var file = source.Snapshot(namedAttacks: source.Extension == ".dat");
            entries.AddRange(GameEntry.ForBlocks(file, includeEmpty: true, includeAnonymous: true));
        }
        DuplicateResolver.ResolvePaths(entries);
        foreach (var group in entries.Where(e => !e.IsShadowed && e.BlockIndex >= 0)
            .GroupBy(e => AssetReferences.WeaponClass(e.ResolveBlock()), StringComparer.OrdinalIgnoreCase))
        {
            if (group.Key == null || AssetReferences.FindEntry(group, new(WeaponNames.RefKind, group.Key)) is not { } winner)
                continue;
            var block = winner.ResolveBlock();
            if (block != null) _winners[group.Key] = Read(block);
        }
    }

    private static Definition Read(FaBlockToken block)
    {
        var main = block.Children.OfType<FaBlockToken>().LastOrDefault(b =>
            b.Key.Equals("attackDefinition", StringComparison.OrdinalIgnoreCase) &&
            b.HeaderValue.Equals("main", StringComparison.OrdinalIgnoreCase));
        return new(AssetReferences.WeaponClass(block) ?? "local",
            FaDocument.FindEffective(block.Children, "baseweapon", true)?.Value.Trim() ?? "",
            Keys.Select(key => main == null ? null : FaDocument.FindEffective(main.Children, key, true)?.Value).ToArray());
    }

    public WeaponAttack Resolve(FaBlockToken block) => Resolve(Read(block));

    internal WeaponAttack Preview(string name, string parent, Func<string, string?> value) =>
        Resolve(new Definition(name, parent.Trim(), Keys.Select(value).ToArray()));

    private WeaponAttack Resolve(Definition current)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var values = new WeaponValue?[Keys.Length];
        string reason = "omitted";
        while (true)
        {
            if (!visited.Add(current.Name)) { reason = $"cycle at {current.Name}"; break; }
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i] != null || string.IsNullOrWhiteSpace(current.Values[i])) continue;
                bool valid = double.TryParse(current.Values[i], Keys[i] == "spread" ? NumberStyles.Float : NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out double n) && double.IsFinite(n) && n >= 0 &&
                    (Keys[i] == "spread" || n <= int.MaxValue);
                if (!valid) values[i] = new(null, $"invalid in {current.Name}");
                else if (n > 0) values[i] = new(n, current.Name);
            }
            if (values.All(v => v != null) || current.Base.Length == 0) break;
            if (!_winners.TryGetValue(current.Base, out var parent)) { reason = $"missing base {current.Base}"; break; }
            current = parent;
        }
        WeaponValue missing = new(null, reason);
        return new(values[0] ?? missing, values[1] ?? missing, values[2] ?? missing, values[3] ?? missing);
    }
}
