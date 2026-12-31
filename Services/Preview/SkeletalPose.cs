using System;
using System.Numerics;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

/// <summary>Per-player scratch space for a shared Ghoul2 skeleton.</summary>
public sealed class SkeletalPose(GlaAnimation animation)
{
    private readonly GlaTransform[] _first = new GlaTransform[animation.Bones.Length];
    private readonly GlaTransform[] _second = new GlaTransform[animation.Bones.Length];

    private readonly bool[] _branch = new bool[animation.Bones.Length];
    private GlaTransform[]? _upperFirst, _upperSecond;

    public void Evaluate(Md3Sample sample, Span<Matrix4x4> matrices, int startBone = -1, Md3Sample secondary = default)
    {
        animation.Sample(sample.First, _first);
        if (sample.Fraction != 0) animation.Sample(sample.Second, _second);
        if ((uint)startBone < _branch.Length)
        {
            animation.Sample(secondary.First, _upperFirst ??= new GlaTransform[_branch.Length]);
            if (secondary.Fraction != 0)
                animation.Sample(secondary.Second, _upperSecond ??= new GlaTransform[_branch.Length]);
        }
        foreach (int i in animation.ParentFirst)
        {
            var bone = animation.Bones[i];
            bool upper = _branch[i] = i == startBone || (bone.Parent >= 0 && _branch[bone.Parent]);
            float t = upper ? secondary.Fraction : sample.Fraction;
            var a = (upper ? _upperFirst! : _first)[i];
            Matrix4x4 local;
            if (t == 0)
            {
                local = Matrix4x4.CreateFromQuaternion(a.Rotation);
                local.Translation = a.Translation;
            }
            else
            {
                // MDXA stores bind-corrected transforms. Recover the moving joint
                // origin before blending, then remove the bind offset exactly once.
                var b = (upper ? _upperSecond! : _second)[i];
                var pivot = bone.BindPose.Translation;
                var from = Vector3.Transform(pivot, a.Rotation) + a.Translation;
                var to = Vector3.Transform(pivot, b.Rotation) + b.Translation;
                local = Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(Quaternion.Slerp(a.Rotation, b.Rotation, t)));
                local.Translation = Vector3.Lerp(from, to, t) - Vector3.TransformNormal(pivot, local);
            }
            matrices[i] = bone.Parent < 0 ? local : local * matrices[bone.Parent];
        }
    }

    public static MeshVertex Skin(GlmSurface surface, int index, ReadOnlySpan<Matrix4x4> matrices)
    {
        var vertex = surface.Vertices[index];
        var position = Vector3.Zero;
        var normal = Vector3.Zero;
        foreach (var weight in surface.Weights[index])
        {
            ref readonly var matrix = ref matrices[weight.BoneIndex];
            position += Vector3.Transform(vertex.Position, matrix) * weight.Weight;
            normal += Vector3.TransformNormal(vertex.Normal, matrix) * weight.Weight;
        }
        return new(position, normal.LengthSquared() > 1e-10f ? Vector3.Normalize(normal) : vertex.Normal);
    }
}
