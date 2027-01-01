using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;
using JediEdit.Rendering;

namespace JediEdit.Services.Preview;

/// <summary>A snapshot of an effect. Materials are read from the profile when a renderer is chosen.</summary>
public sealed record EffectPreview(string Name, EffectDefinition Effect, GameProfile Profile)
{
    public PreviewSource? Source { get; init; }

    public bool IsSameEffect(EffectPreview other) =>
        Name == other.Name && Source == other.Source && ReferenceEquals(Profile, other.Profile);
}

/// <summary>Prepared materials for one renderer. <paramref name="ByPrimitive"/> has an index into
/// <paramref name="Materials"/> for each shader of each primitive, nested effects included.</summary>
public sealed record EffectMaterials(ImmutableArray<PreparedMaterial> Materials,
    ImmutableArray<ImmutableArray<int>> ByPrimitive, ImmutableArray<string> Warnings)
{
    internal PreviewWarning[] Links { get; init; } = [];
    public ImmutableArray<EffectModel> Models { get; init; } = [];

    /// <summary>An index into <see cref="Models"/> for each model of each primitive, or -1 when it did not load.</summary>
    public ImmutableArray<ImmutableArray<int>> ModelsByPrimitive { get; init; } = [];

    /// <summary>The model of a copy, or null.</summary>
    public EffectModel? ModelOf(int primitive, in EffectSample sample) => ModelsByPrimitive.IsDefaultOrEmpty || sample.Shader < 0 ||
        ModelsByPrimitive[primitive] is not { IsEmpty: false } models || models[sample.Shader] < 0 ? null : Models[models[sample.Shader]];

    /// <summary>Call on the UI thread, because it reads unsaved shader edits. Models and images load on a worker.</summary>
    public static async Task<EffectMaterials> PrepareAsync(EffectDefinition effect, GameProfile profile, GameRenderer target,
        CancellationToken cancellation = default)
    {
        var indices = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var compiled = new List<CompiledMaterial>();
        var warnings = effect.Problems.ToList();
        var links = new List<PreviewWarning>();
        void Link(EffectPrimitive p, string message)
        {
            if (p.SourceFile != null && p.SourceBlock != null && message.Length > 0)
                links.Add(new(p.SourceFile, null, p.SourceBlock, p.Label, message));
        }
        var loaded = effect.Nested.Select(e => e.Name).Append(effect.Name).ToHashSet();
        var withoutMaterial = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var byPrimitive = ImmutableArray.CreateBuilder<ImmutableArray<int>>();
        var primitives = effect.AllPrimitives;
        foreach (var primitive in primitives)
        {
            Link(primitive, Limitations(primitive));
            foreach (string child in primitive.Starts)
                if (!loaded.Contains(EffectLoader.Key(child))) Link(primitive, $"Missing effect '{child}'.");
            bool draws = primitive.IsDrawn && primitive.Type is not (EffectPrimitiveType.Light or EffectPrimitiveType.Emitter);
            if (draws && primitive.Shaders.IsEmpty)
                warnings.Add(primitive.Type == EffectPrimitiveType.Flash
                    ? $"{primitive.Label} has no shader. The game does not draw it."
                    : $"{primitive.Label} has no shader. Showing a checkerboard.");
            if (draws && primitive.Shaders.IsEmpty) Link(primitive, warnings[^1]);
            byPrimitive.Add(draws ? [.. primitive.Shaders.Select(shader => Include(shader, primitive))] : []);
        }

        foreach (var (name, labels) in withoutMaterial)
        {
            string users = string.Join(", ", labels.Take(3)) + (labels.Count > 3 ? $" and {labels.Count - 3} more" : "");
            warnings.Add($"{users}: '{name}' has no material. The game only shows a plain image with the useAlpha flag.");
        }

        var (models, modelsByPrimitive) = await LoadModelsAsync();
        return await Task.Run(() =>
        {
            var budget = new MaterialCompiler.TextureBudget();
            var prepared = ImmutableArray.CreateBuilder<PreparedMaterial>(compiled.Count);
            foreach (var material in compiled)
            {
                cancellation.ThrowIfCancellationRequested();
                var ready = MaterialCompiler.Prepare(material, profile.Textures, cancellation, budget);
                // Turning copies have no tangents.
                if (ready.IsLit) ready = ready with { Passes = ready.Passes.ToArray().Select(WithoutNormalMap).ToArray() };
                warnings.AddRange(material.Diagnostics.Select(d => $"{material.Name} · {d}"));
                foreach (var pass in ready.Passes.Span)
                    if (pass.Diagnostic != null) warnings.Add($"{material.Name} · Stage {pass.Definition.Stage} · {pass.Diagnostic}");
                if (material.Diagnostics.Count != 0 || ready.Passes.ToArray().Any(p => p.Diagnostic != null))
                {
                    var issue = material.Diagnostics.FirstOrDefault() ?? ready.Passes.ToArray().First(p => p.Diagnostic != null).Diagnostic;
                    for (int i = 0; i < byPrimitive.Count; i++)
                        if (byPrimitive[i].Contains(prepared.Count)) Link(primitives[i], $"{material.Name} · {issue}");
                }
                prepared.Add(ready);
            }

            return new EffectMaterials(prepared.ToImmutable(), byPrimitive.ToImmutable(), [.. warnings.Distinct()])
            {
                Models = models, ModelsByPrimitive = modelsByPrimitive, Links = links.Distinct().ToArray()
            };
        }, cancellation);

        async Task<(ImmutableArray<EffectModel>, ImmutableArray<ImmutableArray<int>>)> LoadModelsAsync()
        {
            var emitters = primitives.Where(p => p.Type == EffectPrimitiveType.Emitter && p.IsDrawn).ToList();
            if (emitters.Count == 0) return ([], []);
            var names = emitters.SelectMany(p => p.Models).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var loaded = await Task.Run(() => names.ConvertAll(name =>
            {
                cancellation.ThrowIfCancellationRequested();
                try
                {
                    return (Model: EffectModel.Load(profile, name, cancellation), Error: "");
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                    or ArgumentException or OverflowException)
                {
                    return (Model: (EffectModel?)null, Error: ex.Message);
                }
            }), cancellation);

            var ready = ImmutableArray.CreateBuilder<EffectModel>();
            var places = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            // The same name can be a sprite too, which has other colours.
            var surfaces = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < names.Count; i++)
            {
                if (loaded[i].Model is not { } model)
                {
                    places.Add(names[i], -1);
                    foreach (var emitter in emitters.Where(p => p.Models.Contains(names[i])))
                        Link(emitter, $"Model '{names[i]}' cannot be shown.");
                    warnings.Add($"Model '{names[i]}' cannot be shown. {loaded[i].Error}");
                    continue;
                }

                places.Add(names[i], ready.Count);
                ready.Add(model with { Parts = [.. model.Parts.Select(part => part with { Material = Surface(part.Shader) })] });
            }

            return (ready.ToImmutable(), [.. primitives.Select(p => p.Type == EffectPrimitiveType.Emitter
                ? p.Models.Select(name => places[name]).ToImmutableArray() : [])]);

            int Surface(string name)
            {
                if (surfaces.TryGetValue(name, out int index)) return index;
                surfaces.Add(name, compiled.Count);
                compiled.Add(ModelMaterialResolver.Compile(profile, name, target).Material with { Name = name });
                return compiled.Count - 1;
            }
        }

        static PreparedPass WithoutNormalMap(PreparedPass pass) =>
            pass.Lighting is { Normal: not null } lighting ? pass with { Lighting = lighting with { Normal = null } } : pass;

        int Include(string name, EffectPrimitive primitive)
        {
            var block = ModelMaterialResolver.Find(profile, name, target)?.ResolveBlock();
            var material = block == null ? null : MaterialCompiler.Compile(block, target: target, entityColor: true);
            bool image = material == null || material.Passes.Count == 0;
            if (block == null && primitive.Type is not (EffectPrimitiveType.Flash or EffectPrimitiveType.Decal) && !primitive.Flags.HasFlag(EffectFlags.UseAlpha))
            {
                Link(primitive, $"'{name}' has no material.");
                if (!withoutMaterial.TryGetValue(name, out var labels)) withoutMaterial.Add(name, labels = []);
                if (!labels.Contains(primitive.Label)) labels.Add(primitive.Label);
            }

            if (indices.TryGetValue(name, out int index)) return index;
            if (image)
            {
                // The game draws a bare image like a menu picture.
                var pass = new MaterialPass(1, name, TextureAddress.Repeat, TextureUsage.SrgbColor)
                {
                    Rgb = ColourSource.Vertex, Alpha = ColourSource.Vertex, Blend = BlendMode.Alpha,
                    Depth = DepthComparison.Disabled, WriteDepth = false
                };
                if (block != null) pass = pass with { Alpha = ColourSource.Identity, Blend = BlendMode.Add, Depth = DepthComparison.LessOrEqual };
                material = new(name, [pass], block == null ? []
                    : [.. material!.Diagnostics, "No supported stages. Trying the material name as an image."], material?.Faces ?? VisibleFaces.Front);
            }

            indices.Add(name, compiled.Count);
            compiled.Add(material! with { Name = name });
            return compiled.Count - 1;
        }
    }

    /// <summary>What the preview leaves out of a primitive, or an empty string.</summary>
    public static string Limitations(EffectPrimitive primitive)
    {
        var flags = primitive.Flags;
        var notes = new List<string>();
        switch (primitive.Type)
        {
            case EffectPrimitiveType.Sound: return "Play effect sounds to hear it.";
            case EffectPrimitiveType.CameraShake: return "The preview camera does not shake.";
            case EffectPrimitiveType.FxRunner: return primitive.PlayFx.IsEmpty ? "It names no effect to start." : "";
            case EffectPrimitiveType.Decal: return "Only shown on test planes, with Impacts in the options.";
            case EffectPrimitiveType.Emitter when primitive.Models.IsEmpty && primitive.Starts.IsEmpty:
                return "It has no model and no effects to leave behind.";
        }

        if (primitive.SpawnFlags.HasFlag(EffectSpawnFlags.AffectedByWind)) notes.Add("Wind is approximate.");
        if (primitive.Collides) notes.Add("Collides with test planes when Impacts is enabled.");
        if (primitive.Moves && flags.HasFlag(EffectFlags.PaperPhysics)) notes.Add("Tumbling paper is approximate.");
        if (primitive.IsTraced)
            notes.Add($"It ends after {EffectMotion.TraceLength:0} units when there is no surface to hit.");
        if (primitive.Type == EffectPrimitiveType.OrientedParticle && primitive.Origin2 != default)
            notes.Add("origin2 only turns it when the effect is attached to a model.");
        if (flags.HasFlag(EffectFlags.PlayerView) && primitive.Type == EffectPrimitiveType.Particle)
            notes.Add("The game draws this on the screen, not in the world.");
        if (flags.HasFlag(EffectFlags.DepthHack)) notes.Add("The game draws this in front of the weapon.");
        return string.Join(" ", notes);
    }
}
