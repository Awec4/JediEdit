using System;
using System.Numerics;
using JediEdit.Models.Preview;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

public sealed partial class EffectScene
{
    /// <summary>The game lights surfaces with at most this many lights.</summary>
    public const int MaxLights = 32;
    private const int FloorCells = 48;
    private const float FloorSize = 9;
    private const float Ambient = .3f;

    private static readonly PreparedMaterial FloorMaterial = new(VisibleFaces.Both, new[]
    {
        new PreparedPass(new(1, "$whiteimage", TextureAddress.Repeat, TextureUsage.SrgbColor) { Rgb = ColourSource.Vertex },
            MaterialCompiler.NeutralFallback, null)
    });

    private readonly Vector3[] _floorLight = new Vector3[(FloorCells + 1) * (FloorCells + 1)];

    /// <summary>Height of the floor in game units. Without collisions it is a little lower than the effect, so that
    /// flat sprites at the origin stay visible.</summary>
    private float FloorHeight => -(_ground?.Distance ?? Math.Max(1, .02f / _scale));

    /// <summary>A checkered floor that receives the lights.</summary>
    private void AddFloor()
    {
        AddPlane(_ground?.Floor ?? new Plane(Vector3.UnitZ, -FloorHeight));
        if (_ground?.Wall is { } wall) AddPlane(new(-Vector3.UnitX, wall));
    }

    private void AddPlane(Plane plane)
    {
        const float cell = FloorSize / FloorCells;
        for (int y = 0; y <= FloorCells; y++)
            for (int x = 0; x <= FloorCells; x++)
                _floorLight[y * (FloorCells + 1) + x] = new Vector3(Ambient) + LightAt(Corner(x, y), plane.Normal);

        int first = _vertices.Count;
        for (int y = 0; y < FloorCells; y++)
        {
            for (int x = 0; x < FloorCells; x++)
            {
                float shade = ((x / 3 + y / 3) & 1) == 0 ? .5f : .62f;
                Point(x, y, shade);
                Point(x + 1, y, shade);
                Point(x, y + 1, shade);
                Point(x, y + 1, shade);
                Point(x + 1, y, shade);
                Point(x + 1, y + 1, shade);
            }
        }

        _batches.Add(new(first, _vertices.Count - first, FloorMaterial));

        Vector3 Corner(int x, int y)
        {
            float u = (x * cell - FloorSize / 2) / _scale, v = (y * cell - FloorSize / 2) / _scale;
            if (plane.Normal.Z == 0) return new(plane.D, _center.Y + u, _center.Z + v);
            float px = _center.X + u;
            return new(px, _center.Y + v, -(plane.D + plane.Normal.X * px) / plane.Normal.Z);
        }

        void Point(int x, int y, float shade) => _vertices.Add(new(Place(Corner(x, y)),
            Vector3.Clamp(_floorLight[y * (FloorCells + 1) + x] * shade, Vector3.Zero, Vector3.One), default));
    }

    /// <summary>What the lights add to a surface, before its own colour. The game projects a round picture that
    /// gets smaller and darker with the distance from the surface.</summary>
    public Vector3 LightAt(Vector3 point, Vector3 normal)
    {
        var sum = Vector3.Zero;
        for (int i = 0; i < Math.Min(_lights.Count, MaxLights); i++)
        {
            var light = _lights[i];
            float radius = light.Size;
            var offset = light.Position - point;
            float height = Vector3.Dot(offset, normal);
            if (radius <= 0 || height <= 0 || height >= radius) continue;
            float reach = radius * radius - height * height;
            float distance = (offset.LengthSquared() - height * height) / reach;
            if (distance >= 1) continue;
            // The game's own picture is an inverse square. The last factor softens its hard edge.
            float picture = Math.Min(1, .25f / Math.Max(distance, 1e-6f)) * (1 - distance);
            sum += light.Color * (picture * (1 - height * height / (radius * radius)));
        }

        return sum;
    }

    /// <summary>How bright a flash is from the camera. It fades with the distance and when it is not in view.</summary>
    public static float FlashStrength(Vector3 toFlash, Vector3 forward)
    {
        const float range = 900, near = 100;
        float distance = toFlash.Length();
        float facing = distance > 0 ? Vector3.Dot(toFlash / distance, forward) : 0;
        if (distance > range || (facing < .5f && distance > near)) return 0;
        if (facing < .5f) facing += 1.1f;
        return facing * (1 - distance * distance / (range * range));
    }

    private void AddFlash(in EffectSample sample, bool localized, OrbitCamera camera, float aspect)
    {
        // Just behind the near plane, so that nothing covers it.
        const float depth = .06f;
        float half = depth * camera.HalfWidth(aspect);
        var toFlash = (Place(sample.Position) - camera.Eye) / _scale;
        var center = camera.Eye + depth * camera.Forward;
        float size = Math.Max(half, depth * camera.HalfHeight(aspect));
        var paint = sample with { Color = sample.Color * FlashStrength(toFlash, camera.Forward) };
        if (localized)
        {
            float ahead = Vector3.Dot(toFlash, camera.Forward);
            if (ahead < .01f) return;
            center = camera.Eye + toFlash * (depth / ahead);
            float distance = toFlash.Length();
            // Ten pixels per unit on a screen that is 640 wide. The game leaves the colours out here, and
            // only shrinks the flash between 100 and 900 units. Further away it has its full size again.
            size = sample.Size * 5 / 320 * half * (distance is > 100 and < 900 ? 1 - distance * distance / (900 * 900) : 1);
            paint = sample with { Color = Vector3.One, Alpha = 1 };
        }

        Quad(paint, Local(center), Direction(-camera.Right) / _scale * size, Direction(camera.Up) / _scale * size);
    }
}
