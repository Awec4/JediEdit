using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using JediEdit.Models.Preview;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

/// <summary>Turns the live copies of an effect into triangles for one frame. Particles face the camera, so the
/// same time gives other triangles after orbiting. Hiding a primitive does not change the others.</summary>
public sealed partial class EffectScene
{
    /// <summary>Size of the effect on the preview's scale, on which models are 3 units long.</summary>
    private const float DisplayExtent = 1.6f;

    private readonly EffectSimulator _simulator;
    private readonly EffectMaterials _materials;
    private readonly bool[] _hidden;
    private readonly float _scale;
    private readonly List<PreviewVertex> _vertices = [];
    private readonly List<MaterialBatch> _batches = [];
    // Reused for every frame.
    private PreviewVertex[] _vertexFrame = [];
    private MaterialBatch[] _batchFrame = [];
    // One list per material. The last one is for copies without a shader.
    private readonly List<(EffectParticle Particle, EffectSample Sample)>[] _copies;
    private readonly List<EffectSample> _lights = [];
    private readonly PreparedMaterial[] _library;
    private readonly int[] _order;

    /// <param name="extent">Size of the effect in game units, from <see cref="FindExtent"/>.</param>
    public EffectScene(EffectDefinition effect, EffectMaterials materials, float extent, int seed = 0, bool repeat = false)
    {
        _simulator = new(effect, seed, repeat);
        _materials = materials;
        _hidden = new bool[effect.Primitives.Length];
        _scale = DisplayExtent / extent;
        _library = [.. materials.Materials, Checkerboard, FloorMaterial];
        _copies = [.. Enumerable.Range(0, materials.Materials.Length + 1).Select(_ => new List<(EffectParticle, EffectSample)>())];
        // Translucent materials need the depth of all others.
        _order = [.. Enumerable.Range(0, _copies.Length).OrderBy(i => !WritesDepth(_library[i]))];
    }

    private static bool WritesDepth(PreparedMaterial material) =>
        !material.Passes.IsEmpty && material.Passes.Span[0].Definition.WriteDepth;

    private static readonly PreparedMaterial Checkerboard = new(VisibleFaces.Both, new[]
    {
        new PreparedPass(new(1, "", TextureAddress.Repeat, TextureUsage.SrgbColor), TextureLoader.Missing, null)
    });

    public EffectDefinition Effect => _simulator.Effect;
    public TimeSpan Duration => _simulator.Duration;
    public long Dropped => _simulator.Dropped;
    public bool ShowFloor { get; set; } = true;
    internal ReadOnlyMemory<PreparedMaterial> Library => _library;

    public void SetVisible(int primitive, bool visible) => _hidden[primitive] = !visible;

    /// <summary>The size that holds most copies, so that single stray ones do not shrink the rest. Lights and
    /// flashes only count when there is nothing else.</summary>
    public static float FindExtent(EffectDefinition effect)
    {
        var simulator = new EffectSimulator(effect);
        var sizes = new List<(float Size, double Weight)>();
        var lights = new List<(float Size, double Weight)>();
        for (var time = TimeSpan.Zero; time <= simulator.Duration; time += TimeSpan.FromMilliseconds(EffectSimulator.StepMilliseconds))
        {
            simulator.Seek(time);
            // New copies are at the end. Each one counts for as long as it is visible.
            for (int i = simulator.Live.Length - 1; i >= 0 && simulator.Live[i].Start == (long)time.TotalMilliseconds; i--)
                Add(simulator.Live[i]);
        }

        if (sizes.Count == 0) sizes = lights;
        if (sizes.Count == 0) return 32;
        sizes.Sort();
        double rest = sizes.Sum(s => s.Weight) * .9;
        return Math.Clamp(sizes.Find(s => (rest -= s.Weight) <= 0).Size, 2, 8192);

        void Add(in EffectParticle particle)
        {
            const int samples = 4;
            var primitive = effect.Primitives[particle.Primitive];
            if (!primitive.IsDrawn) return;
            bool light = primitive.Type is EffectPrimitiveType.Light or EffectPrimitiveType.Flash;
            long life = particle.End - particle.Start;
            for (int i = 0; i <= samples; i++)
            {
                var sample = EffectMotion.Sample(primitive, particle, particle.Start + (double)life * i / samples);
                float size = Math.Max(sample.Position.Length(), sample.End.Length()) + Math.Abs(sample.Size) * (light ? .3f : 1);
                if (float.IsFinite(size)) (light ? lights : sizes).Add((size, Math.Max(life, 1)));
            }
        }
    }

    /// <summary>The result is valid until the next call.</summary>
    public (ReadOnlyMemory<PreviewVertex> Vertices, ReadOnlyMemory<MaterialBatch> Batches) Build(TimeSpan time,
        OrbitCamera camera, float aspect)
    {
        _simulator.Seek(time);
        _vertices.Clear();
        _batches.Clear();
        _lights.Clear();
        foreach (var list in _copies) list.Clear();
        var flashes = new List<(EffectParticle Particle, EffectSample Sample)>();
        foreach (var particle in _simulator.Live)
        {
            var primitive = Effect.Primitives[particle.Primitive];
            if (_hidden[particle.Primitive] || !primitive.IsDrawn) continue;
            var sample = EffectMotion.Sample(primitive, particle, time.TotalMilliseconds);
            if (primitive.Type == EffectPrimitiveType.Light) _lights.Add(sample);
            else if (primitive.Type == EffectPrimitiveType.Flash)
            {
                if (sample.Shader >= 0) flashes.Add((particle, sample));
            }
            else _copies[MaterialOf(particle, sample)].Add((particle, sample));
        }

        if (ShowFloor) AddFloor();
        var view = new View(Game(camera.Eye) / _scale, Game(-camera.Right), Game(camera.Up));
        foreach (int material in _order)
        {
            int first = _vertices.Count;
            long start = 0;
            foreach (var (particle, sample) in _copies[material])
            {
                var primitive = Effect.Primitives[particle.Primitive];
                // A batch has one time for its material.
                long next = primitive.Flags.HasFlag(EffectFlags.SetShaderTime) ? particle.Start : 0;
                if (next != start) Close(material, ref first, start);
                start = next;
                Add(primitive.Type, sample, view);
            }

            Close(material, ref first, start);
        }

        foreach (var (particle, sample) in flashes)
        {
            int first = _vertices.Count;
            var primitive = Effect.Primitives[particle.Primitive];
            AddFlash(sample, primitive.Flags.HasFlag(EffectFlags.LocalizedFlash), camera, aspect);
            Close(MaterialOf(particle, sample), ref first, primitive.Flags.HasFlag(EffectFlags.SetShaderTime) ? particle.Start : 0);
        }

        return (Fill(ref _vertexFrame, _vertices), Fill(ref _batchFrame, _batches));
    }

    private static ReadOnlyMemory<T> Fill<T>(ref T[] frame, List<T> items)
    {
        if (frame.Length < items.Count) frame = new T[Math.Max(items.Count, 2 * frame.Length)];
        items.CopyTo(frame);
        return frame.AsMemory(0, items.Count);
    }

    private int MaterialOf(in EffectParticle particle, in EffectSample sample) =>
        sample.Shader < 0 ? _copies.Length - 1 : _materials.ByPrimitive[particle.Primitive][sample.Shader];

    private void Close(int material, ref int first, long start = 0)
    {
        if (_vertices.Count > first)
            _batches.Add(new(first, _vertices.Count - first, _library[material], TimeSpan.FromMilliseconds(start)));
        first = _vertices.Count;
    }

    /// <summary>The camera in game units, with the directions the game builds sprites from.</summary>
    private readonly record struct View(Vector3 Eye, Vector3 Left, Vector3 Up);

    private void Add(EffectPrimitiveType type, in EffectSample sample, in View view)
    {
        Vector3 left, up;
        switch (type)
        {
            case EffectPrimitiveType.Line or EffectPrimitiveType.Tail:
                // A flat strip that turns around its length to face the camera.
                var side = Vector3.Cross(sample.Position - view.Eye, sample.End - view.Eye);
                if (side.LengthSquared() < 1e-12f) return;
                side = Vector3.Normalize(side) * sample.Size;
                Triangle(sample, (sample.Position + side, new(0, 0)), (sample.Position - side, new(1, 0)), (sample.End + side, new(0, 1)));
                Triangle(sample, (sample.End + side, new(0, 1)), (sample.Position - side, new(1, 0)), (sample.End - side, new(1, 1)));
                return;
            case EffectPrimitiveType.OrientedParticle:
                (_, left, up) = EffectMotion.Axis.From(sample.Normal);
                break;
            default:
                (left, up) = (view.Left, view.Up);
                break;
        }

        var (sin, cos) = MathF.SinCos(sample.Rotation * MathF.PI / 180);
        Quad(sample, sample.Position, (cos * left - sin * up) * sample.Size, (cos * up + sin * left) * sample.Size);
    }

    // The corner order of the game decides which side a one-sided material shows.
    private void Quad(in EffectSample sample, Vector3 origin, Vector3 left, Vector3 up)
    {
        Triangle(sample, (origin + left + up, new(0, 0)), (origin - left + up, new(1, 0)), (origin + left - up, new(0, 1)));
        Triangle(sample, (origin + left - up, new(0, 1)), (origin - left + up, new(1, 0)), (origin - left - up, new(1, 1)));
    }

    private void Triangle(in EffectSample sample, (Vector3 Position, Vector2 UV) a, (Vector3 Position, Vector2 UV) b,
        (Vector3 Position, Vector2 UV) c)
    {
        foreach (var (position, uv) in (ReadOnlySpan<(Vector3, Vector2)>)[a, b, c])
            _vertices.Add(new(Display(position) * _scale, sample.Color, uv, sample.Alpha));
    }

    private static Vector3 Display(Vector3 game) => new(game.X, game.Z, -game.Y);
    private static Vector3 Game(Vector3 display) => new(display.X, -display.Z, display.Y);
}
