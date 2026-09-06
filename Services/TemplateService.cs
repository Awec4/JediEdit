using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace JediEdit.Services;

// ---------------------------------------------------------------------------
// Template schema v1 (plan §3.2). One file per format in Templates/formats/.
// ---------------------------------------------------------------------------

public sealed class FormatTemplate
{
    public string Format { get; set; } = string.Empty;
    public List<string> Games { get; set; } = new();
    public List<string> Extensions { get; set; } = new();
    public string EntryType { get; set; } = "file";
    public string? EntryNameField { get; set; }
    public TemplateHeaderRef? Header { get; set; }
    public List<FieldTemplate> Fields { get; set; } = new();
    public TemplateGrid Grid { get; set; } = new();
    public List<TemplateSection> Sections { get; set; } = new();
    public List<ComputedFieldTemplate> Computed { get; set; } = new();
}

public sealed class TemplateHeaderRef
{
    public string Block { get; set; } = string.Empty;
}

public sealed class FieldTemplate
{
    public string Field { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Type { get; set; } = "string";
    public string? EnumRef { get; set; }
    public int? MaxLevel { get; set; }
    public bool Multi { get; set; }
    public bool Quoted { get; set; }
    public string? Default { get; set; }
    public double? Min { get; set; }
    public double? Max { get; set; }
    public string? Regex { get; set; }
    public string? Description { get; set; }
    public string? BlockName { get; set; }
    public List<FieldTemplate> Fields { get; set; } = new();
}

public sealed class TemplateGrid
{
    public List<GridColumnTemplate> Columns { get; set; } = new();
}

public sealed class GridColumnTemplate
{
    public string Field { get; set; } = string.Empty;
    public string Header { get; set; } = string.Empty;
    public string Format { get; set; } = "plain";
}

public sealed class TemplateSection
{
    public string Title { get; set; } = string.Empty;
    public List<string> Fields { get; set; } = new();
}

public sealed class ComputedFieldTemplate
{
    public string Field { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
}

public sealed record EnumValue(int Value, string Label, string? Description = null);

public sealed class EnumData
{
    public string Id { get; set; } = string.Empty;
    public List<EnumValue> Values { get; set; } = new();
}

// ---------------------------------------------------------------------------

/// <summary>
/// Loads Templates/enums/*.json (vendored mbii-foundry metadata lands in M2).
/// </summary>
public sealed class EnumDataService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly Dictionary<string, EnumData> _enums = new(StringComparer.OrdinalIgnoreCase);

    public EnumDataService(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (string path in Directory.EnumerateFiles(directory, "*.json"))
        {
            try
            {
                var data = JsonSerializer.Deserialize<EnumData>(File.ReadAllText(path), JsonOptions);
                if (data?.Id != null)
                {
                    _enums[data.Id] = data;
                }
            }
            catch (JsonException)
            {
                // Unreadable enum files are skipped; templates referencing them
                // simply get no options.
            }
        }
    }

    public EnumData? GetEnum(string? id) =>
        id != null && _enums.TryGetValue(id, out var data) ? data : null;
}

/// <summary>
/// Template engine (M1): loads Templates/formats/*.json, resolves enumRef against
/// the enum data layer, and exposes per-field metadata for M2+ form/grid binding.
/// </summary>
public sealed class TemplateService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly List<FormatTemplate> _templates = new();
    private readonly EnumDataService _enums;

    public TemplateService(string formatsDirectory, EnumDataService enums)
    {
        _enums = enums;
        if (!Directory.Exists(formatsDirectory))
        {
            return;
        }

        foreach (string path in Directory.EnumerateFiles(formatsDirectory, "*.json"))
        {
            try
            {
                var template = JsonSerializer.Deserialize<FormatTemplate>(File.ReadAllText(path), JsonOptions);
                if (template?.Format != null)
                {
                    _templates.Add(template);
                }
            }
            catch (JsonException)
            {
                // Skip malformed templates; formats without templates still load
                // as raw entries (grid shows name/origin/duplicate only).
            }
        }
    }

    public IReadOnlyList<FormatTemplate> Templates => _templates;

    public FormatTemplate? FindForExtension(string extension)
    {
        string ext = extension.ToLowerInvariant();
        return _templates.FirstOrDefault(t =>
            t.Extensions.Any(e => string.Equals(e, ext, StringComparison.OrdinalIgnoreCase)));
    }

    public EnumData? ResolveEnum(string? enumRef) => _enums.GetEnum(enumRef);

    public FieldOptions GetFieldOptions(FieldTemplate field)
    {
        var data = _enums.GetEnum(field.EnumRef);
        return new FieldOptions(
            data?.Values.Select(v => v.Value.ToString()).ToList() ?? new List<string>(),
            data?.Values.Select(v => v.Label).ToList() ?? new List<string>(),
            field.MaxLevel,
            field.Min,
            field.Max);
    }
}

public sealed record FieldOptions(
    IReadOnlyList<string> Values,
    IReadOnlyList<string> Labels,
    int? MaxLevel,
    double? Min,
    double? Max);
