using System;
using System.IO;
using System.Linq;
using System.Numerics;

namespace JediEdit.Tests;

internal sealed record SceneSettings(int Width = 160, int Height = 80, int Frame = 1, int Seed = 73,
    string Camera = "orthographic +Z, 1 pixel/unit, origin top left", string Light = "white frontal, intensity 1",
    string Target = "Classic", string Renderer = "linear RGBA8, no MSAA, exposure 1");

internal sealed record ComparisonScene(SceneSettings Settings, string Build, string Backend,
    string[] Stages, string[] Masks, int[] Patch, int[] Fog, Vector2 Root, Vector2 Joint, Vector2 Grip)
{
    // Screen-space probes. Sample at the centres of 10-pixel cells, left to right.
    public static ComparisonScene Synthetic(int frame = 1)
    {
        var settings = new SceneSettings(Frame: frame);
        var root = new Vector2(20, 60);
        var joint = root + new Vector2(20, 0);
        var grip = joint + Vector2.Transform(new Vector2(20, 0), Matrix3x2.CreateRotation(-frame * MathF.PI / 4));
        var random = new Random(settings.Seed);
        var depth = new char[16];
        var cutout = new char[16];
        var particles = new char[16];
        int[] fog = new int[64];
        for (int x = 0; x < 16; x++)
        {
            bool occluded = x is >= 6 and < 10;
            depth[x] = occluded ? '1' : '0';
            cutout[x] = !occluded && x % 2 == 0 ? '1' : '0';
            particles[x] = !occluded && (random.Next(16) + frame) % 3 == 0 ? '1' : '0';
            var color = Vector3.Lerp(new(240, 160, 80), new(60, 100, 140), x / 15f);
            fog[4 * x] = (int)MathF.Round(color.X);
            fog[4 * x + 1] = (int)MathF.Round(color.Y);
            fog[4 * x + 2] = (int)MathF.Round(color.Z);
            fog[4 * x + 3] = 255;
        }
        return new(settings, "fixture v1", "CPU probes", ["depth", "cutout", "emissive", "fog", "particles"],
            [new(depth), new(cutout), new(particles)], [32 + 192, 24 + 96, 16 + 48, 255], fog, root, joint, grip);
    }

    public object Sheet => new { Settings, Build, Backend, Stages, Masks, Patch, Fog,
        Root = new[] { Root.X, Root.Y }, Joint = new[] { Joint.X, Joint.Y }, Grip = new[] { Grip.X, Grip.Y } };

    public record Result(bool StageMismatch, bool MaskMismatch, bool PoseDrift, int[] PatchDelta, int[] FogDelta);

    public Result Compare(ComparisonScene other)
    {
        if (Settings != other.Settings || Build != other.Build || Backend != other.Backend)
            throw new InvalidDataException("Mismatched scene settings, build or backend");
        static int[] Delta(int[] expected, int[] actual)
        {
            if (expected.Length != actual.Length) throw new InvalidDataException("Incomplete RGBA probes");
            return actual.Zip(expected, (a, b) => a - b).ToArray();
        }
        return new(!Stages.SequenceEqual(other.Stages), !Masks.SequenceEqual(other.Masks),
            Vector2.Distance(Root, other.Root) > 1 || Vector2.Distance(Joint, other.Joint) > 1 ||
            Vector2.Distance(Grip, other.Grip) > 1, Delta(Patch, other.Patch), Delta(Fog, other.Fog));
    }
}
