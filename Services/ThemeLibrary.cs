using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Controls;
using Avalonia.Media;

namespace JediEdit.Services;

internal sealed record ThemeFile(int Version, Guid Id, string Name, string BaseTheme,
    string? Style, Dictionary<string, string> Colors)
{
    internal static readonly string[] Keys = ["BgWindow", "BgPanel", "BgSurface", "BgField",
        "FgPrimary", "FgSecondary", "Accent", "AccentForeground", "Danger", "Warning", "EditedTint", "BorderSubtle"];

    internal bool SameDefinition(ThemeFile other) =>
        this with { Colors = other.Colors } == other && Colors.Count == other.Colors.Count &&
        Colors.All(pair => other.Colors.TryGetValue(pair.Key, out var value) && pair.Value == value);

    internal string ChoiceId => $"custom/{Id:D}";
    internal ThemeInfo Base => ThemeManager.All.FirstOrDefault(t => t.Id == BaseTheme)
        ?? throw new InvalidDataException("baseTheme must be a built-in palette.");

    internal IEnumerable<string> Styles => ThemeManager.All
        .Where(t => t.Variant == Base.Variant && t.Style != ThemeStyle.Plain)
        .Select(t => t.Id).Prepend("plain");

    internal ThemeInfo Info
    {
        get
        {
            var parent = Base;
            var style = Style switch
            {
                null => parent.Style,
                "plain" => ThemeStyle.Plain,
                _ when Styles.Contains(Style) => ThemeManager.Resolve(Style).Style,
                _ => throw new InvalidDataException($"style must match the {parent.Variant} variant.")
            };
            return new(ChoiceId, Name, parent.Variant, ThemeCategory.Custom, style);
        }
    }

    internal ResourceDictionary Build(bool reduced, Action<string, double, double>? measure = null)
    {
        if (Version != 1) throw new InvalidDataException("Unsupported version. Expected 1.");
        if (Id == Guid.Empty) throw new InvalidDataException("id must be a nonempty UUID.");
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 80 || Name.Any(char.IsControl))
            throw new InvalidDataException("name must contain 1–80 printable characters.");
        var info = Info;
        var resources = ThemeManager.LoadPalette(BaseTheme);
        if (Colors == null) throw new InvalidDataException("colors must be an object.");
        foreach (var (key, hex) in Colors)
        {
            if (!Keys.Contains(key)) throw new InvalidDataException($"Unknown colors.{key}.");
            if (hex is not { Length: 7 } || hex[0] != '#' || !hex.Skip(1).All(Uri.IsHexDigit))
                throw new InvalidDataException($"colors.{key} requires #RRGGBB.");
            resources[key] = new SolidColorBrush(Color.Parse(hex));
        }
        ThemePalette.Prepare(resources, measure);
        ThemeStyling.AddTo(resources, reduced ? ThemeStyle.Plain : info.Style);
        return resources;
    }

    internal static string Hex(ResourceDictionary resources, string key)
    {
        var color = ((ISolidColorBrush)resources[key]!).Color;
        return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    }

    internal ThemeFile Portable()
    {
        var resources = Build(false);
        return this with
        {
            Style = Style ?? (Base.Style == ThemeStyle.Plain ? "plain" : BaseTheme),
            Colors = Keys.ToDictionary(k => k, k => Hex(resources, k))
        };
    }
}

internal sealed class ThemeLibrary(string directory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    private readonly Dictionary<string, ThemeFile> _files = new();
    internal IEnumerable<ThemeFile> Files => _files.Values.OrderBy(f => f.Name);
    internal ThemeFile? Find(string id) => _files.GetValueOrDefault(id);
    private readonly Dictionary<string, string> _problems = new(StringComparer.Ordinal);
    private string? _directoryProblem;
    internal IEnumerable<string> Problems
    {
        get
        {
            if (_directoryProblem != null) yield return _directoryProblem;
            foreach (var (file, error) in _problems) yield return $"{file} — {error}";
        }
    }
    internal string ProblemFor(string file) =>
        _problems.GetValueOrDefault(file) ?? _directoryProblem ?? "File not found.";
    private string Location(Guid id) => Path.Combine(directory, $"{id:D}.json");
    internal bool Exists(Guid id) => File.Exists(Location(id));

    internal static ThemeFile Read(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > 65536) throw new InvalidDataException("File size exceeds 64 KiB.");
        var file = JsonSerializer.Deserialize<ThemeFile>(stream, Json)
            ?? throw new InvalidDataException("Expected a theme object.");
        file.Build(false);
        return file;
    }

    internal void Reload()
    {
        _problems.Clear();
        _directoryProblem = null;
        var previous = new Dictionary<string, ThemeFile>(_files);
        _files.Clear();
        try
        {
            foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
            {
                try
                {
                    var file = Read(path);
                    if (Path.GetFileName(path) != $"{file.Id:D}.json" || _files.ContainsKey(file.ChoiceId))
                        throw new InvalidDataException("Duplicate id or filename does not match id.");
                    var old = previous.GetValueOrDefault(file.ChoiceId);
                    _files.Add(file.ChoiceId, old != null && old.SameDefinition(file) ? old : file);
                }
                catch (Exception e) { _problems[Path.GetFileName(path)] = e.Message; }
            }
        }
        catch (DirectoryNotFoundException) when (!File.Exists(directory)) { }
        catch (Exception e) { _directoryProblem = $"{directory} — {e.Message}"; }
    }

    internal void Save(ThemeFile file, bool replace)
    {
        file.Build(false);
        Directory.CreateDirectory(directory);
        Write(Location(file.Id), file, replace);
        _files[file.ChoiceId] = file;
    }

    internal void Export(string path, ThemeFile file, bool replace)
    {
        if (Path.GetFullPath(Path.GetDirectoryName(Path.GetFullPath(path))!)
            .Equals(Path.GetFullPath(directory), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Export outside the local themes directory.");
        Write(path, file.Portable(), replace);
    }

    private static void Write(string path, ThemeFile file, bool replace)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(file, Json));
            File.Move(temp, path, replace);
        }
        finally { File.Delete(temp); }
    }

    internal void Delete(string id)
    {
        var file = _files[id];
        string path = Location(file.Id);
        if (File.Exists(path) && !file.SameDefinition(Read(path)))
            throw new IOException("This theme changed on disk. Reload and review it before deleting.");
        File.Delete(path);
        _files.Remove(id);
    }
}
