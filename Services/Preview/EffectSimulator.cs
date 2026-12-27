using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using JediEdit.Models.Preview;
using static JediEdit.Services.Preview.EffectRandom;

namespace JediEdit.Services.Preview;

/// <summary>One live copy of a primitive. Times are in milliseconds. <paramref name="Late"/> is how long
/// before <paramref name="Start"/> it was due, so that its motion can catch up. <paramref name="Seed"/>
/// drives its other random values.</summary>
public readonly record struct EffectParticle(int Primitive, long Start, long End, long Late, ulong Seed);

/// <summary>Decides which copies of each primitive exist at a time. The state depends only on the effect, the
/// seed and the time, so seeking back replays from the start. Each primitive has its own random values:
/// changing one leaves the others as they were. Follows the timing of the game's scheduler, in fixed steps
/// instead of frames.</summary>
public sealed class EffectSimulator
{
    public const int StepMilliseconds = 10;

    /// <summary>The game's own limit. It replaces an old copy when full. Here the new one is dropped.</summary>
    public const int MaxLive = 1800;
    public const int MaxPending = 4096;

    /// <summary>Copies of all primitives that one play can create or schedule.</summary>
    public const int MaxCopiesPerStep = 4096;
    public static readonly TimeSpan MaxDuration = TimeSpan.FromSeconds(30);

    private readonly record struct Pending(int Primitive, ulong Seed);

    private readonly List<EffectParticle> _live = [];
    private readonly PriorityQueue<Pending, (long Due, long Order)> _pending = new();
    private readonly long[] _spawned;
    private long _time;
    private long _nextPlay;
    private long _plays;
    private long _order;

    /// <param name="repeat">Plays the effect again after its repeat delay, as the game does when it loops an effect.</param>
    public EffectSimulator(EffectDefinition effect, int seed = 0, bool repeat = false)
    {
        Effect = effect;
        Seed = seed;
        Repeat = repeat;
        _spawned = new long[effect.Primitives.Length];
        Duration = FindDuration();
        Restart();
    }

    public EffectDefinition Effect { get; }
    public int Seed { get; }
    public bool Repeat { get; }

    /// <summary>Time until every copy has expired, or the longest time to simulate when repeating.</summary>
    public TimeSpan Duration { get; }

    /// <summary>The time of the current step.</summary>
    public TimeSpan Time => TimeSpan.FromMilliseconds(_time);

    /// <summary>Valid until the time changes.</summary>
    public ReadOnlySpan<EffectParticle> Live => CollectionsMarshal.AsSpan(_live);
    public int PendingCount => _pending.Count;

    /// <summary>Copies that did not fit the limits so far.</summary>
    public long Dropped { get; private set; }

    /// <summary>Copies of a primitive so far, including sounds and others that do not stay.</summary>
    public long SpawnedBy(int primitive) => _spawned[primitive];

    public void Restart()
    {
        _live.Clear();
        _pending.Clear();
        Array.Clear(_spawned);
        _time = _nextPlay = _plays = _order = 0;
        Dropped = 0;
        RunStep();
    }

    /// <summary>Moves to the last step at or before <paramref name="time"/>.</summary>
    public void Seek(TimeSpan time)
    {
        long target = Math.Clamp(time.Ticks, 0, MaxDuration.Ticks) / (StepMilliseconds * TimeSpan.TicksPerMillisecond) * StepMilliseconds;
        if (target < _time) Restart();
        while (_time < target)
        {
            _time += StepMilliseconds;
            RunStep();
        }
    }

    private void RunStep()
    {
        // The last millisecond of a life is still drawn.
        _live.RemoveAll(p => p.End < _time);
        while (_pending.TryPeek(out var next, out var at) && at.Due <= _time)
        {
            _pending.Dequeue();
            Spawn(next, _time - at.Due);
        }

        if (_time < _nextPlay || (_plays > 0 && !Repeat)) return;
        Play();
        _nextPlay = _time + Effect.RepeatDelay;
    }

    private void Play()
    {
        int budget = MaxCopiesPerStep;
        for (int i = 0; i < Effect.Primitives.Length; i++)
        {
            var primitive = Effect.Primitives[i];
            ulong stream = Mix(Mix(Mix((uint)Seed) + (ulong)_plays) + (ulong)i);
            int count = CountOf(primitive, stream);
            int copies = Math.Min(count, budget);
            budget -= copies;
            Dropped += count - copies;
            // The game leaves out the shortest delay here.
            double spacing = primitive.EvenDistribution && count > 0
                ? Math.Abs((double)primitive.Delay.Second - primitive.Delay.First) / count : 0;
            for (int copy = 0; copy < copies; copy++)
            {
                ulong seed = Mix(stream + (ulong)copy + 1);
                long delay = Whole(primitive.EvenDistribution ? copy * spacing : primitive.Delay.At(new EffectRandom(seed).Next(0)));
                var pending = new Pending(i, seed);
                if (delay < 1) Spawn(pending, -delay);
                else if (_pending.Count < MaxPending) _pending.Enqueue(pending, (_time + delay, _order++));
                else Dropped++;
            }
        }

        _plays++;
    }

    private static int CountOf(EffectPrimitive primitive, ulong stream)
    {
        int count = Whole(Math.Floor(primitive.Count.At(new EffectRandom(stream).Next(0)) + .5));
        return Math.Max(count, primitive.Count.First >= 1 ? 1 : 0);
    }

    private void Spawn(Pending pending, long late)
    {
        var primitive = Effect.Primitives[pending.Primitive];
        if (!primitive.HasLife)
        {
            _spawned[pending.Primitive]++;
            return;
        }

        if (_live.Count >= MaxLive)
        {
            Dropped++;
            return;
        }

        _spawned[pending.Primitive]++;
        int life = Whole(primitive.Life.At(new EffectRandom(pending.Seed).Next(1)));
        // The game removes a copy with a negative life before it draws it.
        if (life >= 0) _live.Add(new(pending.Primitive, _time, _time + life, late, Mix(pending.Seed + 2)));
    }

    private TimeSpan FindDuration()
    {
        if (Repeat) return MaxDuration;
        double end = 0;
        foreach (var primitive in Effect.Primitives)
        {
            double delay = primitive.EvenDistribution
                ? Math.Abs((double)primitive.Delay.Second - primitive.Delay.First) : Math.Max(0, primitive.Delay.Largest);
            double life = primitive.HasLife ? Math.Max(0, primitive.Life.Largest) : 0;
            // A copy can start up to a step late.
            if (primitive.Count.Largest >= .5) end = Math.Max(end, delay + life + StepMilliseconds);
        }

        // One more step shows the empty scene.
        double steps = Math.Ceiling(end / StepMilliseconds) + 1;
        return TimeSpan.FromMilliseconds(Math.Min(steps * StepMilliseconds, MaxDuration.TotalMilliseconds));
    }

    private static int Whole(double value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);
}
