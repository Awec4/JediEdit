using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;
using JediEdit.Rendering;

namespace JediEdit.Services.Preview;

public readonly record struct EffectModelVertex(Vector3 Position, Vector3 Normal, Vector2 UV);

/// <summary>Triangles of a model that share a material.</summary>
/// <param name="Material">Index into <see cref="EffectMaterials.Materials"/>.</param>
public readonly record struct EffectModelPart(string Shader, ReadOnlyMemory<EffectModelVertex> Vertices, int Material = -1);

/// <summary>The first pose of a model in game units. All copies of all emitters share it.</summary>
/// <param name="Radius">Distance of the furthest vertex from the origin.</param>
public sealed record EffectModel(string Name, ImmutableArray<EffectModelPart> Parts, float Radius)
{
    /// <summary>Throws an <see cref="IOException"/> or <see cref="InvalidDataException"/> when there is no usable model.</summary>
    public static EffectModel Load(GameProfile profile, string name, CancellationToken cancellation)
    {
        // Without a skeleton the game does not draw .glm models here.
        if (name.EndsWith(".glm", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Emitters need an .md3 model.");
        var source = AssetReferences.FindSource(profile, new AssetReference("modelPath", name))
            ?? throw new FileNotFoundException("The model was not found.");
        return Create(name, Md3Reader.Read(AssetResolver.ReadSource(source, AssetResolver.MaxAssetBytes, cancellation),
            cancellation, maxPoses: 1));
    }

    public static EffectModel Create(string name, Md3Model model)
    {
        if (model.Surfaces.Sum(s => (long)s.Indices.Length) > EffectScene.MaxVertices)
            throw new InvalidDataException("The model has too many triangles.");
        var parts = new Dictionary<string, List<EffectModelVertex>>(StringComparer.OrdinalIgnoreCase);
        float radius = 0;
        foreach (var surface in model.Surfaces)
        {
            string shader = surface.Shaders.FirstOrDefault().Name ?? "";
            if (!parts.TryGetValue(shader, out var vertices)) parts.Add(shader, vertices = []);
            foreach (int index in surface.Indices)
            {
                var vertex = surface.Frames[0][index];
                vertices.Add(new(vertex.Position, vertex.Normal, surface.TextureCoordinates[index]));
                radius = Math.Max(radius, vertex.Position.Length());
            }
        }

        return new(name, [.. parts.Select(p => new EffectModelPart(p.Key, p.Value.ToArray()))], radius);
    }
}
