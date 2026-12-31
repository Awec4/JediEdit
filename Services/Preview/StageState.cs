using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using JediEdit.Models.Fa;

namespace JediEdit.Services.Preview;

public enum VisibleFaces { Front, Back, Both }
public enum DepthComparison { LessOrEqual, Equal, Disabled }
public enum AlphaTest { None, GreaterZero, Less128, AtLeast128, AtLeast192 }
public enum ColourSource { Identity, Vertex, InverseVertex, Entity, InverseEntity, LitEntity }
public enum BlendFactor
{
    Zero, One, SourceColour, InverseSourceColour, DestinationColour, InverseDestinationColour,
    SourceAlpha, InverseSourceAlpha, DestinationAlpha, InverseDestinationAlpha, SourceAlphaSaturate
}

public readonly record struct BlendMode(BlendFactor Source, BlendFactor Destination)
{
    public static BlendMode Opaque => new(BlendFactor.One, BlendFactor.Zero);
    public static BlendMode Add => new(BlendFactor.One, BlendFactor.One);
    public static BlendMode Filter => new(BlendFactor.DestinationColour, BlendFactor.Zero);
    public static BlendMode Alpha => new(BlendFactor.SourceAlpha, BlendFactor.InverseSourceAlpha);
}

public static partial class MaterialCompiler
{
    private static VisibleFaces Faces(FaBlockToken material, List<string> diagnostics)
    {
        string? cull = material.Children.OfType<FaKeyValueToken>()
            .LastOrDefault(d => d.Key.Equals("cull", StringComparison.OrdinalIgnoreCase))?.Value.Trim().ToLowerInvariant();
        switch (cull)
        {
            case null or "front" or "frontside" or "frontsided": return VisibleFaces.Front;
            case "none" or "twosided" or "disable": return VisibleFaces.Both;
            case "back" or "backside" or "backsided": return VisibleFaces.Back;
            default:
                diagnostics.Add($"Unknown cull '{cull}'. Showing front faces.");
                return VisibleFaces.Front;
        }
    }

    private static MaterialPass ApplyState(MaterialPass pass, FaBlockToken stage, List<string> diagnostics,
        bool modelLighting, bool entityColor)
    {
        var blend = BlendMode.Opaque;
        var depth = DepthComparison.LessOrEqual;
        bool write = false;
        bool glow = false;
        var test = AlphaTest.None;
        var rgb = ColourSource.Identity;
        ColourSource? alpha = null;
        bool vertexAlpha = false;
        var tint = Vector4.One;
        ShaderWave? rgbWave = null, alphaWave = null;
        var modifiers = new List<TextureModifier>();
        foreach (var directive in stage.Children.OfType<FaKeyValueToken>())
        {
            string value = directive.Value.Trim().ToLowerInvariant();
            T Unsupported<T>(T fallback)
            {
                diagnostics.Add($"Stage {pass.Stage}: unsupported {directive.Key} '{directive.Value}'.");
                return fallback;
            }

            switch (directive.Key.ToLowerInvariant())
            {
                case "glow":
                    glow = true;
                    break;
                case "tcmod":
                    if (modifiers.Count == 4)
                        diagnostics.Add($"Stage {pass.Stage}: preview supports four tcMod directives.");
                    else if (ParseModifier(value) is { } modifier)
                        modifiers.Add(modifier);
                    else
                        diagnostics.Add($"Stage {pass.Stage}: unsupported tcMod '{directive.Value}'.");
                    break;
                case "blendfunc":
                    blend = ParseBlend(value) ?? Unsupported(BlendMode.Opaque);
                    break;
                case "depthwrite":
                    write = true;
                    break;
                case "depthfunc":
                    depth = value switch
                    {
                        "equal" => DepthComparison.Equal,
                        "disable" => DepthComparison.Disabled,
                        "lequal" => DepthComparison.LessOrEqual,
                        _ => Unsupported(DepthComparison.LessOrEqual)
                    };
                    break;
                case "alphafunc":
                    test = value switch
                    {
                        "gt0" => AlphaTest.GreaterZero,
                        "lt128" => AlphaTest.Less128,
                        "ge128" => AlphaTest.AtLeast128,
                        "ge192" => AlphaTest.AtLeast192,
                        _ => Unsupported(AlphaTest.None)
                    };
                    break;
                case "rgbgen":
                    vertexAlpha = value == "vertex";
                    tint.X = tint.Y = tint.Z = 1;
                    rgbWave = ParseWave(value, "wave");
                    if (rgbWave != null) rgb = ColourSource.Identity;
                    else if (TryConstant(value, 3, out var colour))
                    {
                        tint = new Vector4(colour[0], colour[1], colour[2], tint.W);
                        rgb = ColourSource.Identity;
                    }
                    else rgb = value switch
                    {
                        "identity" or "identitylighting" => ColourSource.Identity,
                        "lightingdiffuse" when modelLighting => ColourSource.Vertex,
                        "lightingdiffuseentity" when modelLighting => ColourSource.LitEntity,
                        "vertex" or "exactvertex" => ColourSource.Vertex,
                        "oneminusvertex" => ColourSource.InverseVertex,
                        "entity" when entityColor => ColourSource.Vertex,
                        "oneminusentity" when entityColor => ColourSource.InverseVertex,
                        "entity" when modelLighting => ColourSource.Entity,
                        "oneminusentity" when modelLighting => ColourSource.InverseEntity,
                        _ => Unsupported(ColourSource.Identity)
                    };
                    break;
                case "alphagen":
                    tint.W = 1;
                    alphaWave = ParseWave(value, "wave");
                    if (alphaWave != null) alpha = ColourSource.Identity;
                    else if (TryConstant(value, 1, out var opacity))
                    {
                        tint.W = opacity[0];
                        alpha = ColourSource.Identity;
                    }
                    else alpha = value switch
                    {
                        "identity" => ColourSource.Identity,
                        "vertex" => ColourSource.Vertex,
                        "oneminusvertex" => ColourSource.InverseVertex,
                        "entity" when entityColor => ColourSource.Vertex,
                        "oneminusentity" when entityColor => ColourSource.InverseVertex,
                        "entity" when modelLighting => ColourSource.Entity,
                        "oneminusentity" when modelLighting => ColourSource.InverseEntity,
                        _ => Unsupported(ColourSource.Identity)
                    };
                    break;
            }
        }

        return pass with
        {
            Blend = blend, Depth = depth, WriteDepth = write || blend == BlendMode.Opaque,
            Glow = glow, AlphaTest = test, Rgb = rgb, Tint = tint,
            RgbWave = rgbWave, AlphaWave = alphaWave,
            Modifiers = modifiers.Count == 0 ? ReadOnlyMemory<TextureModifier>.Empty : modifiers.ToArray(),
            Alpha = alpha ?? (vertexAlpha ? ColourSource.Vertex : ColourSource.Identity)
        };
    }

    private static bool TryConstant(string value, int count, out float[] values)
    {
        values = [];
        if (!value.StartsWith("const", StringComparison.Ordinal)) return false;
        string[] parts = value.Split([' ', '\t', '(', ')'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != count + 1 || parts[0] != "const") return false;
        values = new float[count];
        for (int i = 0; i < count; i++)
        {
            if (!float.TryParse(parts[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float n)
                || !float.IsFinite(n)) return false;
            values[i] = Math.Clamp(n, 0, 1);
        }
        return true;
    }

    private static BlendMode? ParseBlend(string value) => value.Split((char[]?)null,
        StringSplitOptions.RemoveEmptyEntries) switch
    {
        ["add"] => BlendMode.Add,
        ["blend"] => BlendMode.Alpha,
        ["filter"] => BlendMode.Filter,
        [var a, var b] when Factor(a, true) is { } src && Factor(b, false) is { } dst => new(src, dst),
        _ => null
    };

    private static BlendFactor? Factor(string name, bool source) => name switch
    {
        "gl_zero" => BlendFactor.Zero,
        "gl_one" => BlendFactor.One,
        "gl_dst_color" when source => BlendFactor.DestinationColour,
        "gl_one_minus_dst_color" when source => BlendFactor.InverseDestinationColour,
        "gl_src_color" when !source => BlendFactor.SourceColour,
        "gl_one_minus_src_color" when !source => BlendFactor.InverseSourceColour,
        "gl_src_alpha" => BlendFactor.SourceAlpha,
        "gl_one_minus_src_alpha" => BlendFactor.InverseSourceAlpha,
        "gl_dst_alpha" => BlendFactor.DestinationAlpha,
        "gl_one_minus_dst_alpha" => BlendFactor.InverseDestinationAlpha,
        "gl_src_alpha_saturate" when source => BlendFactor.SourceAlphaSaturate,
        _ => null
    };
}
