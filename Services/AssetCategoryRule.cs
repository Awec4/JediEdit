using System;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

internal readonly record struct AssetEvidence(AssetCategories Profile, string Path, string Name,
    string Primitive = "", string Field = "", string Value = "", string Resource = "",
    FaBlockToken? Block = null, bool Unclassified = true)
{
    internal string GraphicsPath => Path.IndexOf("/gfx/", StringComparison.Ordinal) is >= 0 and var i
        ? Path[(i + 1)..] : Path;

    internal string Folder { get; } = ModelFolder(Path);

    private static string ModelFolder(string path)
    {
        if (!path.StartsWith("models/", StringComparison.Ordinal)) return "";
        int end = path.IndexOf('/', 7);
        return end < 0 ? path[7..] : path[7..end];
    }
}

internal sealed class AssetCategoryRule
{
    private delegate bool Test(in AssetEvidence evidence);
    private readonly Test[] _when;
    private readonly Test[] _unless;
    internal BigInteger Tag { get; }
    internal string[]? Fields { get; }
    private readonly string[]? _filePrefixes;

    // A path prefix ending in a filename fragment can distinguish siblings.
    // Keep arbitrary rules (including exclusions) on the per-name path.
    internal bool SameForDirectory(ReadOnlySpan<char> directory)
    {
        if (_filePrefixes == null) return false;
        foreach (string prefix in _filePrefixes)
            if (prefix.AsSpan().StartsWith(directory, StringComparison.Ordinal)) return false;
        return true;
    }

    internal AssetCategoryRule(BigInteger tag, JsonElement when, JsonElement unless)
    {
        Tag = tag;
        _when = Compile(when);
        if (unless.ValueKind == JsonValueKind.Undefined && when.EnumerateObject().Count() == 1)
        {
            var condition = when.EnumerateObject().Single();
            if (condition.Name == "PathPrefix")
            {
                var prefixes = condition.Value.ValueKind == JsonValueKind.Array
                    ? condition.Value.EnumerateArray().Select(v => v.GetString()!) : [condition.Value.GetString()!];
                _filePrefixes = prefixes.Where(p => !p.EndsWith('/')).ToArray();
            }
            // In these directories the filename itself supplies the folder fact.
            else if (condition.Name is "ModelFolder" or "ModelFolderSuffix" ||
                condition.Name == "Fact" && condition.Value.GetString() == "mapFolder")
                _filePrefixes = ["models/"];
            else if (condition.Name == "Fact" && condition.Value.GetString() == "vehicleFolder")
                _filePrefixes = ["models/players/"];
        }
        _unless = unless.ValueKind == JsonValueKind.Undefined ? [] : Compile(unless);
        if (when.TryGetProperty("Field", out var field))
            Fields = field.ValueKind == JsonValueKind.Array
                ? field.EnumerateArray().Select(v => v.GetString()!).ToArray() : [field.GetString()!];
        else if (BlockOnly(when) && (unless.ValueKind == JsonValueKind.Undefined || BlockOnly(unless, exception: true)))
            Fields = [];
    }

    // These tests already ran on the primitive. Be conservative with custom
    // conditions that might match a field but not the enclosing block.
    private static bool BlockOnly(JsonElement conditions, bool exception = false) =>
        conditions.EnumerateObject().All(p => p.Name is "Primitive" or "NameEquals" or "NamePrefix" or "NameSuffix" or "NameContains"
            || !exception && p.Name == "Fact" && p.Value.GetString() == "primitive");

    internal bool Matches(in AssetEvidence evidence) =>
        All(_when, evidence) && (_unless.Length == 0 || !All(_unless, evidence));

    private static bool All(Test[] tests, in AssetEvidence evidence)
    {
        foreach (var test in tests)
            if (!test(evidence)) return false;
        return true;
    }

    private static Test[] Compile(JsonElement conditions)
    {
        if (conditions.ValueKind != JsonValueKind.Object) throw new JsonException("Expected a condition object.");
        var tests = conditions.EnumerateObject().Select(CompileTest).ToArray();
        return tests.Length > 0 ? tests : throw new JsonException("Empty rule condition.");
    }

    private static Test CompileTest(JsonProperty property)
    {
        string key = property.Name;
        var value = property.Value;
        if (key == "Fact")
        {
            string fact = value.GetString() ?? "";
            if (fact is not ("vehicleFolder" or "mapFolder" or "mapProp" or "lightmap" or "terrainMask"
                or "hasMuzzleSibling" or "hasSaberSibling" or "primitive" or "unclassified" or "vehicleModel" or "bounce" or "useModel"))
                throw new JsonException($"Unknown fact '{fact}'.");
            return (in AssetEvidence e) => e.Profile.HasFact(fact, e);
        }

        string[] values = value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Select(v => v.GetString() ?? "").ToArray() : [value.GetString() ?? ""];
        if (values.Length == 0 || values.Any(string.IsNullOrWhiteSpace))
            throw new JsonException($"Expected non-empty strings for {key}.");

        Func<string, bool> match;
        if (key is "NameRegex" or "PathRegex")
        {
            if (values.Length != 1) throw new JsonException("Expected one regular expression.");
            var regex = new Regex(values[0], RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
                TimeSpan.FromMilliseconds(100));
            match = input =>
            {
                try { return regex.IsMatch(input); }
                catch (RegexMatchTimeoutException) { return false; }
            };
        }
        else if (key.EndsWith("Prefix", StringComparison.Ordinal))
            match = input =>
            {
                foreach (string v in values) if (input.StartsWith(v, StringComparison.Ordinal)) return true;
                return false;
            };
        else if (key.EndsWith("Suffix", StringComparison.Ordinal))
            match = input =>
            {
                foreach (string v in values) if (input.EndsWith(v, StringComparison.Ordinal)) return true;
                return false;
            };
        else if (key.EndsWith("Contains", StringComparison.Ordinal))
            match = input =>
            {
                foreach (string v in values) if (input.Contains(v, StringComparison.Ordinal)) return true;
                return false;
            };
        else
            match = values.ToHashSet(StringComparer.Ordinal).Contains;

        return key switch
        {
            "PathEquals" or "PathPrefix" or "PathSuffix" or "PathRegex" => (in AssetEvidence e) => match(e.Path),
            "NameEquals" or "NamePrefix" or "NameSuffix" or "NameContains" or "NameRegex" => (in AssetEvidence e) => match(e.Name),
            "GraphicsPrefix" => (in AssetEvidence e) => match(e.GraphicsPath),
            "ModelFolder" or "ModelFolderSuffix" => (in AssetEvidence e) => match(e.Folder),
            "Primitive" => (in AssetEvidence e) => match(e.Primitive),
            "Field" => (in AssetEvidence e) => match(e.Field),
            "ValueEquals" or "ValuePrefix" or "ValueContains" => (in AssetEvidence e) => match(e.Value),
            "ResourceEquals" or "ResourcePrefix" or "ResourceSuffix" or "ResourceContains" => (in AssetEvidence e) => match(e.Resource),
            _ => throw new JsonException($"Unknown condition '{key}'.")
        };
    }
}
