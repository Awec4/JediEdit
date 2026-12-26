using System.Collections.Immutable;
using System.Numerics;
using JediEdit.Services.Preview;

namespace JediEdit.Models.Preview;

public sealed record GlaBone(string Name, int Flags, int Parent, Matrix4x4 BindPose, Matrix4x4 InverseBindPose);

public readonly record struct GlaTransform(Quaternion Rotation, Vector3 Translation);

/// <summary>Shared compressed animation. Each caller chooses its own frame.</summary>
public sealed class GlaAnimation
{
    private readonly byte[] _data;

    internal GlaAnimation(byte[] data, ImmutableArray<GlaBone> bones, int frameCount, ImmutableArray<int> order)
    {
        _data = data;
        Bones = bones;
        FrameCount = frameCount;
        ParentFirst = order;
    }

    public ImmutableArray<GlaBone> Bones { get; }
    public ImmutableArray<int> ParentFirst { get; }
    public int FrameCount { get; }

    public ImmutableArray<GlaTransform> Sample(int frame) => GlaReader.Sample(_data, Bones.Length, FrameCount, frame);

    internal Matrix4x4[] SkinMatrices(int frame)
    {
        var samples = Sample(frame);
        var matrices = new Matrix4x4[Bones.Length];
        foreach (int i in ParentFirst)
        {
            var local = Matrix4x4.CreateFromQuaternion(samples[i].Rotation);
            local.Translation = samples[i].Translation;
            // Vehicle skinning uses row vectors. Compressed transforms already include the bind correction.
            int parent = Bones[i].Parent;
            matrices[i] = parent < 0 ? local : local * matrices[parent];
        }
        return matrices;
    }
}
