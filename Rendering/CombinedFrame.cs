using System;
using System.Collections.Generic;
using System.Numerics;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

/// <summary>Append effect streams to the posed model, retaining its depth buffer and tangent space.</summary>
internal sealed class CombinedFrame(ModelEffects effects, MotionPlayback? motion = null)
{
    internal ModelEffects Effects => effects;
    private bool _truncated;
    internal bool Incomplete => effects.Incomplete || _truncated || motion?.Truncated == true;
    internal TimeSpan Time { get; set; }
    internal Matrix4x4? Placement { get; set; }
    private readonly List<(double Time, Matrix4x4 Pose)> _history = [];
    internal int HistoryCount => _history.Count;
    private Matrix4x4? _mount;

    internal void Sample(TimeSpan time, Matrix4x4? weapon, Matrix4x4? mount)
    {
        if (time < Time || time == TimeSpan.Zero && mount == null) _history.Clear();
        (Time, Placement, _mount) = (time, weapon, mount);
        if (!effects.Follow && mount.HasValue &&
            (_history.Count == 0 || time <= EffectSimulator.MaxDuration && _history[^1].Time < time.TotalMilliseconds))
        {
            // Spawns are quantized to simulation steps. Only the last pose before each step can be used.
            static double Step(double ms) => Math.Ceiling(ms / EffectSimulator.StepMilliseconds);
            double ms = time.TotalMilliseconds;
            if (_history.Count > 0 && Step(_history[^1].Time) == Step(ms)) _history[^1] = (ms, mount.Value);
            else _history.Add((ms, mount.Value));
        }
    }

    internal Matrix4x4 BirthPose(double start)
    {
        int lo = 0, hi = _history.Count;
        while (lo + 1 < hi)
        {
            int mid = (lo + hi) / 2;
            if (_history[mid].Time <= start) lo = mid;
            else hi = mid;
        }
        return _history[lo].Pose;
    }

    private PreviewVertex[] _vertices = [];
    private MaterialBatch[] _batches = [];
    private Vector4[] _tangents = [];
    private readonly PreparedMaterial[] _library =
        [.. effects.Burst?.Library.ToArray() ?? [], .. effects.Trail?.Library.ToArray() ?? [],
            .. effects.Mounted?.Library.ToArray() ?? [], .. motion?.Library ?? []];

    internal PreviewFrame Build(PreviewFrame model, OrbitCamera camera, float aspect)
    {
        var burst = Placement is { } anchor ? effects.Burst?.Build(Time, camera, aspect, anchor) ?? default : default;
        var trail = Placement is { } origin ? effects.Trail?.Build(Time, camera, aspect, effects.Projectile(origin, Time)) ?? default : default;
        var mounted = _mount is { } socket ? effects.Mounted?.Build(Time, camera, aspect, socket,
            effects.Follow ? null : BirthPose) ?? default : default;
        _truncated = false;
        if (burst.Vertices.IsEmpty && trail.Vertices.IsEmpty && mounted.Vertices.IsEmpty && motion?.Active.Count is null or 0)
            return model with { Material = model.Material with { Library = _library } };
        int count = model.Vertices.Length;
        int batches = model.Material.Batches.Length;
        if (count > _vertices.Length) _vertices = new PreviewVertex[count];
        if (batches + 1 > _batches.Length) _batches = new MaterialBatch[batches + 1];
        model.Vertices.CopyTo(_vertices);
        model.Material.Batches.CopyTo(_batches);
        if (batches == 0 && count > 0) _batches[batches++] = new(0, count, ModelPreviewScene.VertexPaint);
        Append(burst.Vertices, burst.Batches, Time);
        Append(trail.Vertices, trail.Batches, Time);
        Append(mounted.Vertices, mounted.Batches, Time);
        if (motion != null)
            foreach (var instance in motion.Active)
            {
                // A scene reuses its output buffers. Copy before sampling the next instance.
                var frame = instance.Scene.Build(instance.Age, camera, aspect, instance.Placement);
                _truncated |= instance.Scene.IsIncomplete;
                Append(frame.Vertices, frame.Batches, instance.Age);
            }
        if (!model.Tangents.IsEmpty)
        {
            if (_tangents.Length < count) _tangents = new Vector4[count];
            model.Tangents.CopyTo(_tangents);
        }
        return model with
        {
            Vertices = _vertices.AsMemory(0, count),
            Tangents = model.Tangents.IsEmpty ? default : _tangents.AsMemory(0, count),
            Material = model.Material with { Batches = _batches.AsMemory(0, batches), Library = _library }
        };

        void Append(ReadOnlyMemory<PreviewVertex> vertices, ReadOnlyMemory<MaterialBatch> ranges, TimeSpan age)
        {
            if (count + vertices.Length > EffectScene.MaxVertices)
            {
                _truncated = true;
                return;
            }
            if (count + vertices.Length > _vertices.Length)
                Array.Resize(ref _vertices, Math.Min(EffectScene.MaxVertices, count + vertices.Length + 1024));
            if (batches + ranges.Length > _batches.Length)
                Array.Resize(ref _batches, batches + ranges.Length + 16);
            vertices.CopyTo(_vertices.AsMemory(count));
            foreach (var batch in ranges.Span)
                _batches[batches++] = batch with { First = count + batch.First, Start = batch.Start + model.SampleTime - age };
            count += vertices.Length;
        }
    }
}
