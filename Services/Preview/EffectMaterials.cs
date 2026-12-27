using System;
using System.Collections.Generic;
using System.Collections.Immutable;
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
/// <paramref name="Materials"/> for each shader of each primitive.</summary>
public sealed record EffectMaterials(ImmutableArray<PreparedMaterial> Materials,
    ImmutableArray<ImmutableArray<int>> ByPrimitive, ImmutableArray<string> Warnings)
{
    /// <summary>Call on the UI thread, because it reads unsaved shader edits. Images load on a worker.</summary>
    public static Task<EffectMaterials> PrepareAsync(EffectDefinition effect, GameProfile profile, GameRenderer target,
        CancellationToken cancellation = default)
    {
        var indices = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var compiled = new List<CompiledMaterial>();
        var warnings = new List<string>();
        var withoutMaterial = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var byPrimitive = ImmutableArray.CreateBuilder<ImmutableArray<int>>();
        foreach (var primitive in effect.Primitives)
        {
            bool draws = primitive.IsDrawn && primitive.Type != EffectPrimitiveType.Light;
            if (draws && primitive.Shaders.IsEmpty)
                warnings.Add(primitive.Type == EffectPrimitiveType.Flash
                    ? $"{primitive.Label} has no shader. The game does not draw it."
                    : $"{primitive.Label} has no shader. Showing a checkerboard.");
            byPrimitive.Add(draws ? [.. primitive.Shaders.Select(shader => Include(shader, primitive))] : []);
        }

        foreach (var (name, labels) in withoutMaterial)
        {
            string users = string.Join(", ", labels.Take(3)) + (labels.Count > 3 ? $" and {labels.Count - 3} more" : "");
            warnings.Add($"{users}: '{name}' has no material. The game only shows a plain image with the useAlpha flag.");
        }

        return Task.Run(() =>
        {
            var budget = new MaterialCompiler.TextureBudget();
            var prepared = ImmutableArray.CreateBuilder<PreparedMaterial>(compiled.Count);
            foreach (var material in compiled)
            {
                cancellation.ThrowIfCancellationRequested();
                var ready = MaterialCompiler.Prepare(material, profile.Textures, cancellation, budget);
                warnings.AddRange(material.Diagnostics.Select(d => $"{material.Name} · {d}"));
                foreach (var pass in ready.Passes.Span)
                    if (pass.Diagnostic != null) warnings.Add($"{material.Name} · Stage {pass.Definition.Stage} · {pass.Diagnostic}");
                prepared.Add(ready);
            }

            return new EffectMaterials(prepared.ToImmutable(), byPrimitive.ToImmutable(), [.. warnings.Distinct()]);
        }, cancellation);

        int Include(string name, EffectPrimitive primitive)
        {
            var block = ModelMaterialResolver.Find(profile, name, target)?.ResolveBlock();
            var material = block == null ? null : MaterialCompiler.Compile(block, target: target, entityColor: true);
            bool image = material == null || material.Passes.Count == 0;
            if (block == null && primitive.Type != EffectPrimitiveType.Flash && !primitive.Flags.HasFlag(EffectFlags.UseAlpha))
            {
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
            case EffectPrimitiveType.Sound: return "Not played in the preview.";
            case EffectPrimitiveType.CameraShake: return "The preview camera does not shake.";
            case EffectPrimitiveType.FxRunner: return "Nested effects are not shown yet.";
        }

        if (!primitive.IsDrawn) return "Not shown yet.";
        if ((flags & (EffectFlags.UsePhysics | EffectFlags.ExpensivePhysics)) != 0) notes.Add("Collisions are not shown.");
        if ((flags & (EffectFlags.ImpactFx | EffectFlags.DeathFx | EffectFlags.EmitFx)) != 0 ||
            primitive.SpawnFlags.HasFlag(EffectSpawnFlags.TraceImpactFx))
            notes.Add("Nested effects are not shown yet.");
        if (primitive.Type == EffectPrimitiveType.Line && primitive.SpawnFlags.HasFlag(EffectSpawnFlags.Org2FromTrace))
            notes.Add($"The line ends after {EffectMotion.TraceLength:0} units, because there is no surface to hit.");
        if (primitive.Type == EffectPrimitiveType.OrientedParticle && primitive.Origin2 != default)
            notes.Add("origin2 only turns it when the effect is attached to a model.");
        if (flags.HasFlag(EffectFlags.PlayerView) && primitive.Type == EffectPrimitiveType.Particle)
            notes.Add("The game draws this on the screen, not in the world.");
        if (flags.HasFlag(EffectFlags.DepthHack)) notes.Add("The game draws this in front of the weapon.");
        return string.Join(" ", notes);
    }
}
