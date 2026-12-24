using System.Collections.Immutable;
using System.Numerics;

namespace JediEdit.Models.Preview;

/// <summary>Game-space geometry. Frame i indexes both the model metadata and every surface pose.</summary>
public sealed record Md3Model(string Name, int Flags, ImmutableArray<Md3Frame> Frames,
    ImmutableArray<Md3Surface> Surfaces)
{
    public ImmutableArray<string> CompatibilityWarnings { get; init; } = [];
}

public sealed record Md3Frame(string Name, Vector3 BoundsMin, Vector3 BoundsMax, Vector3 LocalOrigin,
    float Radius, ImmutableArray<Md3Tag> Tags);

public readonly record struct Md3Tag(string Name, Vector3 Origin, Vector3 AxisX, Vector3 AxisY, Vector3 AxisZ)
{
    // System.Numerics transforms row vectors, so each local axis occupies one row.
    public Matrix4x4 Transform => new(
        AxisX.X, AxisX.Y, AxisX.Z, 0,
        AxisY.X, AxisY.Y, AxisY.Z, 0,
        AxisZ.X, AxisZ.Y, AxisZ.Z, 0,
        Origin.X, Origin.Y, Origin.Z, 1);
}

public sealed record Md3Surface(string Name, int Flags, ImmutableArray<Md3Shader> Shaders,
    ImmutableArray<int> Indices, ImmutableArray<Vector2> TextureCoordinates,
    ImmutableArray<ImmutableArray<MeshVertex>> Frames);

public readonly record struct Md3Shader(string Name, int Index);

public readonly record struct MeshVertex(Vector3 Position, Vector3 Normal);
