using System;
using System.Collections.Immutable;
using System.Numerics;

namespace JediEdit.Models.Preview;

public sealed record GlmModel(string Name, string AnimationName, int BoneCount, int LodCount,
    ImmutableArray<GlmSurface> Surfaces)
{
    public int Level { get; init; }
    public ImmutableArray<string> Warnings { get; init; } = [];

    public string GlaPath => (AnimationName.EndsWith(".gla", StringComparison.OrdinalIgnoreCase)
        ? AnimationName : AnimationName + ".gla").Replace('\\', '/').TrimStart('/');
}

[Flags]
public enum GlmSurfaceFlags
{
    None = 0,
    Bolt = 1,
    Off = 2,
    NoDescendants = 0x100
}

public sealed record GlmSurface(string Name, string Shader, GlmSurfaceFlags Flags, int Parent,
    ImmutableArray<int> Children, bool VisibleByDefault, ImmutableArray<int> BoneReferences,
    ImmutableArray<int> Indices, ImmutableArray<MeshVertex> Vertices,
    ImmutableArray<Vector2> TextureCoordinates, ImmutableArray<ImmutableArray<GlmWeight>> Weights)
{
    internal int NameOffset { get; init; }
    internal int VertexOffset { get; init; }
    internal bool Suppressed { get; init; }
    public bool IsBolt => (Flags & GlmSurfaceFlags.Bolt) != 0;
    public string SkinName => Name.EndsWith("_off", StringComparison.OrdinalIgnoreCase) ? Name[..^4] : Name;
}

public readonly record struct GlmWeight(int BoneIndex, float Weight);
