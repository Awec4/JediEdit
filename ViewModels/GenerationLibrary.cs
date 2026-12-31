using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using JediEdit.Services;

namespace JediEdit.ViewModels;

public sealed partial class MainViewModel
{
    internal IEnumerable<GenerationPreset> SavedGenerators(Guid? scope, string format) =>
        Settings.Generators.Where(g => g?.Preset is { Version: 1, Rules: not null, Name: not null } && g.Preset.Format == format && g.ProfileId == scope).Select(g => g.Preset);

    internal string? SaveGenerator(Guid? scope, GenerationPreset? original, GenerationPreset? replacement)
    {
        if (scope != null && scope != ActiveProfileSettings?.Id) return "The profile changed. Reopen presets.";
        var old = Settings.Generators;
        var next = old.ToList();
        if (original != null && next.RemoveAll(g => g?.ProfileId == scope && ReferenceEquals(g?.Preset, original)) != 1)
            return "This preset no longer exists.";
        if (replacement != null)
        {
            if (next.Any(g => g?.ProfileId == scope && g?.Preset?.Format == replacement.Format &&
                string.Equals(g.Preset.Name, replacement.Name, StringComparison.OrdinalIgnoreCase)))
                return "A preset already has that name in this scope.";
            next.Add(new(scope, replacement));
        }
        Settings.Generators = next.ToArray();
        bool saved = false;
        try { saved = _settingsSaver(Settings); }
        finally { if (!saved) Settings.Generators = old; }
        return saved ? null : "Could not save generation presets.";
    }
}

public sealed partial class ClassRandomizer
{
    private static readonly JsonSerializerOptions Exchange = new()
    {
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter<Inclusion>() }
    };

    internal static string Export(GenerationPreset preset) => JsonSerializer.Serialize(preset, Exchange);

    internal GenerationPreset Import(string json)
    {
        var preset = ParsePreset(json);
        ValidatePreset(preset);
        return preset;
    }

    internal static GenerationPreset ParsePreset(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("Version", out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int number) || number != 1)
            throw new ArgumentException("Expected generation preset version 1.");
        var result = JsonSerializer.Deserialize<GenerationPreset>(json, Exchange)!;
        if (!result.HasValidStructure())
            throw new ArgumentException("A field, range or ability is missing.");
        return result;
    }

    internal string[] AbilityNames(RandomField field) =>
        field.Powers ? _powers : field.Numeric ? field.Choices : [];

    internal void UpdateRule(GenerationPreset preset, RandomField field, string? minimum, string? maximum,
        string? step, string? chance, string? token, string? weight, Inclusion mode)
    {
        decimal Number(string? text) => decimal.Parse(text ?? "", NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        var rule = preset.Rules.GetValueOrDefault(field.Id) ?? new();
        rule = rule with { Minimum = Number(minimum), Maximum = Number(maximum), Step = Number(step) };
        double probability = (double)Number(chance);
        if (token != null)
        {
            var pool = rule.Choices?.ToList() ?? AbilityNames(field).Select(t => new AbilityChoice(t)).ToList();
            int index = pool.FindIndex(c => c.Token == token);
            var updated = new AbilityChoice(token, (double)Number(weight), mode, probability,
                index >= 0 ? pool[index].ExclusiveGroup : null);
            if (index < 0) pool.Add(updated);
            else pool[index] = updated;
            rule = rule with { Choices = pool.ToArray() };
        }
        else rule = rule with { Probability = probability };
        preset.Rules[field.Id] = rule;
        ValidatePreset(preset);
    }

    internal GenerationPreset Capture(string name)
    {
        var rules = new Dictionary<string, SamplingRule>();
        foreach (var row in AllFields.Where(f => f.Selected))
        {
            var rule = Preset?.Rules.GetValueOrDefault(row.Id) ?? new();
            rules.Add(row.Id, rule with
            {
                Minimum = decimal.Parse(row.Minimum, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture),
                Maximum = decimal.Parse(row.Maximum, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture),
                Step = decimal.Parse(row.Step, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture)
            });
        }
        return new(name, rules, Format: Format, Seed: int.Parse(Seed, CultureInfo.InvariantCulture),
            LevelMin: LevelMin, LevelMax: LevelMax, AllowAll: AllowAll, Side: Side, Cap: Cap);
    }

    internal IEnumerable<GenerationPreset> Starters()
    {
        if (IsSiege)
        {
            yield return new("Infantry", new()
            {
                ["maxhealth"] = new(5, Minimum: 100, Maximum: 150)
            }, Format: Format);
            yield return new("Heavy", new()
            {
                ["maxhealth"] = new(10, Minimum: 150, Maximum: 250),
                ["maxarmor"] = new(10, Minimum: 100, Maximum: 200)
            }, Format: Format);
        }
        if (!IsMbch) yield break;
        string[] Pool(string id) => AllFields.FirstOrDefault(f => f.Id == id)?.Choices ?? [];
        yield return GenerationPreset.Duelist(Pool("attributes"));
        yield return new("Marksman", new()
        {
            ["weapons"] = new(Choices: Pool("weapons").Select(t => new AbilityChoice(t,
                t is "WP_DISRUPTOR" or "WP_BLASTER" ? 20 : 1)).ToArray(), Minimum: 1, Maximum: 2)
        });
        yield return new("Tank", new()
        {
            ["maxhealth"] = new(10, Minimum: 150, Maximum: 250),
            ["maxarmor"] = new(10, Minimum: 100, Maximum: 200)
        });
        yield return new("Support", new()
        {
            ["forcepool"] = new(5, Minimum: 80, Maximum: 120),
            ["forcepowers"] = new(Choices: _powers.Select(t => new AbilityChoice(t,
                t.Contains("HEAL", StringComparison.OrdinalIgnoreCase) ? 25 : 1)).ToArray(), Minimum: 1, Maximum: 3)
        });
    }

    internal void ValidatePreset(GenerationPreset preset)
    {
        if (preset.Version != 1 || preset.Format != Format || !preset.HasValidStructure() ||
            preset.Rules is not { Count: > 0 }) throw new ArgumentException("Check preset name, version, format and field selection.");
        if (preset.LevelMin == null || preset.LevelMax == null || preset.Side == null)
            throw new ArgumentException("Missing Force settings.");
        var test = _form.CreateRandomizer();
        foreach (var (key, rule) in preset.Rules)
        {
            var row = test.AllFields.FirstOrDefault(f => f.Id == key);
            if (row == null || rule == null || rule.Choices != null && AbilityNames(row).Length == 0 ||
                !row.Numeric && (rule.Ranges != null || rule.Step != 1 || rule.Probability != 1))
                throw new ArgumentException($"Incompatible field or choices: {key}.");
        }
        test.LoadPreset(preset);
        if (test.HasScore && !(!test.IsMbch && string.IsNullOrWhiteSpace(test.Cap)) && !int.TryParse(test.Cap, out _))
            throw new ArgumentException("Check the power cap.");
        foreach (var row in test.AllFields.Where(f => f.Selected)) test.Compile(row);
    }

    internal void LoadPreset(GenerationPreset preset)
    {
        Preset = preset;
        Seed = preset.Seed.ToString(CultureInfo.InvariantCulture);
        LevelMin = preset.LevelMin;
        LevelMax = preset.LevelMax;
        AllowAll = preset.AllowAll;
        Side = preset.Side;
        Cap = preset.Cap ?? (IsMbch ? CurrentScore?.ToString(CultureInfo.InvariantCulture) ?? "" : "");
        foreach (var row in AllFields)
        {
            row.Selected = preset.Rules.TryGetValue(row.Id, out var rule);
            if (rule == null) continue;
            row.Minimum = rule.Minimum?.ToString(CultureInfo.InvariantCulture) ?? row.DefaultMinimum;
            row.Maximum = rule.Maximum?.ToString(CultureInfo.InvariantCulture) ?? row.DefaultMaximum;
            row.Step = rule.Step.ToString(CultureInfo.InvariantCulture);
        }
    }
}
