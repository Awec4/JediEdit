using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;

namespace JediEdit.Services.Preview;

public enum TextureAddress { Repeat, ClampToEdge }

public sealed record MaterialPass(int Stage, string Path, TextureAddress Address, TextureUsage Usage)
{
    public string Label => $"Stage {Stage} · {(Address == TextureAddress.Repeat ? "map" : "clampMap")}";
}

public sealed record CompiledMaterial(string Name, IReadOnlyList<MaterialPass> Passes,
    IReadOnlyList<string> Diagnostics);

public sealed record PreparedPass(MaterialPass Definition, TextureImage Image, string? Diagnostic);

public static class MaterialCompiler
{
    private static readonly TextureImage White = new(1, 1, new byte[] { 255, 255, 255, 255 });

    // Snapshot the exact selected block before any background texture work.
    public static CompiledMaterial Compile(FaBlockToken material)
    {
        var passes = new List<MaterialPass>();
        var diagnostics = new List<string>();
        int number = 0;
        foreach (var stage in material.Children.OfType<FaBlockToken>().Where(b => b.IsAnonymous))
        {
            number++;
            var maps = stage.Children.OfType<FaKeyValueToken>()
                .Where(d => d.Key.ToLowerInvariant() is "map" or "clampmap").ToList();
            if (maps.Count == 0)
            {
                diagnostics.Add($"Stage {number} has no static map or clampMap.");
                continue;
            }
            if (maps.Count > 1) diagnostics.Add($"Stage {number} uses only its first map.");
            var map = maps[0];
            string path = map.Value.Trim();
            if (path.Length == 0)
            {
                diagnostics.Add($"Stage {number} has an empty image path.");
                continue;
            }
            var address = map.Key.Equals("map", StringComparison.OrdinalIgnoreCase)
                ? TextureAddress.Repeat : TextureAddress.ClampToEdge;
            passes.Add(new(number, path, address, TextureUsage.SrgbColor));
        }
        return new(material.Key, passes.AsReadOnly(), diagnostics.AsReadOnly());
    }

    // Load just the visible pass so a large material cannot pin every decoded image.
    public static PreparedPass Prepare(MaterialPass pass, TextureLoader textures)
    {
        if (pass.Path.Equals("$whiteimage", StringComparison.OrdinalIgnoreCase))
            return new(pass, White, null);
        if (pass.Path.StartsWith('$') || pass.Path.StartsWith('*'))
            return new(pass, White, $"{pass.Path} is unavailable on preview geometry. Using white.");
        try
        {
            var texture = textures.Load(pass.Path, pass.Usage);
            return new(pass, texture.Image, texture.Diagnostic);
        }
        catch (ArgumentException)
        {
            return new(pass, TextureLoader.Missing, $"Invalid image path: {pass.Path}");
        }
    }
}
