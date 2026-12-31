using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using JediEdit.Models.Fa;
using JediEdit.Rendering;

namespace JediEdit.Services.Preview;

public readonly record struct Bulge(float Width, float Height, float Speed)
{
    internal float Offset(float u, TimeSpan time) =>
        (float)(Math.Sin((double)u * Width + time.TotalSeconds * Speed) * Height);
}

public enum TextureAddress { Repeat, ClampToEdge }

public sealed record MaterialPass(int Stage, string Path, TextureAddress Address, TextureUsage Usage)
{
    public AnimatedMap? Animation { get; init; }
    public ShaderWave? RgbWave { get; init; }
    public ShaderWave? AlphaWave { get; init; }
    public ReadOnlyMemory<TextureModifier> Modifiers { get; init; }
    public bool Glow { get; init; }
    internal bool FoldedLightmap { get; init; }
    public string Label => $"Stage {Stage} · {MapName}" + (Glow ? " · Glow" : "");
    private string MapName => Animation == null ? (Address == TextureAddress.Repeat ? "map" : "clampMap")
        : Animation.OneShot ? "oneShotAnimMap" : Address == TextureAddress.Repeat ? "animMap" : "clampAnimMap";
    public BlendMode Blend { get; init; } = BlendMode.Opaque;
    public DepthComparison Depth { get; init; } = DepthComparison.LessOrEqual;
    public bool WriteDepth { get; init; } = true;
    public AlphaTest AlphaTest { get; init; }
    public ColourSource Rgb { get; init; }
    public ColourSource Alpha { get; init; }
    public Vector4 Tint { get; init; } = Vector4.One;
    /// <summary>Set on stages that Rend2 lights per pixel.</summary>
    public StageLighting? Lighting { get; init; }

    // Only explicit references are required. Rend2 can also probe for optional maps by suffix.
    internal IEnumerable<string> TexturePaths()
    {
        if (Animation == null) yield return Path;
        else
        {
            foreach (string frame in Animation.Paths) yield return frame;
        }
        if (Lighting?.NormalMap is { } normal) yield return normal;
        if (Lighting?.SpecularMap is { } specular) yield return specular;
    }
}

public sealed record CompiledMaterial(string Name, IReadOnlyList<MaterialPass> Passes,
    IReadOnlyList<string> Diagnostics, VisibleFaces Faces = VisibleFaces.Front)
{
    public ReadOnlyMemory<Bulge> Bulges { get; init; }
    internal IReadOnlyDictionary<int, string[]> StageDiagnostics { get; init; } = new Dictionary<int, string[]>();

    // Extend the turntable timeline so even slow image sequences can reach their last frame.
    public TimeSpan Duration => TimeSpan.FromSeconds(Passes.Select(p => p.Animation is { } animation
        ? animation.Paths.Count / animation.FramesPerSecond : 0).Append(8).Max());
}

public sealed record PreparedPass(MaterialPass Definition, TextureImage Image, string? Diagnostic)
{
    public ReadOnlyMemory<TextureImage> Frames { get; init; }
    public PreparedLighting? Lighting { get; init; }

    public bool EmitsGlow(TextureImage image) => Definition.Glow &&
        !ReferenceEquals(image, TextureLoader.Missing) && !ReferenceEquals(image, MaterialCompiler.NeutralFallback);

    public PassSample Sample(TimeSpan time)
    {
        var tint = Definition.Tint;
        double seconds = time.TotalSeconds;
        if (Definition.RgbWave is { } rgb)
            tint.X = tint.Y = tint.Z = Math.Clamp(rgb.Evaluate(seconds), 0, 1);
        if (Definition.AlphaWave is { } alpha)
            tint.W = Math.Clamp(alpha.Evaluate(seconds), 0, 1);
        var modifiers = Definition.Modifiers.Span;
        var sampled = modifiers.IsEmpty ? Array.Empty<SampledModifier>() : new SampledModifier[modifiers.Length];
        for (int i = 0; i < modifiers.Length; i++) sampled[i] = modifiers[i].Sample(seconds);
        var image = Definition.Animation is { } animation ? Frames.Span[animation.FrameAt(time)] : Image;
        return new(image, tint, sampled);
    }
}

public sealed record PreparedMaterial(VisibleFaces Faces, ReadOnlyMemory<PreparedPass> Passes)
{
    internal string? SourceDetails { get; init; }
    public ReadOnlyMemory<Bulge> Bulges { get; init; }
    public bool GlowEnabled { get; init; } = true;
    public bool HasGlow
    {
        get
        {
            if (!GlowEnabled) return false;
            foreach (var pass in Passes.Span)
                if (pass.Definition.Glow) return true;
            return false;
        }
    }

    public bool IsLit
    {
        get
        {
            foreach (var pass in Passes.Span)
                if (pass.Lighting != null) return true;
            return false;
        }
    }

    public PreparedMaterial Composite(int? throughIndex, IReadOnlySet<int> mutedStages)
    {
        if (throughIndex == null && mutedStages.Count == 0) return this;
        var passes = throughIndex is int index ? Passes[..(index + 1)] : Passes;
        if (mutedStages.Count != 0)
            passes = passes.ToArray().Where(p => !mutedStages.Contains(p.Definition.Stage)).ToArray();
        return this with { Passes = passes };
    }

    public PreparedMaterial Solo(int index)
    {
        var pass = Passes.Span[index];
        // An isolated overlay has no earlier surface to match.
        if (pass.Definition.Depth == DepthComparison.Equal)
            pass = pass with { Definition = pass.Definition with { Depth = DepthComparison.LessOrEqual } };
        return this with { Passes = new[] { pass } };
    }
}

public static partial class MaterialCompiler
{
    private static readonly TextureImage White = new(1, 1, new byte[] { 255, 255, 255, 255 });
    // Share the pixels but keep a distinct identity so only authored $whiteimage can emit light.
    internal static readonly TextureImage NeutralFallback = White with { };

    // Snapshot the exact selected block before any background texture work.
    public static CompiledMaterial Compile(FaBlockToken material, bool modelLighting = false,
        GameRenderer target = GameRenderer.Classic, bool entityColor = false)
    {
        var compiled = new Dictionary<FaBlockToken, MaterialPass>();
        var diagnostics = new List<string>();
        var faces = Faces(material, diagnostics);
        var bulges = CheckMaterialInputs(material, diagnostics);
        // Sprites have the colour of their entity instead of light.
        bool lights = target == GameRenderer.Rend2 && !entityColor;
        var litStages = lights ? FindLitStages(material) : [];
        var stageDiagnostics = new Dictionary<int, string[]>();
        int number = 0;
        int first = diagnostics.Count;
        void RecordStage()
        {
            if (number > 0 && first < diagnostics.Count)
                stageDiagnostics[number] = diagnostics.Skip(first).ToArray();
            first = diagnostics.Count;
        }
        foreach (var stage in material.Children.OfType<FaBlockToken>().Where(b => b.IsAnonymous))
        {
            RecordStage();
            number++;
            if (SkipSpriteStage(stage, number, diagnostics)) continue;
            var lit = litStages.GetValueOrDefault(stage);
            if (lights) CheckLighting(stage, number, lit, diagnostics);
            var maps = stage.Children.OfType<FaKeyValueToken>()
                .Where(d => d.Key.ToLowerInvariant() is "map" or "clampmap" or "animmap" or "clampanimmap" or "oneshotanimmap").ToList();
            if (maps.Count == 0)
            {
                var video = stage.Children.OfType<FaKeyValueToken>()
                    .FirstOrDefault(d => d.Key.Equals("videoMap", StringComparison.OrdinalIgnoreCase));
                diagnostics.Add(video == null ? $"Stage {number} has no supported image map."
                    : $"Stage {number}: skipped {Describe(video)}. Video playback is unavailable.");
                continue;
            }
            if (maps.Count > 1) diagnostics.Add($"Stage {number} uses only its first map.");
            var map = maps[0];
            AnimatedMap? animation = null;
            if (map.Key.EndsWith("animMap", StringComparison.OrdinalIgnoreCase))
            {
                animation = CompileAnimation(map, number, diagnostics);
                if (animation == null) continue;
            }
            string path = animation?.Paths[0] ?? map.Value.Trim();
            if (path.Length == 0)
            {
                diagnostics.Add($"Stage {number} has an empty image path.");
                continue;
            }
            var address = map.Key.StartsWith("clamp", StringComparison.OrdinalIgnoreCase)
                ? TextureAddress.ClampToEdge : TextureAddress.Repeat;
            if (animation == null && UnavailableInput(path) is { } warning)
                diagnostics.Add($"Stage {number}: {warning}");
            var pass = ApplyState(new(number, path, address, TextureUsage.SrgbColor) { Animation = animation },
                stage, diagnostics, modelLighting || lit != null, entityColor);
            if (lit != null)
            {
                pass = pass with { Lighting = lit.Lighting };
                // Model vertex colours already hold the preview light, so they would apply it twice.
                if (pass.Rgb == ColourSource.Vertex && (modelLighting ||
                        Last(stage, "rgbGen").StartsWith("lightingdiffuse", StringComparison.Ordinal)))
                    pass = pass with { Rgb = ColourSource.Identity };
            }
            compiled.Add(stage, pass);
        }
        RecordStage();
        foreach (var (stage, lit) in litStages)
        {
            if (lit.Lightmap == null || !compiled.ContainsKey(stage) || !compiled.Remove(lit.Lightmap, out var lightmap)) continue;
            compiled[stage] = compiled[stage] with { FoldedLightmap = true };
            if (lit.Swapped)
                compiled[stage] = compiled[stage] with { Blend = lightmap.Blend, Depth = lightmap.Depth, WriteDepth = lightmap.WriteDepth };
        }
        var passes = compiled.Values.OrderBy(p => p.Stage).ToList();
        return new(material.Key, passes.AsReadOnly(), diagnostics.AsReadOnly(), faces) { StageDiagnostics = stageDiagnostics, Bulges = bulges };
    }

    internal sealed class TextureBudget
    {
        private readonly HashSet<TextureImage> _images = new(ReferenceEqualityComparer.Instance);
        private long _remaining = 128 * 1024 * 1024;

        public bool Include(TextureImage image)
        {
            if (_images.Contains(image)) return true;
            if (image.Rgba.Length > _remaining) return false;
            _images.Add(image);
            _remaining -= image.Rgba.Length;
            return true;
        }
    }

    public static PreparedMaterial Prepare(CompiledMaterial material, TextureLoader textures,
        CancellationToken cancellation = default) => Prepare(material, textures, cancellation, new TextureBudget());

    internal static PreparedMaterial Prepare(CompiledMaterial material, TextureLoader textures,
        CancellationToken cancellation, TextureBudget budget)
    {
        var passes = new PreparedPass[material.Passes.Count];
        PreparedPass Load(MaterialPass pass)
        {
            cancellation.ThrowIfCancellationRequested();
            var prepared = LoadImage(pass, textures);
            return budget.Include(prepared.Image) ? prepared
                : new(pass, TextureLoader.Missing, $"Preview texture budget exceeded: {pass.Path}");
        }

        for (int i = 0; i < passes.Length; i++)
        {
            var pass = material.Passes[i];
            if (pass.Animation is not { } animation)
            {
                passes[i] = Load(pass);
                continue;
            }
            var frames = new TextureImage[animation.Paths.Count];
            var warnings = new List<string>();
            for (int j = 0; j < frames.Length; j++)
            {
                var frame = Load(pass with { Path = animation.Paths[j], Animation = null });
                frames[j] = frame.Image;
                if (frame.Diagnostic != null) warnings.Add($"Frame {j + 1}: {frame.Diagnostic}");
            }
            passes[i] = new(pass, frames[0], warnings.Count == 0 ? null : string.Join(Environment.NewLine, warnings))
                { Frames = frames };
        }
        for (int i = 0; i < passes.Length; i++)
        {
            if (material.Passes[i].Lighting is not { } lighting) continue;
            cancellation.ThrowIfCancellationRequested();
            var warnings = new List<string>();
            if (passes[i].Diagnostic is { } problem) warnings.Add(problem);
            var prepared = PrepareLighting(material.Passes[i], lighting, textures, budget, warnings);
            passes[i] = passes[i] with
            {
                Lighting = prepared,
                Diagnostic = warnings.Count == 0 ? null : string.Join(Environment.NewLine, warnings)
            };
        }
        return new(material.Faces, passes) { Bulges = material.Bulges };
    }

    public static PreparedPass Prepare(MaterialPass pass, TextureLoader textures) =>
        pass.Animation == null ? LoadImage(pass, textures)
            : Prepare(new CompiledMaterial("", [pass], []), textures).Passes.Span[0];

    private static PreparedPass LoadImage(MaterialPass pass, TextureLoader textures)
    {
        if (pass.Path.Equals("$whiteimage", StringComparison.OrdinalIgnoreCase))
            return new(pass, White, null);
        if (UnavailableInput(pass.Path) is { } warning)
            return new(pass, NeutralFallback, warning);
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
