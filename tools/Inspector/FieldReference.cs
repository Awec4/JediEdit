using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using JediEdit.Services;

internal static class FieldReference
{
    private static readonly JsonSerializerOptions Compact = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault };

    internal static void WritePages(string root, string output)
    {
        var pages = Pages(root).ToDictionary(p => p.Name, p => p.Text, StringComparer.OrdinalIgnoreCase);
        Directory.CreateDirectory(output);
        foreach (var (file, content) in pages)
            File.WriteAllText(Path.Combine(output, file), content);

        // The output directory may also contain hand-written Markdown.
        foreach (var path in Directory.EnumerateFiles(output, "*.md"))
        {
            if (pages.ContainsKey(Path.GetFileName(path))) continue;
            using (var reader = File.OpenText(path))
            {
                if (reader.ReadLine() != $"# {Path.GetFileNameWithoutExtension(path)} field reference" ||
                    reader.ReadLine() != "" ||
                    reader.ReadLine()?.StartsWith("Repeated scalar keys use the **", StringComparison.Ordinal) != true)
                    continue;
            }
            File.Delete(path);
        }
    }

    internal static IEnumerable<(string Name, string Text)> Pages(string root)
    {
        var directory = Path.Combine(root, "enums");
        var links = Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal).GroupBy(
            path => JsonSerializer.Deserialize<EnumData>(File.ReadAllText(path))!.Id,
            StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => string.Join(", ", g.Select(path =>
                $"[{Path.GetFileNameWithoutExtension(path)}](../../Templates/enums/{Path.GetFileName(path)})")), StringComparer.OrdinalIgnoreCase);
        var service = new TemplateService(Path.Combine(root, "formats"), new EnumDataService(directory));
        if (service.LoadProblems.Count > 0) throw new InvalidDataException(string.Join("\n", service.LoadProblems));
        foreach (var format in service.Templates.OrderBy(t => t.Format, StringComparer.Ordinal))
        {
            var page = new StringBuilder($"# {format.Format} field reference\n\n");
            page.Append($"Repeated scalar keys use the **{(format.LastValueWins ? "last" : "first")}** value");
            if (format.LastValue) page.Append(", except leading fields which use the first");
            page.Append(". Numbered fields appear in template order. Block lists show their first index below.\n\n");
            page.Append("Key | Aliases | Type | Games | Limits | Default | Enum | Conditions | Repetition | Description\n");
            page.Append("---|---|---|---|---|---|---|---|---|---\n");
            foreach (var field in format.Fields) Row(field, field.Field, format.Games);
            foreach (var dynamic in format.DynamicFields) Row(dynamic.Field, "Pattern " + dynamic.Pattern, format.Games);
            if (format.Format.Length == 0 || format.Format.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
                throw new InvalidDataException("Invalid reference filename for " + format.Format);
            yield return (format.Format + ".md", page.ToString());

            void Row(FieldTemplate f, string key, List<string> games)
            {
                if (f.Games is { Count: > 0 }) games = f.Games;
                var data = JsonSerializer.SerializeToElement(f, Compact);
                string Details(params string[] names) => string.Join(", ", names.Where(n => data.TryGetProperty(n, out _))
                    .Select(n => n + " " + data.GetProperty(n)));
                var limits = Details("Min", "Max", "WarningMin", "WarningMax", "MaxLength", "LengthUnit", "WarningLength",
                    "WarningPrefix", "MaxTokens", "MaxBlocks", "MinLevel", "MaxLevel", "OmittedLevel", "Regex",
                    "WholeNumbers", "NumberListCount", "NumberListSeparator", "NumberListAllowOmitted", "BladeColor");
                var conditions = Details("Required", "AllowBlank", "RequiredWhen", "OptionalWhen", "VisibleWhen",
                    "Unique", "UniqueIgnoreWhen", "AppliesTo", "Leading", "Relations");
                string repeat = f.Type switch
                {
                    "blockList" when format.Fields.Any(parent => parent.SubclassesField == f.Field) => "By class slot from 1",
                    "blockList" when f.BlockNamesFrom != null => "Names from " + f.BlockNamesFrom,
                    "blockList" => $"{f.BlockName} from {f.StartIndex} ({f.Numbering ?? "continuous"})",
                    "classList" => "class1 onward",
                    "anonymousBlocks" or "repeatedBlocks" or "rawBlockList" => "All blocks",
                    _ when f.PerOccurrence || f.Repeated => "All occurrences",
                    _ => ""
                };
                string link = string.Join(", ", new[] { f.EnumRef is { } id ? links[id] : "",
                    Details("SpaceSeparated", "StandaloneValues", "StoreEnumIndex", "NumericEnum") }
                    .Where(s => s.Length > 0));
                string?[] cells = [key, string.Join(", ", f.Aliases ?? []), f.Type, games.Count == 0 ? "All" : string.Join(", ", games),
                    limits, f.Default, link, conditions, repeat, f.Description];
                page.Append(string.Join(" | ", cells.Select(s => string.IsNullOrEmpty(s) ? "—" :
                    s.ReplaceLineEndings(" ").Replace("&", "&amp;").Replace("<", "&lt;").Replace("|", "&#124;").Trim()))).Append('\n');
                foreach (var child in f.Fields) Row(child, key + "." + child.Field, games);
            }
        }
    }
}
