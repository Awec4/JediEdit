using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Numerics;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

internal readonly record struct SpawnEvent(int Primitive, long Delay, long Start, long End)
{
    internal ulong Seed { get; init; }
}

internal sealed record SpawnDetail(EffectParticle Copy, EffectPrimitive Primitive, string Trigger, string Effect)
{
    internal readonly List<SpawnDetail> Children = [];
    internal readonly List<(EffectPath Path, double Time, Vector3 Position, Vector3 Normal)> Collisions = [];
    internal int Stopped;

    public string Label => $"{new string(' ', Copy.Depth * 2)}{Trigger} · {Effect} · {Primitive.Label} · {Copy.Start} ms";

    public override string ToString() => Label;

    internal string Describe()
    {
        var sample = EffectMotion.Sample(Primitive, Copy, Copy.Start);
        var choices = Primitive.Type == EffectPrimitiveType.Emitter ? Primitive.Models : Primitive.Shaders;
        string asset = (uint)sample.Shader < choices.Length ? choices[sample.Shader] : "";
        string limits = Stopped > 0 ? $" · {Stopped} stopped at recursion limit" : "";
        return $"{Label} {asset}{limits}\nOrigin {sample.Position:F2} · velocity {Copy.Path.Velocity:F2}\n" +
            $"Size {sample.Size:0.##} · rotation {sample.Rotation:0.##} · RGB {sample.Color:F2} · alpha {sample.Alpha:0.##}";
    }

    internal IEnumerable<SpawnDetail> Descendants()
    {
        yield return this;
        foreach (var child in Children)
            foreach (var item in child.Descendants()) yield return item;
    }
}

internal sealed class EffectTimeline
{
    internal const int Limit = 8192;
    private readonly List<SpawnEvent> _events = [];
    internal IReadOnlyList<SpawnEvent> Events => _events;
    internal bool Truncated { get; private set; }
    internal long Duration { get; private set; }
    private int _cursor = -1;
    private readonly Dictionary<ulong, SpawnDetail> _details = [];
    private int _collisions;
    internal int Omitted { get; private set; }
    internal SpawnDetail? Detail(ulong seed) => _details.GetValueOrDefault(seed);

    internal void Record(EffectParticle particle, EffectPrimitive primitive, long delay,
        ulong? parent, string trigger, string effect)
    {
        if (parent == null)
            Add(new(particle.Primitive, delay, particle.Start, particle.End) { Seed = particle.Seed });
        if (_details.Count >= Limit * 2) { Omitted++; return; }
        var detail = new SpawnDetail(particle, primitive, trigger, effect);
        _details.Add(particle.Seed, detail);
        if (parent != null) Detail(parent.Value)?.Children.Add(detail);
    }

    /// <summary>The sounds of the indexed time, nested effects included. The seed of each copy picks its sound.</summary>
    internal IEnumerable<EffectSound> Sounds() => _details.Values
        .Where(d => d.Primitive is { Type: EffectPrimitiveType.Sound, Sounds.IsEmpty: false })
        .Select(d => new EffectSound(d.Copy.Start, $"{d.Effect} · {d.Primitive.Label} · {d.Copy.Start} ms",
            d.Primitive.Sounds[(int)(new EffectRandom(d.Copy.Seed).Next(0) * d.Primitive.Sounds.Length)]));

    internal void Collision(in EffectParticle copy, double time, Vector3 position, Vector3 normal)
    {
        if (_collisions >= Limit * 2) { Omitted++; return; }
        if (Detail(copy.Seed) is not { } detail) return;
        detail.Collisions.Add((copy.Path, time, position, normal));
        _collisions++;
    }

    internal void Add(SpawnEvent item)
    {
        if (_events.Count < Limit) _events.Add(item);
        else Truncated = true;
    }

    // Index the renderer's own replay before publishing it. Checkpoints remain useful on later scrubs.
    internal void Build(EffectSimulator simulation, CancellationToken token)
    {
        _events.Clear();
        _details.Clear();
        _collisions = Omitted = 0;
        Truncated = false;
        Duration = 0;
        _cursor = -1;
        int ms = (int)Math.Ceiling(simulation.Duration.TotalMilliseconds);
        try
        {
            simulation.RestartWithIndex(this);
            for (int step = 0; step <= ms && !Truncated; step += EffectSimulator.StepMilliseconds)
            {
                token.ThrowIfCancellationRequested();
                simulation.Seek(TimeSpan.FromMilliseconds(step));
            }
            Duration = Math.Max(1, Truncated ? (long)simulation.Time.TotalMilliseconds : ms);
        }
        finally { simulation.RestartWithIndex(null); }
        var sorted = _events.OrderBy(e => e.Start).ThenBy(e => e.Primitive).ToArray();
        _events.Clear();
        _events.AddRange(sorted);
    }

    internal bool Scrub(TimeSpan position)
    {
        if ((uint)_cursor >= _events.Count) { _cursor = -1; return false; }
        if (position == TimeSpan.FromMilliseconds(_events[_cursor].Start)) return false;
        _cursor = -1;
        return true;
    }

    internal SpawnEvent? Step(TimeSpan position, int direction, bool loop)
    {
        if (_events.Count == 0) return null;
        Scrub(position);
        int next = _cursor >= 0 ? _cursor + direction : direction > 0
            ? _events.FindIndex(e => e.Start >= position.TotalMilliseconds)
            : _events.FindLastIndex(e => e.Start <= position.TotalMilliseconds);
        if ((uint)next >= _events.Count)
        {
            if (!loop) return null;
            next = direction > 0 ? 0 : _events.Count - 1;
        }
        _cursor = next;
        return _events[next];
    }
}
