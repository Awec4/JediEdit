using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace JediEdit.Services;

internal sealed record PlayCheck(string Variant, string Pose, string Status, string Expected, string Observed, string Evidence);
internal sealed record PlayerNotes(string Character, string Build, string Integration, string Stage,
    string NextAction, List<string> Problems, List<PlayCheck> Matrix)
{
    private static readonly string[] Cases = ["spawn", "respawn", "movement", "weapon use", "damage", "death", "distance", "team changes"];
    public bool Complete => Problems.Count == 0 && Matrix.Count > 0 && Matrix.All(c => c.Status == "passed");

    internal static PlayerNotes Read(string path)
    {
        using var file = File.OpenRead(path);
        var bytes = FileService.ReadBounded(file, "run note", 1024 * 1024);
        using var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: true);
        return Check(reader.ReadToEnd());
    }

    internal static PlayerNotes Check(string text)
    {
        if (text.Length > 1024 * 1024) throw new InvalidDataException("Player note exceeds 1 MiB.");
        text = text.TrimStart('\uFEFF').TrimStart();
        JsonObject root;
        try
        {
            root = text.StartsWith('{')
                ? JsonNode.Parse(text, documentOptions: new() { AllowDuplicateProperties = false })!.AsObject()
                : ReadGuideYaml(text);
        }
        catch (JsonException ex) { throw new InvalidDataException("Invalid JSON or duplicate player note field.", ex); }
        var problems = new List<string>();
        static string Scalar(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var s) ? s.Trim() : "";
        static string Field(JsonObject obj, string name) => Scalar(obj[name]);
        static bool Missing(string s) => s.ToLowerInvariant() is "" or "unknown" or "none" or "tbd";
        string Need(string key)
        {
            var value = Field(root, key);
            if (Missing(value)) problems.Add($"Missing {key}.");
            return value;
        }
        JsonArray List(string name)
        {
            if (root[name] is JsonArray values && values.Count > (name == "checks" ? 4096 : 64))
                throw new InvalidDataException($"Too many {name} entries.");
            if (root[name] is JsonArray { Count: > 0 } list) return list;
            problems.Add($"Missing {name}.");
            return [];
        }
        static string Mode(string value) => value.ToLowerInvariant() switch
        {
            "standalone player" => "standalone", "local replacement" => "replacement",
            "fa class" => "fa", var other => other
        };
        string character = Need("character"), build = Need("target_build"), mode = Mode(Need("integration"));
        string stage = Need("last_verified_stage"), next = Need("next_action");
        Need("reference_player");
        if (mode is not ("standalone" or "replacement" or "fa"))
            problems.Add("Choose standalone, replacement or FA before rigging.");
        foreach (var item in List("inputs"))
            foreach (var field in new[] { "file", "source", "allowed_use", "visible_details" })
                if (item is not JsonObject input || Missing(Field(input, field))) problems.Add($"Missing input {field}.");
        foreach (var key in new[] { "assumptions", "tool_versions" })
            if (List(key).Any(n => Missing(Scalar(n)))) problems.Add($"Incomplete {key}.");
        var variants = List("variants").Select(Scalar).ToArray();
        if (variants.Any(Missing) || variants.Distinct().Count() != variants.Length) problems.Add("Missing or duplicate variant.");
        if (variants.Any(v => v.Length > 256)) throw new InvalidDataException("Variant name exceeds 256 characters.");
        var entries = List("checks");
        var checks = entries.OfType<JsonObject>().ToList();
        if (checks.Count != entries.Count) problems.Add("Invalid check record.");
        var matrix = new List<PlayCheck>();
        foreach (var variant in variants.Distinct())
        foreach (var pose in Cases)
        {
            var hits = checks.Where(check => Field(check, "build") == build && Field(check, "variant") == variant &&
                (!check.ContainsKey("integration") || Mode(Field(check, "integration")) == mode) &&
                Field(check, "pose").Equals(pose, StringComparison.OrdinalIgnoreCase)).ToArray();
            var test = hits.LastOrDefault() ?? new JsonObject();
            string expected = Field(test, "expected"), observed = Field(test, "observed"), evidence = Field(test, "evidence");
            string status = Field(test, "status").ToLowerInvariant();
            if (hits.Length == 0) status = "untested";
            else if (status == "skipped") problems.Add($"{variant} · {pose} skipped.");
            else
            {
                if (Missing(expected) || Missing(observed) || Missing(evidence))
                {
                    status = "incomplete";
                    problems.Add($"{variant} · {pose} needs expected, observed and evidence.");
                }
                else if (!test.ContainsKey("status")) status = expected == observed ? "passed" : "review";
                else if (status is not ("passed" or "failed"))
                {
                    status = "review";
                    problems.Add($"{variant} · {pose} needs a status of passed, failed or skipped.");
                }
            }
            matrix.Add(new(variant, pose, status, expected, observed, evidence));
        }
        var pending = matrix.FirstOrDefault(c => c.Status != "passed");
        if (Missing(next)) next = pending == null ? "Complete the run note." : $"Verify {pending.Variant} · {pending.Pose}.";
        if (Missing(build) || Missing(mode)) next = "Identify the build and integration mode before rigging.";
        return new(character, build, mode, stage, next, problems, matrix);
    }

    // The guide uses scalar fields, inline scalar lists and lists of flat records.
    // Reject unsupported YAML rather than interpreting tags, aliases or merge keys.
    private static JsonObject ReadGuideYaml(string text)
    {
        var root = new JsonObject();
        JsonArray? list = null;
        bool records = false;
        JsonObject? record = null;
        static string Scalar(string value)
        {
            value = value.Trim();
            if (value.Length < 2 || value[0] is not ('"' or '\'')) return value;
            if (value[^1] != value[0]) throw new InvalidDataException("Unterminated quoted player note value.");
            return value[0] == '\'' ? value[1..^1].Replace("''", "'") : JsonSerializer.Deserialize<string>(value)!;
        }
        foreach (string raw in text.Split('\n'))
        {
            string line = WithoutComment(raw).TrimEnd();
            if (line.Length == 0 || line.Trim() == "---") continue;
            bool nested = char.IsWhiteSpace(line[0]);
            line = line.TrimStart();
            if (line.StartsWith("- "))
            {
                if (list == null) throw new InvalidDataException("Unexpected list item.");
                line = line[2..].Trim();
                if (!records) { list.Add(Scalar(line)); record = null; continue; }
                list.Add(record = new JsonObject());
                nested = true;
            }
            int split = line.IndexOf(':');
            if (split <= 0) throw new InvalidDataException("Expected a player note field.");
            string key = line[..split].Trim().Replace(' ', '_');
            string value = line[(split + 1)..].Trim();
            if ((nested ? record : root)?.ContainsKey(key) == true)
                throw new InvalidDataException($"Duplicate player note field '{key}'.");
            if (nested)
            {
                if (record == null) throw new InvalidDataException("Unexpected nested record.");
                record.Add(key, Scalar(value));
            }
            else
            {
                record = null;
                list = null;
                if (value == "" && key is ("inputs" or "variants" or "checks" or "tool_versions" or "assumptions")
                    || value.StartsWith('[') && value.EndsWith(']'))
                {
                    root.Add(key, list = new JsonArray());
                    records = key is "inputs" or "checks";
                    if (value.Length > 2)
                        foreach (string item in value[1..^1].Split(',')) list.Add(Scalar(item));
                }
                else root.Add(key, Scalar(value));
            }
        }
        return root;
    }

    private static string WithoutComment(string line)
    {
        char quote = '\0';
        bool scalarStart = true;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quote != '\0')
            {
                if (quote == '"' && c == '\\') i++;
                else if (quote == '\'' && c == '\'' && i + 1 < line.Length && line[i + 1] == '\'') i++;
                else if (c == quote) quote = '\0';
                continue;
            }
            if (c == '#' && (i == 0 || char.IsWhiteSpace(line[i - 1]))) return line[..i];
            if (char.IsWhiteSpace(c)) continue;
            if (scalarStart && c is '"' or '\'') quote = c;
            scalarStart = c is ':' or '[' or ',' || scalarStart && c == '-';
        }
        if (quote != '\0') throw new InvalidDataException("Unterminated quoted player note value.");
        return line;
    }
}
