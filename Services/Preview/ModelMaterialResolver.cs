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
        CancellationToken cancellation = default, GameRenderer target = GameRenderer.Classic,
        IReadOnlySet<int>? selected = null, CompiledMaterial? replacement = null)
    {
        var replaced = new List<string>();
        if (replacement != null && selected != null)
            scene = scene.OverrideShader(selected, replacement.Name);
        var materials = new Dictionary<string, (CompiledMaterial Material, string Source)>(StringComparer.OrdinalIgnoreCase);
        foreach (var surface in scene.Surfaces)
        {
            cancellation.ThrowIfCancellationRequested();
            if (materials.ContainsKey(surface.Shader)) continue;
            var (material, entry) = Compile(profile, surface.Shader, target);
            if (entry?.Extension == ".mtr") replaced.Add($"{entry.BlockPath} from {ShaderResolver.Describe(entry.File)}");
            materials.Add(surface.Shader, (material, entry == null ? "image" : ShaderResolver.Describe(entry.File)));
        }
        if (replaced.Count > 0)
            scene = scene with { Summary = $"{scene.Summary}{Environment.NewLine}Rend2 materials: {string.Join(", ", replaced)}" };
        return Task.Run(() => Prepare(scene, materials, profile.Textures, cancellation, selected, replacement), cancellation);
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

    internal static void Invalidate(ModelPreviewScene scene, TextureLoader textures)
    {
        var images = new HashSet<TextureImage>(ReferenceEqualityComparer.Instance);
        foreach (var batch in scene.Batches.Span)
        foreach (var pass in batch.Material.Passes.Span)
        {
            images.Add(pass.Image);
            foreach (var frame in pass.Frames.Span) images.Add(frame);
            if (pass.Lighting?.Normal is { } normal) images.Add(normal);
            if (pass.Lighting?.Specular is { } specular) images.Add(specular);
        }
        textures.Invalidate(images);
    }

    private static ModelPreviewScene Prepare(ModelPreviewScene scene,
        Dictionary<string, (CompiledMaterial Material, string Source)> materials, TextureLoader textures, CancellationToken cancellation,
        IReadOnlySet<int>? selected, CompiledMaterial? replacement)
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
            bool applied = replacement != null && selected?.Contains(surface.Index) == true;
            string key = applied ? "\0override" : surface.Shader;
            if (!prepared.TryGetValue(key, out var material))
            {
                var (compiled, source) = applied ? (replacement!, "override") : materials[surface.Shader];
                material = MaterialCompiler.Prepare(compiled, textures, cancellation, budget) with
                {
                    SourceDetails = source + Environment.NewLine + string.Join(Environment.NewLine,
                        compiled.Passes.SelectMany(p => p.TexturePaths()).Distinct(StringComparer.OrdinalIgnoreCase).Select(Describe))
                };
                prepared.Add(key, material);
                string prefix = surface.Shader.Length == 0 ? surface.Name : $"{surface.Name} · {surface.Shader}";
                foreach (var pass in material.Passes.Span)
                    if (pass.Lighting is { } lighting && (lighting.Normal != null || lighting.Specular != null))
                        inputs.Add($"{surface.Name}: {lighting.Summary}");
                foreach (string warning in compiled.Diagnostics) warnings.Add($"{prefix} · {warning}");
                foreach (var pass in material.Passes.Span)
                    if (pass.Diagnostic != null)
                        warnings.Add($"{prefix} · Stage {pass.Definition.Stage} · {pass.Diagnostic}");
                if ((!compiled.Bulges.IsEmpty || compiled.Passes.Any(p => p.Animation != null || p.RgbWave != null ||
                        p.AlphaWave != null || !p.Modifiers.IsEmpty)) && compiled.Duration > duration)
                    duration = compiled.Duration;
            }
            batches.Add(new(surface.First, surface.Count, material) { Owner = surface.Owner });
        }
        string Describe(string path)
        {
            cancellation.ThrowIfCancellationRequested();
            if (path.StartsWith('$')) return path;
            try
            {
                if (textures.Resolve(path) is { } asset) return $"{asset.EntryName} · {asset.ArchivePath ?? asset.LoosePath}";
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or InvalidDataException or UnauthorizedAccessException) { }
            return $"{path} · missing";
        }

        AddBlades(scene, 0, 0);
        foreach (var item in scene.Items) AddBlades(item.Child, item.First, item.Id);

        void AddBlades(ModelPreviewScene model, int offset, int owner)
        {
            if (model.BladeRange is not { Count: > 0 } blades) return;
            var pass = new MaterialPass(1, "$whiteimage", TextureAddress.Repeat, TextureUsage.SrgbColor)
                { Rgb = ColourSource.Vertex, Glow = true };
            var material = new CompiledMaterial("Saber blades", [pass], [], VisibleFaces.Both);
            batches.Add(new(offset + blades.First, blades.Count, MaterialCompiler.Prepare(material, textures, cancellation, budget)) { Owner = owner });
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
