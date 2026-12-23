using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using JediEdit.Models.Fa;

namespace JediEdit.Services.Preview;

public enum TextureAddress { Repeat, ClampToEdge }

public sealed record MaterialPass(int Stage, string Path, TextureAddress Address, TextureUsage Usage)
{
    public string Label => $"Stage {Stage} · {(Address == TextureAddress.Repeat ? "map" : "clampMap")}";
    public BlendMode Blend { get; init; } = BlendMode.Opaque;
    public DepthComparison Depth { get; init; } = DepthComparison.LessOrEqual;
    public bool WriteDepth { get; init; } = true;
    public AlphaTest AlphaTest { get; init; }
    public ColourSource Rgb { get; init; }
    public ColourSource Alpha { get; init; }
    public Vector4 Tint { get; init; } = Vector4.One;
}

public sealed record CompiledMaterial(string Name, IReadOnlyList<MaterialPass> Passes,
    IReadOnlyList<string> Diagnostics, VisibleFaces Faces = VisibleFaces.Front);

public sealed record PreparedPass(MaterialPass Definition, TextureImage Image, string? Diagnostic);

public sealed record PreparedMaterial(VisibleFaces Faces, ReadOnlyMemory<PreparedPass> Passes)
{
    public PreparedMaterial Solo(int index)
    {
        var pass = Passes.Span[index];
        // An isolated overlay has no earlier surface to match.
        if (pass.Definition.Depth == DepthComparison.Equal)
            pass = pass with { Definition = pass.Definition with { Depth = DepthComparison.LessOrEqual } };
        return new(Faces, new[] { pass });
    }
}

public static partial class MaterialCompiler
{
    private static readonly TextureImage White = new(1, 1, new byte[] { 255, 255, 255, 255 });

    // Snapshot the exact selected block before any background texture work.
    public static CompiledMaterial Compile(FaBlockToken material)
    {
        var passes = new List<MaterialPass>();
        var diagnostics = new List<string>();
        var faces = Faces(material, diagnostics);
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
            passes.Add(ApplyState(new(number, path, address, TextureUsage.SrgbColor), stage, diagnostics));
        }
        return new(material.Key, passes.AsReadOnly(), diagnostics.AsReadOnly(), faces);
    }

    public static PreparedMaterial Prepare(CompiledMaterial material, TextureLoader textures,
        CancellationToken cancellation = default)
    {
        var passes = new PreparedPass[material.Passes.Count];
        var images = new HashSet<TextureImage>(ReferenceEqualityComparer.Instance);
        long remaining = 128 * 1024 * 1024;
        for (int i = 0; i < passes.Length; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            var pass = material.Passes[i];
            var prepared = Prepare(pass, textures);
            if (!images.Contains(prepared.Image))
            {
                if (prepared.Image.Rgba.Length > remaining)
                    prepared = new(pass, TextureLoader.Missing, $"Preview texture budget exceeded: {pass.Path}");
                else
                {
                    images.Add(prepared.Image);
                    remaining -= prepared.Image.Rgba.Length;
                }
            }
            passes[i] = prepared;
        }
        return new(material.Faces, passes);
    }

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
