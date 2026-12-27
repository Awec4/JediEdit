using System;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.IO;
using System.Numerics;
using System.Threading;
using JediEdit.Models.Fa;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

public static class Md3Reader
{
    private const int HeaderSize = 108, SurfaceHeaderSize = 108;
    private const int FrameSize = 56, TagSize = 112, ShaderSize = 68, VertexSize = 8;
    private const int MaxFrames = 1024, MaxTags = 16, MaxSurfaces = 64;
    // Inspection budgets keep all section products within Int32 even at 1024 frames.
    private const int MaxShaders = 256, MaxVertices = 65536, MaxTriangles = 131072;

    private readonly record struct Region(int Offset, int Length);

    private readonly record struct SurfaceLayout(int Offset, int Length, int Triangles, int Shaders,
        int Vertices, int IndexOffset, int ShaderOffset, int UvOffset, int VertexOffset);

    /// <summary>Reads a little-endian IDP3 v15 asset without retaining the source buffer.</summary>
    /// <param name="maxPoses">Most frames to decode. The whole file is checked either way.</param>
    /// <exception cref="InvalidDataException">The asset is malformed or exceeds inspection limits.</exception>
    public static Md3Model Read(ReadOnlySpan<byte> bytes, CancellationToken cancellation = default,
        int maxPoses = int.MaxValue)
    {
        cancellation.ThrowIfCancellationRequested();
        if (bytes.Length < HeaderSize || bytes.Length > AssetResolver.MaxAssetBytes)
            throw new InvalidDataException("Invalid MD3 file size.");
        if (!bytes.StartsWith("IDP3"u8) || Int(bytes, 4) != 15)
            throw new InvalidDataException("Expected an IDP3 model, version 15.");

        int frames = Count(bytes, 76, MaxFrames, "frame", 1);
        int tags = Count(bytes, 80, MaxTags, "tag");
        int surfaces = Count(bytes, 84, MaxSurfaces, "surface");
        int frameOffset = Int(bytes, 92);
        int tagOffset = Int(bytes, 96);
        int surfaceOffset = Int(bytes, 100);
        int end = Int(bytes, 104);
        if (end < HeaderSize || end > bytes.Length || surfaceOffset < HeaderSize || surfaceOffset > end)
            throw new InvalidDataException("Invalid MD3 file or surface extent.");
        bytes = bytes[..end];

        // Products below are bounded by the format limits above. Test offsets by subtraction.
        CheckRegions(HeaderSize, end, [
            new(frameOffset, frames * FrameSize), new(tagOffset, frames * tags * TagSize),
            new(surfaceOffset, end - surfaceOffset)
        ]);
        for (int i = 0; i < frames; i++)
        {
            int offset = frameOffset + i * FrameSize;
            CheckFloats(bytes, offset, 10);
            var min = Vector(bytes, offset);
            var max = Vector(bytes, offset + 12);
            // Stock tag-only weapon files use inverted bounds as an empty-box sentinel.
            if (Float(bytes, offset + 36) < 0 ||
                (surfaces > 0 && (min.X > max.X || min.Y > max.Y || min.Z > max.Z)))
                throw new InvalidDataException($"Invalid MD3 bounds in frame {i}.");
        }
        for (int i = 0; i < frames * tags; i++)
            CheckFloats(bytes, tagOffset + i * TagSize + 64, 12);

        // Validate the complete surface chain, including the last index, before allocating any mesh.
        Span<SurfaceLayout> layouts = stackalloc SurfaceLayout[MaxSurfaces];
        for (int i = 0; i < surfaces; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            layouts[i] = ValidateSurface(bytes, surfaceOffset, frames);
            surfaceOffset += layouts[i].Length;
        }
        if (surfaceOffset != end)
            throw new InvalidDataException("MD3 surface chain does not end at the declared file boundary.");

        int poses = Math.Clamp(maxPoses, 1, frames);
        var metadata = ImmutableArray.CreateBuilder<Md3Frame>(poses);
        for (int i = 0; i < poses; i++)
        {
            var frameTags = ImmutableArray.CreateBuilder<Md3Tag>(tags);
            for (int j = 0; j < tags; j++)
            {
                int offset = tagOffset + (i * tags + j) * TagSize;
                frameTags.Add(new(Name(bytes, offset), Vector(bytes, offset + 64), Vector(bytes, offset + 76),
                    Vector(bytes, offset + 88), Vector(bytes, offset + 100)));
            }
            int start = frameOffset + i * FrameSize;
            metadata.Add(new(Name(bytes, start + 40, 16), Vector(bytes, start), Vector(bytes, start + 12),
                Vector(bytes, start + 24), Float(bytes, start + 36), frameTags.MoveToImmutable()));
        }

        var meshes = ImmutableArray.CreateBuilder<Md3Surface>(surfaces);
        var warnings = ImmutableArray.CreateBuilder<string>();
        foreach (var layout in layouts[..surfaces])
        {
            var mesh = DecodeSurface(bytes.Slice(layout.Offset, layout.Length), layout, poses, cancellation);
            meshes.Add(mesh);
            // R_LoadMD3 rejects equality with SHADER_MAX_VERTEXES and SHADER_MAX_INDEXES.
            if (layout.Vertices >= 1000 || layout.Triangles >= 2000)
            {
                string format = layout.Vertices > 4096 || layout.Triangles > 8192
                    ? " Also exceeds MD3 format limits (4096 vertices, 8192 triangles)." : "";
                warnings.Add($"Surface {meshes.Count} '{mesh.Name}' has {layout.Vertices} vertices and " +
                    $"{layout.Triangles} triangles. Game maximum per surface is 999 vertices and 1999 triangles.{format}");
            }
        }
        return new(Name(bytes, 8), Int(bytes, 72), metadata.MoveToImmutable(), meshes.MoveToImmutable())
        {
            CompatibilityWarnings = warnings.ToImmutable()
        };
    }

    private static SurfaceLayout ValidateSurface(ReadOnlySpan<byte> bytes, int start, int frames)
    {
        var surface = bytes[start..];
        if (surface.Length < SurfaceHeaderSize || !surface.StartsWith("IDP3"u8))
            throw new InvalidDataException($"Invalid MD3 surface header at {start}.");
        int length = Int(surface, 104);
        if (length < SurfaceHeaderSize || length > surface.Length || Int(surface, 72) != frames)
            throw new InvalidDataException($"Invalid MD3 surface length or frame count at {start}.");

        int shaders = Count(surface, 76, MaxShaders, "shader");
        int vertices = Count(surface, 80, MaxVertices, "vertex");
        int triangles = Count(surface, 84, MaxTriangles, "triangle");
        int indices = Int(surface, 88), materials = Int(surface, 92);
        int uv = Int(surface, 96), xyz = Int(surface, 100);
        CheckRegions(SurfaceHeaderSize, length, [
            new(indices, triangles * 12), new(materials, shaders * ShaderSize),
            new(uv, vertices * 8), new(xyz, frames * vertices * VertexSize)
        ]);
        for (int i = 0; i < triangles * 3; i++)
        {
            int index = Int(surface, indices + i * 4);
            if ((uint)index >= (uint)vertices)
                throw new InvalidDataException($"MD3 triangle {i / 3} at surface {start} references vertex {index}.");
        }
        CheckFloats(surface, uv, vertices * 2);
        return new(start, length, triangles, shaders, vertices, indices, materials, uv, xyz);
    }

    private static Md3Surface DecodeSurface(ReadOnlySpan<byte> data, SurfaceLayout layout, int frames,
        CancellationToken cancellation)
    {
        var shaders = ImmutableArray.CreateBuilder<Md3Shader>(layout.Shaders);
        for (int i = 0; i < layout.Shaders; i++)
        {
            int offset = layout.ShaderOffset + ShaderSize * i;
            shaders.Add(new(Name(data, offset), Int(data, offset + 64)));
        }

        var indices = ImmutableArray.CreateBuilder<int>(layout.Triangles * 3);
        for (int i = 0; i < layout.Triangles * 3; i++)
            indices.Add(Int(data, layout.IndexOffset + 4 * i));

        var uv = ImmutableArray.CreateBuilder<Vector2>(layout.Vertices);
        for (int i = 0; i < layout.Vertices; i++)
        {
            int offset = layout.UvOffset + 8 * i;
            uv.Add(new(Float(data, offset), Float(data, offset + 4)));
        }

        var poses = ImmutableArray.CreateBuilder<ImmutableArray<MeshVertex>>(frames);
        int cursor = layout.VertexOffset;
        for (int frame = 0; frame < frames; frame++)
        {
            cancellation.ThrowIfCancellationRequested();
            var vertices = ImmutableArray.CreateBuilder<MeshVertex>(layout.Vertices);
            for (int i = 0; i < layout.Vertices; i++, cursor += VertexSize)
            {
                var position = new Vector3(Short(data, cursor), Short(data, cursor + 2), Short(data, cursor + 4)) / 64;
                const float angle = MathF.Tau / 256;
                var (sinPolar, cosPolar) = MathF.SinCos(data[cursor + 6] * angle);
                var (sinAzimuth, cosAzimuth) = MathF.SinCos(data[cursor + 7] * angle);
                vertices.Add(new(position, new(cosAzimuth * sinPolar, sinAzimuth * sinPolar, cosPolar)));
            }
            poses.Add(vertices.MoveToImmutable());
        }
        return new(Name(data, 4), Int(data, 68), shaders.MoveToImmutable(), indices.MoveToImmutable(),
            uv.MoveToImmutable(), poses.MoveToImmutable());
    }

    private static void CheckRegions(int headerSize, int end, ReadOnlySpan<Region> regions)
    {
        for (int i = 0; i < regions.Length; i++)
        {
            var current = regions[i];
            if (current.Length == 0 && current.Offset == 0) continue;
            if (current.Offset < headerSize || current.Offset > end - current.Length)
                throw new InvalidDataException("MD3 data range exceeds its containing block.");
            if (current.Length == 0) continue;
            foreach (var other in regions[..i])
                if (other.Length > 0 && current.Offset < other.Offset + other.Length &&
                    other.Offset < current.Offset + current.Length)
                    throw new InvalidDataException("Overlapping MD3 data ranges.");
        }
    }

    private static int Count(ReadOnlySpan<byte> bytes, int offset, int max, string field, int min = 0)
    {
        int value = Int(bytes, offset);
        if (value < min || value > max)
            throw new InvalidDataException($"Invalid MD3 {field} count {value}. Expected {min}–{max}.");
        return value;
    }

    private static void CheckFloats(ReadOnlySpan<byte> bytes, int offset, int count)
    {
        for (int i = 0; i < count; i++)
            if (!float.IsFinite(Float(bytes, offset + 4 * i)))
                throw new InvalidDataException("Non-finite MD3 coordinate.");
    }

    private static int Int(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]);

    private static short Short(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadInt16LittleEndian(bytes[offset..]);

    private static float Float(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadSingleLittleEndian(bytes[offset..]);

    private static Vector3 Vector(ReadOnlySpan<byte> bytes, int offset) =>
        new(Float(bytes, offset), Float(bytes, offset + 4), Float(bytes, offset + 8));

    private static string Name(ReadOnlySpan<byte> bytes, int offset, int length = 64)
    {
        var field = bytes.Slice(offset, length);
        int terminator = field.IndexOf((byte)0);
        return EncodingDetector.Windows1252.GetString(terminator < 0 ? field : field[..terminator]);
    }
}
