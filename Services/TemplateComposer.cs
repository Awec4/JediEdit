using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace JediEdit.Services;

/// <summary>Expand authoring directives before binding to the existing runtime schema.</summary>
internal sealed class TemplateComposer(string root)
{
    private readonly Dictionary<string, JsonArray> _parts = new(StringComparer.Ordinal);
    private readonly HashSet<string> _activeBlocks = new(StringComparer.OrdinalIgnoreCase);

    public static FormatTemplate? Load(string path, JsonSerializerOptions options)
    {
        var composer = new TemplateComposer(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..")));
        var format = ReadObject(path);
        if (!format.ContainsKey("Fields"))
            format["Fields"] = new JsonArray();
        var fields = format["Fields"] as JsonArray ?? throw new JsonException("Expected Fields array.");
        if (format["Sections"] is JsonArray sections)
        {
            foreach (var section in sections)
            {
                if (section is not JsonObject obj)
                    throw new JsonException("Expected a section object.");
                if (obj["FieldsRef"] is JsonNode reference)
                    composer.AddSection(obj, ReadString(reference), fields);
            }
        }

        composer.Expand(fields, allowParts: true);
        if (composer._parts.Count != 0)
            throw new JsonException($"Unplaced section part: {composer._parts.Keys.First()}");
        return format.Deserialize<FormatTemplate>(options);
    }

    private static JsonObject ReadObject(string path) =>
        JsonNode.Parse(File.ReadAllText(path), new JsonNodeOptions { PropertyNameCaseInsensitive = true })
            as JsonObject ?? throw new JsonException($"Expected an object in {path}.");

    private static string ReadString(JsonNode node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text)
            ? text : throw new JsonException("Expected a string.");

    private JsonObject ReadFragment(string directory, string id)
    {
        if (!Regex.IsMatch(id, @"\A[A-Za-z0-9_-]+(?:/[A-Za-z0-9_-]+)*\z"))
            throw new JsonException($"Invalid template reference: {id}");
        var path = root;
        foreach (var segment in $"{directory}/{id}.json".Split('/'))
        {
            path = Path.Combine(path, segment);
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new JsonException($"Linked template path: {id}");
        }
        return ReadObject(path);
    }

    private void AddSection(JsonObject section, string id, JsonArray fields)
    {
        if (section.ContainsKey("Fields"))
            throw new JsonException("Choose either Fields or FieldsRef.");
        var fragment = ReadFragment("sections", id);
        var names = new JsonArray();
        section.Remove("FieldsRef");
        section["Fields"] = names;

        if (fragment["Groups"] is JsonObject groups && !fragment.ContainsKey("Fields"))
        {
            foreach (var (key, group) in groups)
            {
                if (group is not JsonArray part || !_parts.TryAdd($"{id}#{key}", part))
                    throw new JsonException($"Invalid group: {id}#{key}");
                Expand(part);
                foreach (var field in part)
                    names.Add(field!["Field"]!.GetValue<string>());
            }
        }
        else if (fragment["Fields"] is JsonArray simple && !fragment.ContainsKey("Groups"))
        {
            Expand(simple);
            foreach (var field in TakeFields(simple))
            {
                names.Add(field["Field"]!.GetValue<string>());
                fields.Add(field);
            }
        }
        else
            throw new JsonException($"Expected Fields or Groups in {id}.");
    }

    // A node can have only one parent. Detach before moving it into the resolved array.
    private static IEnumerable<JsonObject> TakeFields(JsonArray source)
    {
        var items = source.ToArray();
        source.Clear();
        foreach (var item in items)
            yield return item as JsonObject ?? throw new JsonException("Expected a field object.");
    }

    private void Expand(JsonArray fields, bool allowParts = false)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(JsonObject field)
        {
            if (field["Field"] is not JsonNode key || !names.Add(ReadString(key)))
                throw new JsonException($"Missing or duplicate field: {field["Field"]}");
            fields.Add(field);
        }

        foreach (var field in TakeFields(fields))
        {
            if (field["SectionPart"] is JsonNode part)
            {
                if (!allowParts || field.Count != 1 || !_parts.Remove(ReadString(part), out var group))
                    throw new JsonException($"Invalid section part: {part}");
                foreach (var item in TakeFields(group))
                    Add(item);
                continue;
            }

            if (field["FieldsRef"] is JsonNode reference)
            {
                string id = ReadString(reference);
                if (field.ContainsKey("Fields") || !_activeBlocks.Add(id))
                    throw new JsonException($"Conflicting or circular block reference: {id}");
                var fragment = ReadFragment("blocks", id);
                if (fragment["Fields"] is not JsonArray children)
                    throw new JsonException($"Missing Fields in {id}.");
                Expand(children);
                _activeBlocks.Remove(id);
                fragment.Remove("Fields");
                field.Remove("FieldsRef");
                field["Fields"] = children;
            }
            else if (field["Fields"] is JsonArray inline)
                Expand(inline);

            if (field.ContainsKey("Repeat"))
            {
                foreach (var copy in Repeat(field))
                    Add(copy);
                continue;
            }

            Add(field);
        }
    }

    private static IEnumerable<JsonObject> Repeat(JsonObject field)
    {
        if (field["Repeat"] is not JsonObject range || range["From"] is not JsonValue start ||
            range["To"] is not JsonValue end || !start.TryGetValue<int>(out int from) ||
            !end.TryGetValue<int>(out int to) || from < 0 || to < from || to - from >= 10000)
            throw new JsonException("Invalid Repeat range.");
        if (field["Field"] is not JsonNode name || !ReadString(name).Contains("{i}", StringComparison.Ordinal) ||
            field["Fields"] is JsonArray { Count: > 0 } ||
            field["Type"] is JsonNode type && !FieldTemplate.IsScalarType(ReadString(type)))
            throw new JsonException("Repeat requires a scalar field with {i} in its name.");

        field.Remove("Repeat");
        string[] keys = ["Field", "Label", "Description"];
        for (long i = from; i <= to; i++)
        {
            var copy = field.DeepClone().AsObject();
            string index = i.ToString(CultureInfo.InvariantCulture);
            foreach (string key in keys)
            {
                if (copy[key] is JsonNode text)
                    copy[key] = ReadString(text).Replace("{i}", index);
            }
            yield return copy;
        }
    }
}
