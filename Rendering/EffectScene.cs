using System;
using System.Collections.Generic;
using System.Collections.Immutable;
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
    /// <summary>Most vertices in one frame. A model has the same limit.</summary>
    public const int MaxVertices = 3 * 524288;

    private readonly EffectSimulator _simulator;
    private readonly EffectMaterials _materials;
    private readonly ImmutableArray<EffectPrimitive> _primitives;
    private readonly EffectGround? _ground;
    private readonly bool[] _hidden;
    // Game units are moved and scaled so that the camera can start at the same place for every effect.
    private readonly Vector3 _center;
    private readonly float _scale;
    private readonly List<PreviewVertex> _vertices = [];
    private readonly List<MaterialBatch> _batches = [];
    // Reused for every frame.
    private PreviewVertex[] _vertexFrame = [];
    private MaterialBatch[] _batchFrame = [];
    // One list per material. The last one is for copies without a shader.
    private readonly List<(EffectParticle Particle, EffectSample Sample)>[] _copies;
    // The same for models. A model is in the list of each of its materials.
    private readonly List<(EffectSample Sample, EffectModelPart Part, long Start)>[] _parts;
    private readonly List<BoltSegment> _bolt = [];
    private readonly List<EffectSample> _lights = [];
    private readonly PreparedMaterial[] _library;
    private readonly int[] _order;

    /// <param name="view">What the camera shows first, from <see cref="EffectView.Find"/>.</param>
    public EffectScene(EffectDefinition effect, EffectMaterials materials, EffectView view, int seed = 0, bool repeat = false,
        EffectGround? ground = null) : this(effect, materials, view, seed, repeat, ground, null) { }

    internal EffectScene(EffectDefinition effect, EffectMaterials materials, EffectView view, int seed, bool repeat,
        EffectGround? ground, EffectTimeline? timeline)
    {
        _simulator = new(effect, seed, repeat, ground);
        _timeline = timeline;
        _primitives = effect.AllPrimitives;
        _ground = ground;
        _materials = materials;
        _hidden = new bool[effect.Primitives.Length];
        _center = view.Center;
        _scale = OrbitCamera.StartDistance / view.Distance;
        _library = [.. materials.Materials, Checkerboard, FloorMaterial];
        _copies = [.. Enumerable.Range(0, materials.Materials.Length + 1).Select(_ => new List<(EffectParticle, EffectSample)>())];
        _parts = [.. materials.Materials.Select(_ => new List<(EffectSample, EffectModelPart, long)>())];
        // Translucent materials need the depth of all others.
        _order = [.. Enumerable.Range(0, _copies.Length).OrderBy(i => !WritesDepth(_library[i]))];
    }

    private static bool WritesDepth(PreparedMaterial material) =>
        !material.Passes.IsEmpty && material.Passes.Span[0].Definition.WriteDepth;

    private static readonly PreparedMaterial Checkerboard = new(VisibleFaces.Both, new[]
    {
        new PreparedPass(new(1, "", TextureAddress.Repeat, TextureUsage.SrgbColor), TextureLoader.Missing, null)
    });

    internal void IndexEvents(EffectTimeline timeline, System.Threading.CancellationToken token)
    {
        timeline.Build(_simulator, token);
    }

    public EffectDefinition Effect => _simulator.Effect;
    public TimeSpan Duration => _simulator.Duration;
    public long Dropped => _simulator.Dropped;
    public bool ShowFloor { get; set; } = true;

    /// <summary>Whether the last frame left something out because of <see cref="MaxVertices"/>.</summary>
    public bool Truncated { get; private set; }

    /// <summary>Whether a limit left out copies, so far or in the last frame.</summary>
    public bool IsIncomplete => Truncated || Dropped > 0;
    internal ReadOnlyMemory<PreparedMaterial> Library => _library;

    /// <summary>Also applies to the effects that the primitive starts.</summary>
    public void SetVisible(int primitive, bool visible) => _hidden[primitive] = !visible;

    /// <summary>The result is valid until the next call.</summary>
    private Matrix4x4 _placement, _inverse;

    public (ReadOnlyMemory<PreviewVertex> Vertices, ReadOnlyMemory<MaterialBatch> Batches) Build(TimeSpan time,
        OrbitCamera camera, float aspect) => Build(time, camera, aspect, Matrix4x4.Identity);

    internal (ReadOnlyMemory<PreviewVertex> Vertices, ReadOnlyMemory<MaterialBatch> Batches) Build(TimeSpan time,
        OrbitCamera camera, float aspect, Matrix4x4 placement, Func<double, Matrix4x4>? birthPose = null)
    {
        _placement = placement;
        if (!Matrix4x4.Invert(placement, out _inverse)) return default;
        _simulator.Seek(time);
        _vertices.Clear();
        _batches.Clear();
        _lights.Clear();
        Truncated = false;
        _omittedVertices = 0;
        foreach (var list in _copies) list.Clear();
        foreach (var list in _parts) list.Clear();
        var flashes = new List<(EffectParticle Particle, EffectSample Sample)>();
        foreach (var particle in _simulator.Live)
        {
            var primitive = _primitives[particle.Primitive];
            if (_hidden[particle.Root] || !primitive.IsDrawn) continue;
            var sample = EffectMotion.Sample(primitive, particle, time.TotalMilliseconds);
            if (birthPose != null)
            {
                var birth = birthPose(particle.Start);
                Vector3 Point(Vector3 p) => Local(Vector3.Transform(Display(p - _center) * _scale, birth));
                Vector3 Axis(Vector3 a) => Direction(Vector3.TransformNormal(Display(a), birth));
                sample = sample with
                {
                    Position = Point(sample.Position), End = Point(sample.End), Normal = Axis(sample.Normal),
                    Axis = new(Axis(sample.Axis.Forward), Axis(sample.Axis.Right), Axis(sample.Axis.Up))
                };
            }
            if (primitive.Type == EffectPrimitiveType.Light) _lights.Add(sample);
            else if (primitive.Type == EffectPrimitiveType.Flash)
            {
                if (sample.Shader >= 0) flashes.Add((particle, sample));
            }
            else if (primitive.Type == EffectPrimitiveType.Emitter)
            {
                if (_materials.ModelOf(particle.Primitive, sample) is not { } model) continue;
                foreach (var part in model.Parts) _parts[part.Material].Add((sample, part, ShaderStart(particle)));
            }
            else _copies[MaterialOf(particle, sample)].Add((particle, sample));
        }

        if (ShowFloor) AddFloor();
        var view = new View(Local(camera.Eye), Direction(-camera.Right), Direction(camera.Up));
        foreach (int material in _order)
        {
            int first = _vertices.Count;
            // A batch has one time for its material.
            long start = 0;
            if (material < _parts.Length)
            {
                foreach (var (sample, part, next) in _parts[material])
                {
                    if (next != start) Close(material, ref first, start);
                    start = next;
                    AddModel(sample, part);
                }
            }

            foreach (var (particle, sample) in _copies[material])
            {
                long next = ShaderStart(particle);
                if (next != start) Close(material, ref first, start);
                start = next;
                Add(_primitives[particle.Primitive], particle, sample, view);
            }

            Close(material, ref first, start);
        }

        foreach (var (particle, sample) in flashes)
        {
            int first = _vertices.Count;
            var primitive = _primitives[particle.Primitive];
            AddFlash(sample, primitive.Flags.HasFlag(EffectFlags.LocalizedFlash), camera, aspect);
            Close(MaterialOf(particle, sample), ref first, ShaderStart(particle));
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

    private long ShaderStart(in EffectParticle particle) =>
        _primitives[particle.Primitive].Flags.HasFlag(EffectFlags.SetShaderTime) ? particle.Start : 0;

    private void Close(int material, ref int first, long start = 0)
    {
        if (_vertices.Count > first)
            _batches.Add(new(first, _vertices.Count - first, _library[material], TimeSpan.FromMilliseconds(start)));
        first = _vertices.Count;
    }

    /// <summary>The camera in game units, with the directions the game builds sprites from.</summary>
    private readonly record struct View(Vector3 Eye, Vector3 Left, Vector3 Up);

    private void Add(EffectPrimitive primitive, in EffectParticle particle, in EffectSample sample, in View view)
    {
        Vector3 left, up;
        switch (primitive.Type)
        {
            case EffectPrimitiveType.Line or EffectPrimitiveType.Tail:
                if (Across(sample, view) is { } side)
                    Strip(sample, new(sample.Position, sample.End, sample.Size, sample.Size), side);
                return;
            case EffectPrimitiveType.Electricity:
                if (Across(sample, view) is not { } across) return;
                _bolt.Clear();
                // The game reads useModel as tapering off. usePhysics means branches, but it never draws any.
                EffectBolt.Build(sample.Position, sample.End, sample.Size, particle.Path.Bounce,
                    primitive.Flags.HasFlag(EffectFlags.UseModel), particle.Seed,
                    (ulong)_simulator.Time.TotalMilliseconds, _bolt);
                foreach (var segment in _bolt) Strip(sample, segment, across);
                return;
            case EffectPrimitiveType.Cylinder:
                AddCylinder(sample, view);
                return;
            case EffectPrimitiveType.Decal:
                AddDecal(sample);
                return;
            case EffectPrimitiveType.OrientedParticle:
                (_, left, up) = EffectAxis.From(sample.Normal);
                break;
            default:
                (left, up) = (view.Left, view.Up);
                break;
        }

        var (sin, cos) = MathF.SinCos(sample.Rotation * MathF.PI / 180);
        Quad(sample, sample.Position, (cos * left - sin * up) * sample.Size, (cos * up + sin * left) * sample.Size);
    }

    /// <summary>The direction across a line that faces the camera, or null when the line has no length on screen.</summary>
    private static Vector3? Across(in EffectSample sample, in View view)
    {
        var side = Vector3.Cross(sample.Position - view.Eye, sample.End - view.Eye);
        return side.LengthSquared() < 1e-12f ? null : Vector3.Normalize(side);
    }

    /// <summary>A flat strip that turns around its length to face the camera.</summary>
    private void Strip(in EffectSample sample, in BoltSegment line, Vector3 side)
    {
        var (start, end) = (line.StartSize * side, line.EndSize * side);
        Triangle(sample, (line.Start + start, new(0, 0)), (line.Start - start, new(1, 0)), (line.End + end, new(0, 1)));
        Triangle(sample, (line.End + end, new(0, 1)), (line.Start - start, new(1, 0)), (line.End - end, new(1, 1)));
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
        if (!HasRoom(3)) return;
        foreach (var (position, uv) in (ReadOnlySpan<(Vector3, Vector2)>)[a, b, c])
            _vertices.Add(new(Place(position), sample.Color, uv, sample.Alpha));
    }

    private bool HasRoom(int vertices)
    {
        if (_vertices.Count + vertices <= MaxVertices) return true;
        Truncated = true;
        _omittedVertices += vertices;
        return false;
    }

    private Vector3 Place(Vector3 game) => Vector3.Transform(Display(game - _center) * _scale, _placement);
    private Vector3 Local(Vector3 point) => Game(Vector3.Transform(point, _inverse)) / _scale + _center;
    private Vector3 Direction(Vector3 vector) => Game(Vector3.TransformNormal(vector, _inverse));
    internal static Vector3 Display(Vector3 game) => new(game.X, game.Z, -game.Y);
    internal static Vector3 Game(Vector3 display) => new(display.X, -display.Z, display.Y);
}
