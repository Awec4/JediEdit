using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using JediEdit.Models.Preview;
using static JediEdit.Services.Preview.EffectRandom;

namespace JediEdit.Services.Preview;

/// <summary>One live copy of a primitive. Times are in milliseconds. <paramref name="Late"/> is how long
/// before <paramref name="Start"/> it was due, so that its motion can catch up. <paramref name="Seed"/>
/// drives its other random values.</summary>
/// <param name="Primitive">Index into <see cref="EffectDefinition.AllPrimitives"/>.</param>
public readonly record struct EffectParticle(int Primitive, long Start, long End, long Late, ulong Seed)
{
    public EffectPath Path { get; init; }

    /// <summary>The primitive of the played effect that this copy comes from, directly or through nested effects.</summary>
    public int Root { get; init; }

    /// <summary>How many effects are between the played one and this copy.</summary>
    public int Depth { get; init; }

    /// <summary>Effects it has started, and where it left the last one.</summary>
    internal int Events { get; init; }
    internal Vector3 Trail { get; init; }
}

/// <summary>Decides which copies of each primitive exist at a time, where they bounce and which effects they
/// start. The state depends only on the effect, the seed, the ground and the time, so seeking back replays from
/// the start. Each primitive has its own random values: changing one leaves the others as they were. Follows the
/// timing of the game's scheduler, in fixed steps instead of frames.</summary>
public sealed class EffectSimulator
{
    public const int StepMilliseconds = 10;

    /// <summary>The game's own limit. It replaces an old copy when full. Here the new one is dropped.</summary>
    public const int MaxLive = 1800;
    public const int MaxPending = 4096;

    /// <summary>Copies of all primitives, also of nested effects, that one step can create or schedule.</summary>
    public const int MaxCopiesPerStep = 4096;

    /// <summary>Longest chain of nested effects. The game has no limit.</summary>
    public const int MaxDepth = 8;

    /// <summary>The game removes the oldest mark when there are more.</summary>
    public const int MaxDecals = 100;
    public static readonly TimeSpan MaxDuration = TimeSpan.FromSeconds(30);

    private const int MaxHitsPerStep = 16;
    private const double DecalDuration = 1000;
    private const long Removed = long.MinValue;

    /// <summary>Where an effect starts and which copy it belongs to.</summary>
    private readonly record struct Place(Vector3 Origin, EffectAxis Axis, int Root, int Depth,
        ulong? Parent = null, string Trigger = "Spawn", string Effect = "");
    private readonly record struct Pending(int Primitive, ulong Seed, Place Place, long Delay);

    /// <summary>First primitive of an effect in the list of all primitives.</summary>
    private readonly record struct Range(int First, int Count);

    /// <summary>Indices of the effects a primitive starts. Missing ones are left out.</summary>
    private readonly record struct Starts(int[] Play, int[] Emit, int[] Death, int[] Impact);

    private readonly ImmutableArray<EffectPrimitive> _primitives;
    private readonly Range[] _effects;
    private readonly Starts[] _starts;
    private readonly EffectAxis _facing;
    private readonly Plane[] _planes;
    private readonly List<EffectParticle> _live = [];
    private readonly PriorityQueue<Pending, (long Due, long Order)> _pending = new();
    private readonly long[] _spawned;
    private long _time;
    private long _nextPlay;
    private long _plays;
    private long _order;
    private int _budget;
    private int _decals;

    private EffectTimeline? _timeline;

    /// <param name="repeat">Plays the effect again after its repeat delay, as the game does when it loops an effect.</param>
    /// <param name="ground">A floor that stops copies and takes marks. Without it nothing collides.</param>
    public EffectSimulator(EffectDefinition effect, int seed = 0, bool repeat = false, EffectGround? ground = null)
    {
        Effect = effect;
        Seed = seed;
        Repeat = repeat;
        _planes = ground?.Planes ?? [];
        _facing = EffectAxis.From(ground is { Wall: not null, PointAtWall: true } ? Vector3.UnitX : ground?.PointDown == true ? -Vector3.UnitZ : Vector3.UnitZ);
        _primitives = effect.AllPrimitives;
        _spawned = new long[_primitives.Length];

        ImmutableArray<EffectDefinition> effects = [effect, .. effect.Nested];
        _effects = new Range[effects.Length];
        var indices = new Dictionary<string, int>();
        for (int i = 0, first = 0; i < effects.Length; first += effects[i++].Primitives.Length)
        {
            _effects[i] = new(first, effects[i].Primitives.Length);
            indices.TryAdd(effects[i].Name, i);
        }

        _starts = [.. _primitives.Select(p => new Starts(Find(p.Played), Find(p.Emitted), Find(p.AtDeath),
            ground == null ? [] : Find(p.AtImpact)))];
        Duration = FindDuration();
        Restart();

        int[] Find(ImmutableArray<string> names) =>
            [.. names.Select(name => indices.GetValueOrDefault(EffectLoader.Key(name), -1)).Where(i => i >= 0)];
    }

    public EffectDefinition Effect { get; }
    public int Seed { get; }
    public bool Repeat { get; }

    /// <summary>Time until every copy has expired, or the longest time to simulate when repeating. Marks on the
    /// ground stay.</summary>
    public TimeSpan Duration { get; }

    /// <summary>The time of the current step.</summary>
    public TimeSpan Time => TimeSpan.FromMilliseconds(_time);

    /// <summary>Valid until the time changes.</summary>
    public ReadOnlySpan<EffectParticle> Live => CollectionsMarshal.AsSpan(_live);
    public int PendingCount => _pending.Count;

    /// <summary>Copies that did not fit the limits so far.</summary>
    public long Dropped { get; private set; }
    internal long OverBudget { get; private set; }
    internal long QueueFull { get; private set; }

    /// <summary>Nested effects that did not start because of <see cref="MaxDepth"/>.</summary>
    public long Stopped { get; private set; }

    /// <summary>Copies of a primitive so far, including sounds and others that do not stay.</summary>
    public long SpawnedBy(int primitive) => _spawned[primitive];

    // Effect, seed, repeat and ground are immutable for this simulator. No seek
    // can rewind to 30s, so at most 29 completed seconds need a snapshot.
    private sealed record Checkpoint(EffectParticle[] Live, (Pending Element, (long Due, long Order) Priority)[] Pending,
        long[] Spawned, long NextPlay, long Plays, long Order, int Decals, long Dropped, long Stopped, long Budget, long Queue);

    private readonly Checkpoint?[] _seconds = new Checkpoint[(int)MaxDuration.TotalSeconds];

    private void Restore(int second)
    {
        while (second > 0 && _seconds[second] == null) second--;
        if (_seconds[second] is not { } state)
        {
            Restart();
            return;
        }

        _time = second * 1000;
        _live.Clear();
        _live.AddRange(state.Live);
        _pending.Clear();
        _pending.EnqueueRange(state.Pending);
        state.Spawned.CopyTo(_spawned, 0);
        (_nextPlay, _plays, _order, _decals, Dropped, Stopped) =
            (state.NextPlay, state.Plays, state.Order, state.Decals, state.Dropped, state.Stopped);
        (OverBudget, QueueFull) = (state.Budget, state.Queue);
    }

    internal void RestartWithIndex(EffectTimeline? timeline)
    {
        _timeline = timeline;
        Restart();
    }

    public void Restart()
    {
        _live.Clear();
        _pending.Clear();
        Array.Clear(_spawned);
        _time = _nextPlay = _plays = _order = 0;
        Dropped = Stopped = OverBudget = QueueFull = 0;
        _decals = 0;
        RunStep();
    }

    /// <summary>Moves to the last step at or before <paramref name="time"/>.</summary>
    public void Seek(TimeSpan time)
    {
        long target = Math.Clamp(time.Ticks, 0, MaxDuration.Ticks) / (StepMilliseconds * TimeSpan.TicksPerMillisecond) * StepMilliseconds;
        if (target < _time) Restore((int)(target / 1000));
        while (_time < target)
        {
            _time += StepMilliseconds;
            RunStep();
            if (_time % 1000 == 0 && _time / 1000 < _seconds.Length)
                _seconds[_time / 1000] ??= new(_live.ToArray(), _pending.UnorderedItems.ToArray(),
                    (long[])_spawned.Clone(), _nextPlay, _plays, _order, _decals, Dropped, Stopped, OverBudget, QueueFull);
        }
    }

    private void RunStep()
    {
        _budget = MaxCopiesPerStep;
        // Copies that start here move in the next step.
        for (int i = 0, count = _live.Count; i < count; i++)
        {
            var particle = _live[i];
            if (Move(ref particle)) _live[i] = particle;
            else _live[i] = particle with { End = Removed };
        }

        _live.RemoveAll(p => p.End == Removed);
        while (_pending.TryPeek(out var next, out var at) && at.Due <= _time)
        {
            _pending.Dequeue();
            Spawn(next, _time - at.Due);
        }

        if (_time >= _nextPlay && (_plays == 0 || Repeat))
        {
            Play(0, Mix(Mix((uint)Seed) + (ulong)_plays), new(default, _facing, -1, 0));
            _plays++;
            _nextPlay = _time + Effect.RepeatDelay;
        }

        if (_decals > MaxDecals) RemoveOldDecals();
    }

    /// <summary>Runs bounces, trails and the end of a copy up to the current step. False when it is gone.</summary>
    private bool Move(ref EffectParticle particle)
    {
        var primitive = _primitives[particle.Primitive];
        var starts = _starts[particle.Primitive];
        // The last millisecond of a life is still drawn.
        bool expired = particle.End < _time;
        double now = expired ? particle.End : _time;
        if (_planes.Length != 0 && particle.Path.Solid && !Collide(ref particle, primitive, now)) return false;

        if (starts.Emit.Length > 0)
        {
            var position = particle.Path.PositionAt(now);
            float distance = EffectMotion.EmitDistance(primitive, particle.Seed, particle.Events);
            if (Vector3.DistanceSquared(position, particle.Trail) >= distance * distance)
            {
                var axis = EffectMotion.ModelAxis(primitive, particle, now);
                // The game passes on the scale of the model.
                if (!primitive.Models.IsEmpty) axis = axis.Scaled(EffectMotion.Sample(primitive, particle, now).Size);
                Start(ref particle, starts.Emit[EffectMotion.PickEmit(starts.Emit.Length, particle.Seed)], position, axis, "Emit");
                particle = particle with { Trail = position };
            }
        }

        if (!expired) return true;
        if (starts.Death.Length > 0)
            Start(ref particle, starts.Death[EffectMotion.PickDeath(starts.Death.Length, particle.Seed)],
                particle.Path.PositionAt(now), EffectMotion.DeathAxis(particle.Seed), "Death");
        return false;
    }

    private bool Collide(ref EffectParticle particle, EffectPrimitive primitive, double now)
    {
        for (int hits = 0; hits < MaxHitsPerStep && particle.Path.Solid; hits++)
        {
            var path = particle.Path;
            double time = double.PositiveInfinity;
            Plane contact = default;
            foreach (var surface in _planes)
            {
                var plane = surface;
                if (primitive.Flags.HasFlag(EffectFlags.UseBBox))
                {
                    var corner = Vector3.Min(primitive.Min * plane.Normal, primitive.Max * plane.Normal);
                    plane.D += corner.X + corner.Y + corner.Z;
                }
                if (Plane.DotCoordinate(plane, path.Position) < 0)
                {
                    particle = particle with { Path = path.StoppedAt(path.Start, path.Position) };
                    return true;
                }
                if (path.FallTime(plane) is not { } t || t >= time) continue;
                time = t;
                contact = plane;
            }
            if (time > now) break;
            var normal = contact.Normal;
            var position = path.PositionAt(time);
            position -= normal * Plane.DotCoordinate(contact, position);
            _timeline?.Collision(particle, time, position, normal);
            int[] impacts = _starts[particle.Primitive].Impact;
            if (impacts.Length > 0)
                Start(ref particle, impacts[EffectMotion.PickImpact(impacts.Length, particle.Seed)], position, EffectAxis.From(normal), "Impact");
            // This skips the effect at the end of its life.
            if (primitive.Flags.HasFlag(EffectFlags.ImpactKills)) return false;

            var velocity = path.VelocityAt(time);
            velocity = path.Bounce * Vector3.Reflect(velocity, normal);
            // The game moves it off the surface, and stops it when it is slow.
            position += normal;
            particle = particle with
            {
                Path = velocity.LengthSquared() is >= 100 and < float.PositiveInfinity
                    ? path with { Start = time, Position = position, Velocity = velocity, Bounce = path.Bounce * .5f }
                    : path.StoppedAt(time, position)
            };
        }

        return true;
    }

    private static ulong Child(in EffectParticle particle) => Mix(Mix(particle.Seed) + (ulong)particle.Events);

    private void Start(ref EffectParticle particle, int effect, Vector3 position, EffectAxis axis, string trigger)
    {
        ulong stream = Child(particle);
        particle = particle with { Events = particle.Events + 1 };
        string name = effect == 0 ? Effect.Name : Effect.Nested[effect - 1].Name;
        Play(effect, stream, new(position, axis, particle.Root, particle.Depth + 1, particle.Seed, trigger, name));
    }

    /// <param name="stream">Random values of this play.</param>
    private void Play(int effect, ulong stream, Place place)
    {
        if (place.Depth > MaxDepth)
        {
            if (place.Parent is { } seed && _timeline?.Detail(seed) is { } parent) parent.Stopped++;
            Stopped++;
            return;
        }

        var (first, length) = _effects[effect];
        for (int i = 0; i < length; i++)
        {
            var primitive = _primitives[first + i];
            var from = place.Root < 0 ? place with { Root = i } : place;
            ulong own = Mix(stream + (ulong)i);
            int count = CountOf(primitive, own);
            int copies = Math.Min(count, _budget);
            _budget -= copies;
            Dropped += count - copies;
            OverBudget += count - copies;
            // The game leaves out the shortest delay here.
            double spacing = primitive.EvenDistribution && count > 0
                ? Math.Abs((double)primitive.Delay.Second - primitive.Delay.First) / count : 0;
            for (int copy = 0; copy < copies; copy++)
            {
                ulong seed = Mix(own + (ulong)copy + 1);
                long delay = Whole(primitive.EvenDistribution ? copy * spacing : primitive.Delay.At(new EffectRandom(seed).Next(0)));
                var pending = new Pending(first + i, seed, from, delay);
                if (delay < 1) Spawn(pending, -delay);
                else if (_pending.Count < MaxPending) _pending.Enqueue(pending, (_time + delay, _order++));
                else { Dropped++; QueueFull++; }
            }
        }
    }

    private static int CountOf(EffectPrimitive primitive, ulong stream)
    {
        int count = Whole(Math.Floor(primitive.Count.At(new EffectRandom(stream).Next(0)) + .5));
        return Math.Max(count, primitive.Count.First >= 1 ? 1 : 0);
    }

    private void Spawn(Pending pending, long late)
    {
        int index = pending.Primitive;
        var primitive = _primitives[index];
        var place = pending.Place;
        ulong seed = Mix(pending.Seed + 2);
        bool stays = primitive.HasLife || (primitive.Type == EffectPrimitiveType.Decal && _planes.Length != 0);
        if (stays && _live.Count >= MaxLive)
        {
            Dropped++;
            return;
        }

        _spawned[index]++;
        if (_timeline == null && !stays && _starts[index].Play.Length == 0) return;
        var path = EffectMotion.Spawn(primitive, seed, _time, late, place.Origin, place.Axis, planes: _planes);
        long end = long.MaxValue;
        if (primitive.HasLife)
        {
            int life = Whole(primitive.Life.At(new EffectRandom(pending.Seed).Next(1)));
            // The game removes a copy with a negative life before it draws it.
            end = _time + life;
        }

        var particle = new EffectParticle(index, _time, end, late, seed)
        {
            Path = path, Root = place.Root, Depth = place.Depth, Trail = path.Position
        };
        _timeline?.Record(particle with { End = stays ? Math.Max(_time, end) : _time }, primitive, pending.Delay,
            place.Parent, place.Trigger, place.Depth == 0 ? Effect.Name : place.Effect);
        if (_starts[index].Play is { Length: > 0 } runs)
        {
            int pick = Math.Min((int)(new EffectRandom(Child(particle)).Next(0) * runs.Length), runs.Length - 1);
            Start(ref particle, runs[pick], path.Position, path.Axis, "Play");
        }

        if (path.Hit && _starts[index].Impact is { Length: > 0 } impacts)
            Start(ref particle, impacts[EffectMotion.PickImpact(impacts.Length, seed)], path.Target, EffectAxis.From(path.HitNormal), "Impact");

        // Nested effects can have taken the last place.
        if (!stays || end < _time) return;
        if (_live.Count >= MaxLive) { Dropped++; return; }
        if (primitive.Type == EffectPrimitiveType.Decal)
        {
            if (Project(path) is not { } mark) return;
            particle = particle with { Path = path with { Position = mark.Point, Target = mark.Point, Axis = EffectAxis.From(mark.Normal) } };
            _decals++;
        }

        _live.Add(particle);
    }

    /// <summary>Where a mark lands on the ground, or null when that is too far or too steep.</summary>
    private (Vector3 Point, Vector3 Normal)? Project(in EffectPath path)
    {
        var direction = EffectAxis.Unit(path.Axis.Forward);
        (Vector3, Vector3)? mark = null;
        float nearest = float.PositiveInfinity;
        foreach (var plane in _planes)
        {
            float facing = Vector3.Dot(direction, plane.Normal);
            if (facing <= .5f) continue;
            float distance = Plane.DotCoordinate(plane, path.Position) / facing;
            if (distance is > 20 or < -32 || Math.Abs(distance) >= nearest) continue;
            nearest = Math.Abs(distance);
            mark = (path.Position - distance * direction, plane.Normal);
        }
        return mark;
    }

    private void RemoveOldDecals()
    {
        int extra = _decals - MaxDecals;
        _decals = MaxDecals;
        _live.RemoveAll(p => _primitives[p.Primitive].Type == EffectPrimitiveType.Decal && extra-- > 0);
    }

    private TimeSpan FindDuration()
    {
        if (Repeat) return MaxDuration;
        // An effect can start at several depths, but always lasts equally long at the same one.
        var known = new Dictionary<(int, int), double>();
        // One more step shows the empty scene.
        double steps = Math.Ceiling(End(0, 0) / StepMilliseconds) + 1;
        return TimeSpan.FromMilliseconds(Math.Min(steps * StepMilliseconds, MaxDuration.TotalMilliseconds));

        double End(int effect, int depth)
        {
            if (depth > MaxDepth) return 0;
            if (known.TryGetValue((effect, depth), out double end)) return end;
            var (first, count) = _effects[effect];
            for (int i = first; i < first + count; i++)
            {
                var primitive = _primitives[i];
                if (!(primitive.Count.Largest >= .5)) continue;
                double delay = primitive.EvenDistribution
                    ? Math.Abs((double)primitive.Delay.Second - primitive.Delay.First) : Math.Max(0, primitive.Delay.Largest);
                double life = primitive.HasLife ? Math.Max(0, primitive.Life.Largest)
                    : primitive.Type == EffectPrimitiveType.Decal && _planes.Length != 0 ? DecalDuration : 0;
                // A copy, and an effect it starts, can start up to a step late.
                double last = delay + life + StepMilliseconds;
                var (play, emit, death, impact) = _starts[i];
                double nested = 0;
                foreach (int next in (int[])[.. play, .. emit, .. death, .. impact]) nested = Math.Max(nested, End(next, depth + 1));
                end = Math.Max(end, nested > 0 ? last + nested + StepMilliseconds : last);
            }

            known[(effect, depth)] = end;
            return end;
        }
    }

    private static int Whole(double value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);
}
