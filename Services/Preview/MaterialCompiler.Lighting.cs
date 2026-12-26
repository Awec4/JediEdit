using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using JediEdit.Models.Fa;

namespace JediEdit.Services.Preview;

/// <summary>Which channels of a specular input hold occlusion, roughness, metalness and specular.</summary>
public enum SpecularLayout
{
    /// <summary>No image. The scale alone sets the response.</summary>
    Constant,
    SpecularGloss,
    RoughnessMetalOcclusion,
    MetalOcclusionRoughness,
    OcclusionRoughnessMetal
}

/// <summary>Authored Rend2 inputs of a lit stage.</summary>
/// <param name="FindMaps">Rend2 also looks for maps named after the stage's image.</param>
/// <param name="SpecularScale">Metalness, specular, occlusion and roughness, or RGB and inverse gloss for
/// <see cref="SpecularLayout.SpecularGloss"/>.</param>
public sealed record StageLighting(bool FindMaps, string? NormalMap, Vector2 NormalScale,
    string? SpecularMap, SpecularLayout Layout, Vector4 SpecularScale);

public sealed record PreparedLighting(TextureImage? Normal, Vector2 NormalScale,
    TextureImage? Specular, SpecularLayout Layout, Vector4 SpecularScale, string Summary);

public static partial class MaterialCompiler
{
    // Defaults of r_baseSpecular and of the metal workflow without a map.
    private static readonly Vector4 BaseSpecular = new(0.04f, 0.04f, 0.04f, 0.99f);
    private static readonly Vector4 NoSpecularMap = new(0, 0.5f, 1, 1);
    private static readonly Vector4 PackedMap = new(1, 0.5f, 1, 1);

    internal static readonly StageLighting ImageLighting = new(true, null, Vector2.Zero, null, SpecularLayout.Constant, BaseSpecular);

    private sealed class LitStage
    {
        public StageLighting? Lighting;
        public bool UsesLightmap;
        /// <summary>The lightmap stage that Rend2 folds into this one.</summary>
        public FaBlockToken? Lightmap;
        /// <summary>A leading lightmap trades places and render state with the stage after it.</summary>
        public bool Swapped;
    }

    private static string Last(FaBlockToken stage, string key) => stage.Children.OfType<FaKeyValueToken>()
        .LastOrDefault(d => d.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.Value.Trim().ToLowerInvariant() ?? "";

    private static bool IsLightmap(FaBlockToken stage) => Last(stage, "map").StartsWith("$lightmap", StringComparison.Ordinal);

    /// <summary>Selects the stages that Rend2 lights and reads their inputs. Follows the order in which the
    /// renderer swaps, folds and converts stages, because that decides whether it searches for maps.</summary>
    private static Dictionary<FaBlockToken, LitStage> FindLitStages(FaBlockToken material)
    {
        var result = new Dictionary<FaBlockToken, LitStage>();
        // Exactly one deformation turns off per-pixel lighting.
        if (material.Children.OfType<FaKeyValueToken>()
                .Count(d => d.Key.ToLowerInvariant() is "deform" or "deformvertexes") == 1) return result;

        var stages = material.Children.OfType<FaBlockToken>().Where(b => b.IsAnonymous && !HasSprites(b)).ToList();
        var blends = stages.Select(s => ParseBlend(Last(s, "blendFunc")) ?? BlendMode.Opaque).ToList();
        bool swapped = stages.Count > 1 && IsLightmap(stages[0]) && !IsLightmap(stages[1]) && IsFilter(blends[1]);
        // Render state stays in place, so only the stages move.
        if (swapped) (stages[0], stages[1]) = (stages[1], stages[0]);

        bool separate = stages.Where((s, i) => IsLightmap(s) && !IsFilter(blends[i]) && blends[i] != BlendMode.Add).Any()
            || stages.Any(s => Last(s, "alphaGen") is var gen && (gen.StartsWith("portal", StringComparison.Ordinal)
                || gen.StartsWith("lightingspecular", StringComparison.Ordinal)));
        for (int i = 0; i < stages.Count; i++)
        {
            var stage = stages[i];
            if (IsLightmap(stage)) continue;
            string rgb = Last(stage, "rgbGen");
            bool diffuse = rgb is "lightingdiffuse" or "lightingdiffuseentity";
            bool folds = !separate && (i == 0 || !IsFilter(blends[i]));
            var lightmap = !folds ? null : stages.Skip(i + 1).FirstOrDefault(s => IsLightmap(s) &&
                Last(s, "rgbGen") != "exactvertex" && !HasDirective(s, "glow"));
            bool lit = diffuse || (folds && (lightmap != null || rgb is "vertex" or "exactvertex"));
            if (!lit) continue;
            result.Add(stage, new()
            {
                Lighting = ReadInputs(stage, folds, separate),
                UsesLightmap = !diffuse || lightmap != null,
                Lightmap = lightmap,
                Swapped = swapped && i == 0 && lightmap == stages[1]
            });
        }
        return result;
    }

    private static bool IsFilter(BlendMode blend) => blend == BlendMode.Filter ||
        blend == new BlendMode(BlendFactor.Zero, BlendFactor.SourceColour);

    private static bool HasDirective(FaBlockToken stage, string key) =>
        stage.Children.OfType<FaKeyValueToken>().Any(d => d.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    private static bool HasSprites(FaBlockToken stage) => HasDirective(stage, "surfaceSprites");

    private static StageLighting ReadInputs(FaBlockToken stage, bool findMaps, bool separate)
    {
        string? normal = null, specular = null;
        var layout = SpecularLayout.Constant;
        var normalScale = Vector2.Zero;
        var scale = BaseSpecular;
        foreach (var directive in stage.Children.OfType<FaKeyValueToken>())
        {
            string value = directive.Value.Trim();
            float[] numbers = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(Number).ToArray();
            if (numbers.Length == 0) continue;
            switch (directive.Key.ToLowerInvariant())
            {
                case "normalmap" or "normalheightmap":
                    normal = value;
                    normalScale = Vector2.One;
                    break;
                case "normalscale":
                    normalScale = new(numbers[0], numbers.Length > 1 ? numbers[1] : numbers[0]);
                    break;
                case "specmap" or "specularmap":
                    (specular, layout) = (value, SpecularLayout.SpecularGloss);
                    scale = new(1, 1, 1, 0);
                    break;
                // Rend2 accepts the names with a specular channel but reads them like the ones without.
                case "rmomap" or "rmosmap":
                    (specular, layout) = (value, SpecularLayout.RoughnessMetalOcclusion);
                    break;
                case "moxrmap" or "mosrmap":
                    (specular, layout) = (value, SpecularLayout.MetalOcclusionRoughness);
                    break;
                case "ormmap" or "ormsmap":
                    (specular, layout) = (value, SpecularLayout.OcclusionRoughnessMetal);
                    break;
                case "specularreflectance":
                    scale = new(new Vector3(Math.Clamp(numbers[0], 0, 1)), scale.W);
                    break;
                case "specularexponent":
                    scale.W = 1 - MathF.Log(Math.Clamp(numbers[0], 1, 8192)) / MathF.Log(8192);
                    break;
                case "gloss":
                    scale.W = 1 - numbers[0];
                    break;
                case "roughness":
                    scale.W = numbers[0];
                    break;
                case "specularscale" when numbers.Length == 2:
                    scale = new(new Vector3(numbers[0]), 1 - numbers[1]);
                    break;
                case "specularscale" when numbers.Length > 2:
                    scale = new(numbers[0], numbers[1], numbers[2], numbers.Length > 3 ? 1 - numbers[3] : scale.W);
                    break;
            }
        }
        if (separate) scale = NoSpecularMap;
        return new(findMaps, normal, normalScale, specular, layout, scale);

        static float Number(string text) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture,
            out float number) && float.IsFinite(number) ? number : 0;
    }

    private static bool IsWhite(string? path) => "$whiteimage".Equals(path, StringComparison.OrdinalIgnoreCase);

    private static void CheckLighting(FaBlockToken stage, int number, LitStage? lit, List<string> diagnostics)
    {
        var inputs = Rend2Inputs(stage).ToList();
        if (lit?.Lighting is not { } lighting)
        {
            if (inputs.Count > 0)
                diagnostics.Add($"Stage {number}: skipped {string.Join(", ", inputs)}. Rend2 does not light this stage. Use rgbGen lightingDiffuse on models.");
            return;
        }
        if (lit.UsesLightmap)
            diagnostics.Add($"Stage {number}: the preview light replaces baked map lighting.");
        var skipped = inputs.Where(key => key.ToLowerInvariant() is "normalheightmap" or "parallaxdepth" or "parallaxbias" or "cloth"
            or "bumpmap" or "bumpheightmap" or "specglossmap" or "glossmap" or "deluxemap").ToList();
        if (skipped.Count > 0)
        {
            bool height = skipped.RemoveAll(key => key.Equals("normalHeightMap", StringComparison.OrdinalIgnoreCase)) > 0;
            if (height) diagnostics.Add($"Stage {number}: normalHeightMap is previewed without parallax.");
            if (skipped.Count > 0) diagnostics.Add($"Stage {number}: skipped {string.Join(", ", skipped)}. The preview does not model it.");
        }

        // An image of packed channels, and the search for one, both replace the authored scale.
        bool replaced = lighting.Layout switch
        {
            SpecularLayout.SpecularGloss => false,
            SpecularLayout.Constant => lighting.FindMaps,
            _ => !IsWhite(lighting.SpecularMap)
        };
        var scales = inputs.Where(key => key.ToLowerInvariant() is "specularscale" or "specularreflectance"
            or "specularexponent" or "gloss" or "roughness").ToList();
        if (replaced && scales.Count > 0)
            diagnostics.Add($"Stage {number}: Rend2 ignores {string.Join(", ", scales)} here. " +
                "They need specularMap, or a packed map such as rmoMap set to $whiteimage.");
        if (lighting.NormalMap == null && HasDirective(stage, "normalScale"))
            diagnostics.Add($"Stage {number}: Rend2 ignores normalScale without normalMap.");
    }

    /// <summary>Loads authored maps and searches for the ones Rend2 finds by name.</summary>
    private static PreparedLighting PrepareLighting(MaterialPass pass, StageLighting lighting, TextureLoader textures,
        TextureBudget budget, List<string> warnings)
    {
        TextureImage? Load(string path)
        {
            string? problem;
            try
            {
                var loaded = textures.Load(path, TextureUsage.LinearData);
                if (loaded.Diagnostic == null && budget.Include(loaded.Image)) return loaded.Image;
                problem = loaded.Diagnostic ?? $"Preview texture budget exceeded: {path}";
            }
            catch (ArgumentException)
            {
                problem = $"Invalid image path: {path}";
            }
            warnings.Add($"{problem}. Using neutral lighting input.".Replace("..", "."));
            return null;
        }

        string image = pass.Animation?.Paths[0] ?? pass.Path;
        bool search = lighting.FindMaps && !image.StartsWith('$') && !image.StartsWith('*');
        string stem = image[..^Path.GetExtension(image).Length];
        (TextureImage Image, string Path)? Find(string suffix)
        {
            string path = stem + suffix;
            try
            {
                if (!search || textures.Resolve(path) == null) return null;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return null;
            }
            return Load(path) is { } found ? (found, path) : null;
        }

        var normalScale = lighting.NormalScale;
        TextureImage? normal = null;
        string normalText;
        if (lighting.NormalMap != null)
        {
            normal = Load(lighting.NormalMap);
            normalText = normal == null ? "missing" : lighting.NormalMap;
        }
        else if ((Find("_nh") ?? Find("_n")) is { } found)
        {
            normal = found.Image;
            normalScale = Vector2.One;
            normalText = $"{found.Path} (found by name)";
        }
        else normalText = search ? "none (no _nh or _n image)" : "none";

        var layout = lighting.Layout;
        var scale = lighting.SpecularScale;
        TextureImage? specular = null;
        string specularText;
        bool packed = layout is not (SpecularLayout.Constant or SpecularLayout.SpecularGloss);
        if (IsWhite(lighting.SpecularMap))
        {
            specular = layout == SpecularLayout.SpecularGloss ? White : null;
            if (packed) layout = SpecularLayout.Constant;
            specularText = "authored values";
        }
        else
        {
            if (lighting.SpecularMap != null) specular = Load(lighting.SpecularMap);
            specularText = lighting.SpecularMap ?? "";
            if (specular != null)
            {
                // Loading a packed image resets the scale. An aborted stage merge has already replaced it.
                if (packed && scale != NoSpecularMap) scale = PackedMap;
            }
            else
            {
                bool missing = lighting.SpecularMap != null;
                layout = SpecularLayout.Constant;
                specularText = missing ? "missing" : search ? "none (no _specGloss, _rmo or _orm image)" : "none";
                if (missing || lighting.FindMaps) scale = NoSpecularMap;
                (string Suffix, SpecularLayout Layout)[] candidates = [("_specGloss", SpecularLayout.SpecularGloss),
                    ("_rmo", SpecularLayout.RoughnessMetalOcclusion), ("_orm", SpecularLayout.OcclusionRoughnessMetal)];
                foreach (var candidate in candidates)
                {
                    if (Find(candidate.Suffix) is not { } found) continue;
                    (specular, layout) = (found.Image, candidate.Layout);
                    scale = layout == SpecularLayout.SpecularGloss ? new(1, 1, 1, 0) : PackedMap;
                    specularText = $"{found.Path} (found by name)";
                    break;
                }
            }
        }
        return new(normal, normalScale, specular, layout, scale, $"Normal: {normalText}   ·   Specular: {specularText}");
    }
}
