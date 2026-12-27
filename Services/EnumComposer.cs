using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace JediEdit.Services;

/// <summary>Resolve authoring shortcuts in list order before applying game filters.</summary>
internal sealed class EnumComposer(string root)
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };
    private readonly Dictionary<string, Fragment> _fragments = new(StringComparer.Ordinal);

    private sealed record Definition(string Id, string? Source, List<string>? Games,
        Entry[] Values, LabelRule[]? LabelRules);

    private sealed record Fragment(Entry[]? Values, Dictionary<string, Entry[]>? Groups, bool Incomplete);
    private sealed record Help(string? Description, EnumLevelDoc[]? Levels, bool Incomplete);
    private sealed record LabelRule(string Prefix, string ReplaceWith, string Case);

    private sealed class Entry
    {
        public string? ValuesRef { get; init; }
        public string? Value { get; init; }
        public string? Label { get; init; }
        public string? Description { get; init; }
        public string? DescribedBy { get; init; }
        public int? MaxRank { get; init; }
        public EnumLevelDoc[]? Levels { get; init; }
        public string[]? LevelEffects { get; init; }
        public string[]? Games { get; init; }
        public string? Mode { get; init; }
        public SpecialBinding? SpecialBinding { get; init; }
        public string[]? DefaultSpecials { get; init; }
        public string[]? DefaultMeleeSpecials { get; init; }
        public string? DefaultResource { get; init; }
        public ResourceRegen? Regeneration { get; init; }
    }

    private static T Read<T>(string path) where T : class
    {
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<T>(stream, Options) ?? throw new JsonException($"Empty file: {path}");
    }

    public EnumData Load(string path)
    {
        var source = Read<Definition>(path);
        if (string.IsNullOrWhiteSpace(source.Id) || source.Values == null)
            throw new JsonException("Expected an enum Id and Values.");
        var rules = source.LabelRules ?? [];
        foreach (var rule in rules)
        {
            if (rule == null || string.IsNullOrEmpty(rule.Prefix) || rule.ReplaceWith == null || rule.Case != "title")
                throw new JsonException("Expected Prefix, ReplaceWith and title case.");
        }

        var values = new List<EnumValue>(source.Values.Length);
        var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var active = new HashSet<string>(StringComparer.Ordinal);
        Expand(source.Values);
        return new EnumData
        {
            Id = source.Id, Source = source.Source, Games = source.Games, Values = values.AsReadOnly()
        };

        void Expand(Entry[] entries, bool incomplete = false)
        {
            foreach (var entry in entries)
            {
                if (entry == null)
                    throw new JsonException("Expected an enum value.");
                if (entry.ValuesRef is string reference)
                {
                    if (entry.Value != null || entry.Label != null || entry.Description != null ||
                        entry.DescribedBy != null || entry.MaxRank != null || entry.Levels != null || entry.LevelEffects != null ||
                        entry.Games != null || entry.Mode != null ||
                        entry.SpecialBinding != null || entry.DefaultSpecials != null ||
                        entry.DefaultMeleeSpecials != null || entry.DefaultResource != null || entry.Regeneration != null)
                        throw new JsonException($"ValuesRef must stand alone: {reference}");
                    if (!active.Add(reference) || active.Count > 64)
                        throw new JsonException($"Circular or too deeply nested ValuesRef: {reference}");
                    var part = Resolve(reference);
                    Expand(part.Entries, incomplete || part.Incomplete);
                    active.Remove(reference);
                    continue;
                }

                if (string.IsNullOrEmpty(entry.Value) || !tokens.Add(entry.Value))
                    throw new JsonException($"Missing or duplicate enum token: {entry.Value}");
                ValidateSpecials(entry);
                ValidateRegeneration(entry);
                var help = entry.DescribedBy is string source
                    ? Describe(entry, source)
                    : new Help(entry.Description, Levels(entry), incomplete);
                var label = entry.Label ?? GenerateLabel(entry.Value, rules);
                values.Add(new EnumValue(entry.Value, label, help.Description, entry.MaxRank,
                    help.Levels, entry.Games, entry.Mode)
                {
                    IsIncomplete = incomplete || help.Incomplete,
                    SpecialBinding = entry.SpecialBinding,
                    DefaultSpecials = entry.DefaultSpecials,
                    DefaultMeleeSpecials = entry.DefaultMeleeSpecials,
                    DefaultResource = entry.DefaultResource,
                    Regeneration = entry.Regeneration
                });
            }
        }
    }

    private (Entry[] Entries, bool Incomplete) Resolve(string reference)
    {
        int separator = reference.IndexOf('#');
        string id = separator < 0 ? reference : reference[..separator];
        var fragment = LoadFragment(id);
        if (separator < 0 && fragment.Values != null)
            return (fragment.Values, fragment.Incomplete);
        if (separator >= 0 && separator < reference.Length - 1 && fragment.Groups != null &&
            fragment.Groups.TryGetValue(reference[(separator + 1)..], out var entries) && entries != null)
            return (entries, fragment.Incomplete);
        throw new JsonException($"Missing enum value group: {reference}");
    }

    private Fragment LoadFragment(string id)
    {
        if (!_fragments.TryGetValue(id, out var fragment))
        {
            var path = TemplateComposer.FragmentPath(root, "enum-values", id);
            fragment = Read<Fragment>(path);
            if ((fragment.Values == null) == (fragment.Groups == null))
                throw new JsonException($"Expected either Values or Groups in {id}.");
            _fragments.Add(id, fragment);
        }
        return fragment;
    }

    /// <summary>Find the value in another list whose help text applies to <paramref name="entry"/> too.</summary>
    private Help Describe(Entry entry, string source)
    {
        if (entry.Description != null || entry.Levels != null || entry.LevelEffects != null)
            throw new JsonException($"DescribedBy replaces the description and levels of {entry.Value}.");
        int separator = source.IndexOf('#');
        if (separator > 0)
        {
            var fragment = LoadFragment(source[..separator]);
            string token = source[(separator + 1)..];
            // Lists elsewhere in the fragment may be malformed, so skip their nulls.
            var match = (fragment.Values ?? fragment.Groups!.Values.SelectMany(group => group ?? []))
                .FirstOrDefault(value => value?.Value == token);
            if (match?.Description != null)
            {
                var levels = Levels(match);
                if (entry.MaxRank is { } maxRank)
                    levels = levels?.Where(level => level.Level <= maxRank).ToArray();
                return new Help(match.Description, levels, fragment.Incomplete);
            }
        }
        throw new JsonException($"Missing description source for {entry.Value}: {source}");
    }

    private static string GenerateLabel(string token, LabelRule[] rules)
    {
        foreach (var rule in rules)
        {
            if (token.StartsWith(rule.Prefix, StringComparison.Ordinal))
            {
                string words = token[rule.Prefix.Length..].Replace('_', ' ').ToLowerInvariant();
                return rule.ReplaceWith + CultureInfo.InvariantCulture.TextInfo.ToTitleCase(words);
            }
        }
        return token;
    }

    private static void ValidateSpecials(Entry entry)
    {
        if (entry.SpecialBinding is { } binding &&
            (binding.Specials is not { Count: > 0 } || binding.Specials.Any(string.IsNullOrWhiteSpace) ||
             binding.Unless?.Any(u => u == null || (u.Class == null && u.Attribute == null)) == true))
            throw new JsonException($"Invalid SpecialBinding for {entry.Value}.");
        if (new[] { entry.DefaultSpecials, entry.DefaultMeleeSpecials }.Any(defaults =>
                defaults != null && (defaults.Length > 4 || defaults.Any(string.IsNullOrWhiteSpace))))
            throw new JsonException($"Invalid default specials for {entry.Value}.");
        if (entry.DefaultMeleeSpecials != null && entry.DefaultSpecials == null)
            throw new JsonException($"DefaultMeleeSpecials needs DefaultSpecials for {entry.Value}.");
    }

    private static void ValidateRegeneration(Entry entry)
    {
        if (entry.Regeneration is { } regen &&
            (regen.IntervalMs <= 0 || regen.Rates is not { Count: > 0 } ||
             regen.Rates.Any(r => r?.Amounts is not { Count: 1 or 4 }) ||
             regen.Rates.DistinctBy(r => r.State).Count() != regen.Rates.Count ||
             regen.RankAttributes?.Any(string.IsNullOrWhiteSpace) == true))
            throw new JsonException($"Invalid Regeneration for {entry.Value}.");
    }

    private static EnumLevelDoc[]? Levels(Entry entry)
    {
        if (entry.LevelEffects == null)
            return entry.Levels;
        if (entry.Levels != null || entry.LevelEffects.Any(effect => effect == null))
            throw new JsonException($"Invalid LevelEffects for {entry.Value}.");
        return entry.LevelEffects.Select((effect, i) => new EnumLevelDoc(i + 1,
            "Level " + (i + 1).ToString(CultureInfo.InvariantCulture), effect, 0)).ToArray();
    }
}
