using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

/// <summary>Read-only surface mappings from the winning .skin asset.</summary>
public sealed class SkinResolver
{
    public const string Automatic = "Automatic";
    public const string Embedded = "Embedded materials";
    private readonly Dictionary<string, string> _mappings = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _enabled = new(StringComparer.OrdinalIgnoreCase);
    internal IEnumerable<string> EnabledSurfaces => _enabled;
    internal IReadOnlyDictionary<string, string> Mappings => _mappings;
    internal IReadOnlyDictionary<int, bool> Visibility { get; set; } = new Dictionary<int, bool>();
    public string? Path { get; private set; }
    public string? Warning { get; private set; }

    public static SkinResolver Load(AssetResolver assets, string modelPath, string selection,
        CancellationToken cancellation = default)
    {
        var skin = new SkinResolver();
        if (selection == Embedded) return skin;
        if (selection.Contains('|'))
        {
            var warnings = new List<string>();
            foreach (string part in selection.Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                var layer = Load(assets, modelPath, part, cancellation);
                foreach (var mapping in layer._mappings)
                    if (skin._mappings.TryAdd(mapping.Key, mapping.Value) && layer._enabled.Contains(mapping.Key))
                        skin._enabled.Add(mapping.Key);
                if (layer.Warning != null) warnings.Add(layer.Warning);
            }
            skin.Path = selection;
            if (warnings.Count > 0) skin.Warning = string.Join(Environment.NewLine, warnings);
            return skin;
        }
        string path = selection;
        try
        {
            cancellation.ThrowIfCancellationRequested();
            if (selection == Automatic)
            {
                string stem = System.IO.Path.ChangeExtension(modelPath, null);
                path = stem + "_default.skin";
                if (assets.Resolve(path) == null)
                {
                    path = stem + ".skin";
                    if (assets.Resolve(path) == null) return skin;
                }
            }
            if (!path.EndsWith(".skin", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Expected a .skin path.");
            var bytes = assets.ReadBytes(path, 1024 * 1024, cancellation);
            var file = new GameFile(bytes, path, null, null, 0);
            if (!file.IsTextContent) throw new InvalidDataException("Expected skin text.");
            int invalid = 0;
            foreach (var token in file.Document.Tokens)
            {
                cancellation.ThrowIfCancellationRequested();
                if (token is FaCommentToken or FaBlankToken) continue;
                if (Mapping(token.RawText) is not { } mapping) { invalid++; continue; }
                string surface = mapping.Surface;
                string shader = mapping.Material.Replace('\\', '/');
                if (surface.StartsWith("tag_", StringComparison.OrdinalIgnoreCase)) continue;
                if (surface.Length == 0 || shader.Length == 0) { invalid++; continue; }
                if (surface.EndsWith("_off", StringComparison.OrdinalIgnoreCase))
                {
                    if (IsHidden(shader)) continue;
                    surface = surface[..^4];
                    if (skin._mappings.TryAdd(surface, shader)) skin._enabled.Add(surface);
                    continue;
                }
                skin._mappings.TryAdd(surface, shader);
            }
            skin.Path = path;
            if (invalid > 0) skin.Warning = $"{path} · Skipped {invalid} invalid skin mappings.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            skin.Warning = $"Cannot load skin {path}. {ex.Message} Using embedded materials.";
        }
        return skin;
    }

    internal static (string Surface, string Material, int Start)? Mapping(string line)
    {
        int comment = line.IndexOf("//", StringComparison.Ordinal);
        if (comment >= 0) line = line[..comment];
        int comma = line.IndexOf(',');
        if (comma < 1) return null;
        string material = line[(comma + 1)..].Trim().Trim('"');
        int start = line.IndexOf(material, comma + 1, StringComparison.Ordinal);
        return (line[..comma].Trim().Trim('"'), material, start);
    }

    public static bool IsHidden(string shader) => shader.Equals("*off", StringComparison.OrdinalIgnoreCase);

    internal bool IsVisible(GlmSurface surface) => !surface.IsBolt && !surface.Suppressed &&
        (surface.VisibleByDefault || surface.Name.EndsWith("_off", StringComparison.OrdinalIgnoreCase) &&
            _enabled.Contains(surface.SkinName)) && !IsHidden(Resolve(surface.SkinName, surface.Shader, false));

    public string Resolve(string surface, string embedded, bool md3)
    {
        if (_mappings.TryGetValue(surface, out var shader)) return shader;
        // The MD3 loader strips the numeric suffix of split surfaces.
        if (md3 && surface.Length > 2 && surface[^2] == '_' && char.IsAsciiDigit(surface[^1]) &&
            _mappings.TryGetValue(surface[..^2], out shader)) return shader;
        return embedded.Replace('\\', '/');
    }
}
