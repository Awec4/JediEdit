using System;
using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using JediEdit.Services.Preview;

namespace JediEdit.Models.Preview;

public sealed record GlaBone(string Name, int Flags, int Parent, Matrix4x4 BindPose, Matrix4x4 InverseBindPose);

public readonly record struct GlaTransform(Quaternion Rotation, Vector3 Translation);

/// <summary>Shared compressed animation. Each caller chooses its own frame.</summary>
public sealed class GlaAnimation
{
    private readonly byte[] _data;
    internal ReadOnlySpan<byte> Data => _data;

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

    public ImmutableArray<GlaTransform> Sample(int frame)
    {
        var samples = new GlaTransform[Bones.Length];
        Sample(frame, samples);
        return ImmutableCollectionsMarshal.AsImmutableArray(samples);
    }

    internal void Sample(int frame, Span<GlaTransform> samples) =>
        GlaReader.Sample(_data, samples, FrameCount, frame);

    private volatile bool _validated;

    // A malformed later frame must fail on the loader thread, before starting the UI timer.
    internal void ValidatePlayback(CancellationToken token)
    {
        if (_validated) return;
        var samples = new GlaTransform[Bones.Length];
        for (int i = 0; i < FrameCount; i++)
        {
            token.ThrowIfCancellationRequested();
            Sample(i, samples);
        }
        _validated = true;
    }

    internal Matrix4x4[] SkinMatrices(int frame)
    {
        var matrices = new Matrix4x4[Bones.Length];
        new SkeletalPose(this).Evaluate(new(frame, frame, 0), matrices);
        return matrices;
    }
}
