using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;

namespace JediEdit.Services.Preview;

public static partial class MaterialCompiler
{
    private static string Describe(FaKeyValueToken directive) =>
        string.IsNullOrEmpty(directive.Value) ? directive.Key : $"{directive.Key} {directive.Value}";

    private static void CheckMaterialInputs(FaBlockToken material, List<string> diagnostics)
    {
        foreach (var directive in material.Children.OfType<FaKeyValueToken>())
        {
            string name = Describe(directive);
            switch (directive.Key.ToLowerInvariant())
            {
                case "deformvertexes" or "deformvertices" or "deform" or "tesssize":
                    diagnostics.Add($"Skipped {name}. Preview geometry remains undeformed.");
                    break;
                case "surfaceparm" when directive.Value.Trim().ToLowerInvariant() is "sky" or "fog" or "portal" or "water":
                case "fogparms" or "skyparms" or "portal" or "sun" or "q3map_sun" or "q3map_sunext"
                    or "surfacelight" or "q3map_surfacelight" or "lightcolor" or "light" or "q3map_lightimage":
                    diagnostics.Add($"Skipped {name}. Requires a map scene or baked lighting.");
                    break;
            }
        }
    }

    /// <summary>The stage directives that only Rend2 reads, as spelled in the file.</summary>
    private static IEnumerable<string> Rend2Inputs(FaBlockToken stage) =>
        stage.Children.OfType<FaKeyValueToken>()
            .Select(d => d.Key)
            .Where(key => key.ToLowerInvariant() is "normalmap" or "bumpmap" or "normalheightmap" or "bumpheightmap"
                or "normalscale" or "parallaxdepth" or "specularmap" or "specularscale" or "specularreflectance"
                or "specmap" or "specglossmap" or "gloss" or "glossmap" or "rmomap" or "rmosmap" or "ormmap"
                or "ormsmap" or "moxrmap" or "mosrmap" or "specularexponent" or "parallaxbias" or "cloth"
                or "roughness" or "deluxemap")
            .Distinct(StringComparer.OrdinalIgnoreCase);

    private static bool SkipSpriteStage(FaBlockToken stage, int number, List<string> diagnostics)
    {
        var directives = stage.Children.OfType<FaKeyValueToken>();
        bool sprites = directives.Any(d => d.Key.Equals("surfaceSprites", StringComparison.OrdinalIgnoreCase));
        foreach (var directive in directives)
        {
            if (directive.Key.Equals("surfaceSprites", StringComparison.OrdinalIgnoreCase) ||
                directive.Key.StartsWith("ss", StringComparison.OrdinalIgnoreCase))
            {
                diagnostics.Add($"Stage {number}: skipped {Describe(directive)}. Surface sprites require a map surface.");
            }
            else if (!sprites && directive.Key.ToLowerInvariant() is "tcgen" or "texgen" &&
                     directive.Value.Trim().ToLowerInvariant() is not ("texture" or "base"))
            {
                diagnostics.Add($"Stage {number}: skipped {Describe(directive)}. Using the shape’s base UVs.");
            }
        }
        return sprites;
    }

    private static string? UnavailableInput(string path)
    {
        if (path.Equals("$whiteimage", StringComparison.OrdinalIgnoreCase)) return null;
        if (path.StartsWith("$lightmap", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("$deluxemap", StringComparison.OrdinalIgnoreCase))
            return $"{path} needs baked map lighting. Using white.";
        return path.StartsWith('$') || path.StartsWith('*')
            ? $"{path} is unavailable on preview geometry. Using white." : null;
    }
}
