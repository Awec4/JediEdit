using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Rendering;

namespace JediEdit.Services.Preview;

public static class ModelMaterialResolver
{
    // Capture winning blocks, including in-memory edits, before loading images off the UI thread.
    public static Task<ModelPreviewScene> PrepareAsync(ModelPreviewScene scene, GameProfile profile,
        CancellationToken cancellation = default, GameRenderer target = GameRenderer.Classic)
    {
        var replaced = new List<string>();
        var materials = new Dictionary<string, CompiledMaterial>(StringComparer.OrdinalIgnoreCase);
        foreach (var surface in scene.Surfaces)
        {
            cancellation.ThrowIfCancellationRequested();
            if (materials.ContainsKey(surface.Shader)) continue;
            var (material, entry) = Compile(profile, surface.Shader, target);
            if (entry?.Extension == ".mtr") replaced.Add($"{entry.BlockPath} from {ShaderResolver.Describe(entry.File)}");
            materials.Add(surface.Shader, material);
        }
        if (replaced.Count > 0)
            scene = scene with { Summary = $"{scene.Summary}{Environment.NewLine}Rend2 materials: {string.Join(", ", replaced)}" };
        return Task.Run(() => Prepare(scene, materials, profile.Textures, cancellation), cancellation);
    }

    /// <summary>The material of a model surface, or its name as an image. Call on the UI thread.</summary>
    internal static (CompiledMaterial Material, GameEntry? Entry) Compile(GameProfile profile, string path, GameRenderer target)
    {
        var entry = Find(profile, path, target);
        var material = entry?.ResolveBlock() is { } block ? MaterialCompiler.Compile(block, modelLighting: true, target) : null;
        if (material == null || material.Passes.Count == 0)
        {
            var diagnostics = material?.Diagnostics.ToList() ?? [];
            if (material != null) diagnostics.Add("No supported stages. Trying the material name as an image.");
            if (entry == null && target == GameRenderer.Rend2 && Find(profile, path, GameRenderer.Classic) is { } omitted)
                diagnostics.Add(profile.Shaders.UnavailableReplacement(omitted.File) is { } unread
                    ? $"Rend2 reads {ShaderResolver.Describe(unread)}, but its text was not loaded."
                    : $"Rend2 has no definition. A .mtr file replaces {omitted.File.EntryPath} and omits it.");
            if (path.Length == 0) diagnostics.Add("No material assigned. Using neutral lighting.");
            var pass = new MaterialPass(1, path.Length == 0 ? "$whiteimage" : path,
                TextureAddress.Repeat, TextureUsage.SrgbColor) { Rgb = ColourSource.Vertex };
            // Rend2 lights a bare image like a stage with rgbGen lightingDiffuse.
            if (target == GameRenderer.Rend2)
                pass = pass with { Rgb = ColourSource.Identity, Lighting = MaterialCompiler.ImageLighting };
            material = new(path, [pass], diagnostics, material?.Faces ?? VisibleFaces.Front);
        }
        return (material, entry);
    }

    internal static GameEntry? Find(GameProfile profile, string name, GameRenderer renderer) =>
        profile.Shaders.ResolveReference(name, renderer);

    private static ModelPreviewScene Prepare(ModelPreviewScene scene,
        Dictionary<string, CompiledMaterial> materials, TextureLoader textures, CancellationToken cancellation)
    {
        var budget = new MaterialCompiler.TextureBudget();
        var prepared = new Dictionary<string, PreparedMaterial>(StringComparer.OrdinalIgnoreCase);
        var warnings = new List<string>();
        var inputs = new List<string>();
        if (scene.Warnings.Length != 0) warnings.Add(scene.Warnings);
        var batches = new List<MaterialBatch>();
        var duration = TimeSpan.Zero;
        foreach (var surface in scene.Surfaces)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!prepared.TryGetValue(surface.Shader, out var material))
            {
                var compiled = materials[surface.Shader];
                material = MaterialCompiler.Prepare(compiled, textures, cancellation, budget);
                prepared.Add(surface.Shader, material);
                string prefix = surface.Shader.Length == 0 ? surface.Name : $"{surface.Name} · {surface.Shader}";
                foreach (var pass in material.Passes.Span)
                    if (pass.Lighting is { } lighting && (lighting.Normal != null || lighting.Specular != null))
                        inputs.Add($"{surface.Name}: {lighting.Summary}");
                foreach (string warning in compiled.Diagnostics) warnings.Add($"{prefix} · {warning}");
                foreach (var pass in material.Passes.Span)
                    if (pass.Diagnostic != null)
                        warnings.Add($"{prefix} · Stage {pass.Definition.Stage} · {pass.Diagnostic}");
                if (compiled.Passes.Any(p => p.Animation != null || p.RgbWave != null ||
                        p.AlphaWave != null || !p.Modifiers.IsEmpty) && compiled.Duration > duration)
                    duration = compiled.Duration;
            }
            batches.Add(new(surface.First, surface.Count, material));
        }
        if (scene.BladeRange is { Count: > 0 } blades)
        {
            var pass = new MaterialPass(1, "$whiteimage", TextureAddress.Repeat, TextureUsage.SrgbColor)
                { Rgb = ColourSource.Vertex, Glow = true };
            var material = new CompiledMaterial("Saber blades", [pass], [], VisibleFaces.Both);
            batches.Add(new(blades.First, blades.Count, MaterialCompiler.Prepare(material, textures, cancellation, budget)));
        }
        // Draw opaque surfaces first so translucent passes can depth-test against the whole model.
        return scene with
        {
            Batches = batches.OrderBy(b => !b.Material.Passes.Span[0].Definition.WriteDepth).ToArray(),
            Warnings = string.Join(Environment.NewLine, warnings.Distinct()),
            MaterialDuration = duration,
            Summary = inputs.Count == 0 ? scene.Summary
                : $"{scene.Summary}{Environment.NewLine}Rend2 inputs{Environment.NewLine}{string.Join(Environment.NewLine, inputs)}"
        };
    }
}
