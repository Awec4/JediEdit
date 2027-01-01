using JediEdit.Services;

if (args is ["two-bone", var model, var animation, var timing])
{
    try
    {
        Console.WriteLine(TwoBoneCheck.Measure(model, animation, timing));
        return 0;
    }
    catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

if (args is [var root, "reference", var output])
{
    FieldReference.WritePages(root, output);
    return 0;
}

if (args.Length is not (4 or 5) || args[1] is not ("enum" or "template") ||
    !int.TryParse(args[3], out int limit) || limit is < 1 or > 100)
{
    Console.Error.WriteLine("Expected Templates directory, enum|template, name, limit (1-100), optional search. Or Templates reference output-directory.");
    return 2;
}

string name = args[2];
string query = args.Length == 5 ? args[4] : "";
var enums = new EnumDataService(Path.Combine(args[0], "enums"));
if (args[1] == "enum")
{
    var data = enums.GetEnum(name);
    if (data == null)
        return Missing("enum");

    return Show(data.Values.Where(v => Matches(v.Value) || Matches(v.Label))
        .Select(v => $"{v.Value} | {v.Label} | {v.Description}"));
}

var templates = new TemplateService(Path.Combine(args[0], "formats"), enums);
var format = templates.Templates.FirstOrDefault(t => t.Format.Equals(name, StringComparison.OrdinalIgnoreCase))
    ?? templates.FindForFile(name) ?? templates.FindForExtension("." + name.TrimStart('.'));
if (format == null)
    return Missing("template");

var fields = Flatten(format.Fields).ToList();
var matches = fields.Where(f => Matches(f.Path) || Matches(f.Field.Label)).ToList();
if (query.Length > 0)
{
    var exact = matches.Where(f => f.Field.Field.Equals(query, StringComparison.OrdinalIgnoreCase)
        || f.Path.Equals(query, StringComparison.OrdinalIgnoreCase)).ToList();
    if (exact.Count > 0)
        matches = exact;
    else if (templates.FindDynamicField(format, query) is { } dynamicField)
        matches.Insert(0, (query, dynamicField));
}
return Show(matches.Select(m => Describe(m.Path, m.Field)));

bool Matches(string value) => value.Contains(query, StringComparison.OrdinalIgnoreCase);

int Missing(string kind)
{
    Console.Error.WriteLine($"Unknown {kind} '{name}'.");
    return 1;
}

int Show(IEnumerable<string> rows)
{
    int count = 0;
    foreach (string row in rows)
    {
        if (++count > limit)
            continue;
        string line = row.ReplaceLineEndings(" ").TrimEnd(' ', '|');
        Console.WriteLine(line.Length > 240 ? line[..237] + "..." : line);
    }
    Console.WriteLine($"{Math.Min(count, limit)} of {count} matches");
    return count == 0 ? 1 : 0;
}

static IEnumerable<(string Path, FieldTemplate Field)> Flatten(IEnumerable<FieldTemplate> fields, string prefix = "")
{
    foreach (var field in fields)
    {
        string path = prefix + field.Field;
        yield return (path, field);
        foreach (var child in Flatten(field.Fields, path + "."))
            yield return child;
    }
}

static string Describe(string path, FieldTemplate field)
{
    var parts = new List<string> { path, field.Type, field.Label };
    if (field.EnumRef != null) parts.Add($"enum={field.EnumRef}");
    if (field.Required) parts.Add("required");
    if (field.Min != null) parts.Add($"min={field.Min}");
    if (field.Max != null) parts.Add($"max={field.Max}");
    if (field.WarningMin != null) parts.Add($"warningMin={field.WarningMin}");
    if (field.WarningMax != null) parts.Add($"warningMax={field.WarningMax}");
    if (field.NumberListCount != null) parts.Add($"numbers={field.NumberListCount} sep={field.NumberListSeparator}");
    if (field.NumericEnum) parts.Add("numericEnum");
    if (field.Default != null) parts.Add($"default={field.Default}");
    if (field.Description != null) parts.Add(field.Description);
    return string.Join(" | ", parts);
}
