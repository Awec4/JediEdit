using System;
using System.Numerics;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

/// <summary>Append both effect streams to the posed model, retaining its depth buffer and tangent space.</summary>
internal sealed class CombinedFrame(ModelEffects effects)
{
    internal ModelEffects Effects => effects;
    internal TimeSpan Time { get; set; }
    internal Matrix4x4? Placement { get; set; }
    private PreviewVertex[] _vertices = [];
    private MaterialBatch[] _batches = [];
    private Vector4[] _tangents = [];
    private readonly PreparedMaterial[] _library =
        [.. effects.Burst?.Library.ToArray() ?? [], .. effects.Trail?.Library.ToArray() ?? []];

    internal PreviewFrame Build(PreviewFrame model, OrbitCamera camera, float aspect)
    {
        if (Placement is not { } anchor) return model;
        var burst = effects.Burst?.Build(Time, camera, aspect, anchor) ?? default;
        var trail = effects.Trail?.Build(Time, camera, aspect, effects.Projectile(anchor, Time)) ?? default;
        if (burst.Vertices.IsEmpty && trail.Vertices.IsEmpty)
            return model with { Material = model.Material with { Library = _library } };
        int count = model.Vertices.Length + burst.Vertices.Length + trail.Vertices.Length;
        int batches = model.Material.Batches.Length + burst.Batches.Length + trail.Batches.Length;
        if (count > _vertices.Length) _vertices = new PreviewVertex[count];
        if (batches > _batches.Length) _batches = new MaterialBatch[batches];
        model.Vertices.CopyTo(_vertices);
        model.Material.Batches.CopyTo(_batches);
        int first = model.Vertices.Length, index = model.Material.Batches.Length;
        Append(burst.Vertices, burst.Batches);
        Append(trail.Vertices, trail.Batches);
        if (!model.Tangents.IsEmpty)
        {
            if (_tangents.Length < count) _tangents = new Vector4[count];
            model.Tangents.CopyTo(_tangents);
        }
        return model with
        {
            Vertices = _vertices.AsMemory(0, count),
            Tangents = model.Tangents.IsEmpty ? default : _tangents.AsMemory(0, count),
            Material = model.Material with { Batches = _batches.AsMemory(0, batches), Library = _library }
        };

        void Append(ReadOnlyMemory<PreviewVertex> vertices, ReadOnlyMemory<MaterialBatch> ranges)
        {
            vertices.CopyTo(_vertices.AsMemory(first));
            foreach (var batch in ranges.Span)
                _batches[index++] = batch with { First = first + batch.First, Start = batch.Start + model.SampleTime - Time };
            first += vertices.Length;
        }
    }
}
