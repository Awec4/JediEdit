using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

internal sealed record FrameEffect(AnimationEvent Event, EffectScene Scene);
internal sealed record BladeEffect(int First, int Count, EffectScene Scene);
internal sealed record MotionEffects(FrameEffect[] Frames, BladeEffect[] Blades)
{
    internal AnimationSound[] Sounds { get; init; } = [];
}
/// <summary>A sound that playback just crossed. The game does not play it while the clip runs backwards here.</summary>
internal readonly record struct SoundCue(AnimationSound Event, string Name, bool Reverse);
internal readonly record struct MotionBurst(EffectScene Scene, Matrix4x4 Placement, TimeSpan Age, bool Contact);

/// <summary>Owns the event cursors, blade history and one-shot instances of one viewport.</summary>
internal sealed class MotionPlayback(ModelPreviewScene model, MotionEffects effects, TimeProvider? time = null)
{
    private readonly PlaybackClock _tail = new(EffectSimulator.MaxDuration, time) { Loop = false };
    private readonly SkeletalPose? _pose = model.Glm is { } glm ? new(glm.Skeleton) : null;
    private readonly Matrix4x4[] _bones = new Matrix4x4[model.Skeleton?.Bones.Length ?? 0];
    private readonly List<Md3Timeline.Crossing> _crossings = [];
    private readonly ILookup<int, FrameEffect> _events = effects.Frames.ToLookup(f => f.Event.Frame);
    private readonly ILookup<int, (AnimationSound Event, int Index)> _sounds =
        effects.Sounds.Select((e, i) => (e, i)).ToLookup(s => s.e.Frame, s => (s.e, s.i));
    private readonly Dictionary<int, BladeSweep> _previous = [];
    private readonly HashSet<int> _touching = [];
    private PreviewVertex[]? _intermediate;
    private GlmAnimation.Player? _player;
    private Md3Timeline.Cursor _primary, _secondary;
    private int _split = -1;
    private bool _initialized, _snap;
    internal List<MotionBurst> Active { get; } = [];
    /// <summary>The sounds of the last <see cref="Update"/>, oldest first.</summary>
    internal List<SoundCue> Cues { get; } = [];
    internal IEnumerable<PreparedMaterial> Library => effects.Frames.Select(f => f.Scene)
        .Concat(effects.Blades.Select(b => b.Scene)).Distinct().SelectMany(s => s.Library.ToArray());
    internal bool Truncated { get; private set; }
    internal bool Finishing => _tail.IsRunning;
    internal void Suspend(bool value) => _tail.SetSuspended(value);

    // Let a burst on the last frame of a non-repeating clip finish. A user
    // pause never starts this clock.
    private void Finish(double speed)
    {
        if (Active.Count == 0) return;
        _tail.Speed = speed;
        _tail.Restart();
    }

    internal void Tick(bool childrenRunning = false)
    {
        long before = _tail.Travel;
        _tail.Tick();
        Advance(_tail.Travel - before, 0, skipContacts: childrenRunning);
        if (!Active.Any(b => !childrenRunning || !b.Contact)) _tail.Pause();
    }

    private void Advance(long elapsed, long childTicks, bool skipContacts = false)
    {
        for (int i = Active.Count - 1; i >= 0; i--)
        {
            var burst = Active[i];
            if (skipContacts && burst.Contact) continue;
            long advance = burst.Contact ? Math.Max(elapsed, childTicks) : elapsed;
            TimeSpan age = burst.Age + TimeSpan.FromTicks(advance);
            if (age >= burst.Scene.Duration) Active.RemoveAt(i);
            else Active[i] = burst with { Age = age };
        }
    }

    internal void Update(Md3Timeline primary, Md3Timeline secondary, int split,
        ReadOnlySpan<PreviewVertex> vertices, bool snap, AttachmentPlayback? children = null)
    {
        var lower = primary.Position;
        var upper = secondary.Position;
        bool reset = !_initialized || split != _split || lower.Revision != _primary.Revision ||
            split >= 0 && upper.Revision != _secondary.Revision;
        long lowerTicks = reset ? 0 : lower.Travel - _primary.Travel;
        long upperTicks = reset || split < 0 ? 0 : upper.Travel - _secondary.Travel;
        long elapsed = Math.Max(lowerTicks, upperTicks);
        Truncated = false;
        Cues.Clear();
        if (reset)
        {
            _tail.Pause();
            Active.Clear();
        }
        else Advance(elapsed, children?.ElapsedTicks ?? 0);
        // Play at the end rewinds the clock. Only that new playthrough should emit its first frame.
        bool replay = _initialized && split == _split && primary.StartedFromBeginning(_primary);
        if ((!reset || replay) && effects.Frames.Length + effects.Sounds.Length > 0)
        {
            Dispatch(primary, _primary, false);
            if (split >= 0) Dispatch(secondary, _secondary, true);
        }
        if (effects.Blades.Length > 0)
        {
            if (reset || snap != _snap) _touching.Clear();
            long last = reset || snap != _snap ? 0 : Math.Max(elapsed, children?.ElapsedTicks ?? 0);
            if (last > 0)
            {
                // A low refresh rate can hide an entire downward stroke between two high poses.
                _crossings.Clear();
                primary.Crossings(_primary, _crossings);
                if (split >= 0) secondary.Crossings(_secondary, _crossings);
                children?.Crossings(_crossings);
                _crossings.Sort(static (a, b) => b.Age.CompareTo(a.Age));
                int remaining = 8;
                foreach (var crossing in _crossings)
                {
                    long age = crossing.Age;
                    if (age <= 0 || age >= last) continue;
                    if (remaining-- == 0) { Truncated = true; break; }
                    var sample = primary.SampleAgo(Math.Min(age, lowerTicks));
                    _intermediate ??= model.Vertices.ToArray();
                    if (model.Glm is { } animation)
                    {
                        _player ??= new(animation);
                        _player.WriteVertices(sample, _intermediate, split, secondary.SampleAgo(Math.Min(age, upperTicks)),
                            includeAttachments: children == null);
                    }
                    else model.Md3?.WriteVertices(sample, _intermediate, includeAttachments: children == null);
                    children?.WriteAt(model, sample, _player?.Bones ?? model.InitialBones, _intermediate, age);
                    Sweep(_intermediate, snap, last, age);
                    last = age;
                }
            }
            Sweep(vertices, snap, last, 0);
        }
        if (!primary.IsPlaying && !secondary.IsPlaying && !_tail.IsPlaying &&
            (lowerTicks > 0 && primary.AtEnd || upperTicks > 0 && secondary.AtEnd ||
             children is { Running: false, ElapsedTicks: > 0 } && Active.All(b => b.Contact)))
            Finish(primary.Speed);
        (_primary, _secondary, _split, _snap, _initialized) = (lower, upper, split, snap, true);

        void Dispatch(Md3Timeline track, Md3Timeline.Cursor previous, bool isUpper)
        {
            _crossings.Clear();
            track.Crossings(previous, _crossings);
            for (int i = _crossings.Count - 1; i >= 0; i--)
            {
                var crossing = _crossings[i];
                bool posed = false;
                int first = Cues.Count;
                foreach (var (e, index) in _sounds[crossing.Source])
                {
                    if (split >= 0 && e.Upper != isUpper || crossing.Clip != null && crossing.Clip != e.Clip) continue;
                    var random = new EffectRandom((ulong)(track.Position.Travel - crossing.Age));
                    if (e.Chance > 0 && random.Next(index * 2) * 100 >= e.Chance) continue;
                    string name = e.Names[(int)(random.Next(index * 2 + 1) * e.Names.Length)];
                    // Without a clip, every clip that shares this frame repeats the record.
                    if (crossing.Clip == null && Cues.Skip(first).Any(c => c.Name == name)) continue;
                    Cues.Add(new(e, name, crossing.Clip?.Fps < 0));
                }
                foreach (var trigger in _events[crossing.Source])
                {
                    var e = trigger.Event;
                    if ((split >= 0 && e.Upper != isUpper) ||
                        (crossing.Clip != null && crossing.Clip != e.Clip)) continue;
                    if (e.Chance > 0 && new EffectRandom((ulong)(track.Position.Travel - crossing.Age))
                        .Next(e.Frame) * 100 >= e.Chance) continue;
                    var sample = primary.SampleAgo(Math.Min(crossing.Age, lowerTicks));
                    if (!posed && e.Bolt != null)
                    {
                        _pose?.Evaluate(sample, _bones, split, secondary.SampleAgo(Math.Min(crossing.Age, upperTicks)));
                        posed = true;
                    }
                    var placement = e.Bolt == null ? Matrix4x4.CreateTranslation(model.ToDisplay(default))
                        : model.EffectPlacement(0, sample, _bones, e.Bolt);
                    if (placement is { } anchor) Start(trigger.Scene, anchor, crossing.Age);
                }
            }
        }
    }

    private void Sweep(ReadOnlySpan<PreviewVertex> vertices, bool snap, long from, long to)
    {
        float floor = snap && model.Measure(vertices) is { } body ? body.Min.Y : model.ToDisplay(default).Y;
        foreach (var blade in effects.Blades)
        for (int i = blade.First; i < blade.First + blade.Count; i += BladeRig.VertexCount)
        {
            var next = BladeRig.Segment(vertices[i..], floor);
            if (from > to && _previous.TryGetValue(i, out var last) && last.Contact(next) is { } hit && _touching.Add(i))
                Start(blade.Scene, Matrix4x4.CreateTranslation(hit.Point), from - (long)((from - to) * hit.Fraction), true);
            if (!next.Valid || next.Base.Y > floor && next.Tip.Y > floor) _touching.Remove(i);
            _previous[i] = next;
        }
    }

    private void Start(EffectScene scene, Matrix4x4 placement, long ticks, bool contact = false)
    {
        if (ticks >= scene.Duration.Ticks) return;
        if (Active.Count == 32)
        {
            Active.RemoveAt(0);
            Truncated = true;
        }
        Active.Add(new(scene, placement, TimeSpan.FromTicks(ticks), contact));
    }
}
