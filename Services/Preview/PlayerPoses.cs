using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

internal sealed record PlayerPose(string Action, string Name, AnimationClip? Clip)
{
    private static readonly (string Action, string Name)[] Moves =
    [
        ("Idle", "BOTH_STAND1"), ("Walk", "BOTH_WALK1"), ("Run", "BOTH_RUN1"),
        ("Strafe left", "BOTH_STRAFE_LEFT1"), ("Strafe right", "BOTH_STRAFE_RIGHT1"),
        ("Jump", "BOTH_JUMP1"), ("Crouch", "BOTH_CROUCH1"), ("Roll", "BOTH_ROLL_F"),
        ("Fast stance", "BOTH_SABERFAST_STANCE"), ("Strong stance", "BOTH_SABERSLOW_STANCE"),
        ("Dual stance", "BOTH_SABERDUAL_STANCE"), ("Staff stance", "BOTH_SABERSTAFF_STANCE"),
        ("Fast strike", "BOTH_A1_T__B_"), ("Medium strike", "BOTH_A2_T__B_"), ("Strong strike", "BOTH_A3_T__B_"),
        ("Ranged fire", "BOTH_ATTACK1"), ("Pain", "BOTH_PAIN1"), ("Knockdown", "BOTH_KNOCKDOWN1"), ("Death", "BOTH_DEATH1")
    ];

    internal static PlayerPose[] Resolve(ImmutableArray<AnimationClip> clips) =>
        [.. Moves.Select(m => new PlayerPose(m.Action, m.Name, clips.FirstOrDefault(c =>
            c.Name.Equals(m.Name, StringComparison.OrdinalIgnoreCase))))];

    public override string ToString() => $"{Action} · {Name} · " +
        (Clip is { } c ? $"{c.Start}–{c.Start + c.Count - 1} at {c.Fps} fps" : "unavailable");
}

internal sealed record JointComparison(string Joint, float? Length, float? Reference, float? Ratio, float? ReferenceRatio)
{
    internal static IEnumerable<JointComparison> Compare(ImmutableArray<GlaBone> actor, ImmutableArray<GlaBone> reference)
    {
        static float Height(ImmutableArray<GlaBone> bones) => bones.IsEmpty ? 0 :
            bones.Max(b => b.BindPose.Translation.Z) - bones.Min(b => b.BindPose.Translation.Z);
        var names = StringComparer.OrdinalIgnoreCase;
        var a = actor.ToLookup(b => b.Name, names);
        var b = reference.ToLookup(b => b.Name, names);
        float h = Height(actor), r = Height(reference);
        foreach (var name in a.Select(g => g.Key).Union(b.Select(g => g.Key), names))
        {
            var joint = a[name].Count() == 1 ? a[name].First() : null;
            var other = b[name].Count() == 1 ? b[name].First() : null;
            if (joint?.Parent == -1 && other?.Parent == -1) continue;
            float? first = LengthOf(actor, joint), second = LengthOf(reference, other);
            if (joint is { Parent: >= 0 } && other is { Parent: >= 0 } &&
                !names.Equals(actor[joint.Parent].Name, reference[other.Parent].Name)) second = null;
            yield return new(name, first, second, h > 0 ? first / h : null, r > 0 ? second / r : null);
        }

        static float? LengthOf(ImmutableArray<GlaBone> bones, GlaBone? bone) =>
            bone is { Parent: >= 0 } ? Vector3.Distance(bone.BindPose.Translation, bones[bone.Parent].BindPose.Translation) : null;
    }

    public override string ToString() => Length == null || Reference == null
        ? $"{Joint} · missing, ambiguous or different parent"
        : FormattableString.Invariant($"{Joint} · {Length:0.##} / {Reference:0.##}  Δ {Length - Reference:+0.##;-0.##;0} · ") +
          (Ratio.HasValue && ReferenceRatio.HasValue ? FormattableString.Invariant($"{Ratio:P1} / {ReferenceRatio:P1}") : "height unavailable");
}

internal readonly record struct GripOffset(Vector3 Offset, float Degrees)
{
    internal static GripOffset? Compare(Matrix4x4 hand, Matrix4x4? anchor)
    {
        if (anchor == null || !Matrix4x4.Invert(hand, out var inverse)) return null;
        var local = anchor.Value * inverse;
        if (!Matrix4x4.Decompose(local, out var scale, out var rotation, out var offset) ||
            !float.IsFinite(offset.LengthSquared()) || !(scale.X > 0 && scale.Y > 0 && scale.Z > 0) ||
            !float.IsFinite(rotation.LengthSquared()) || rotation.LengthSquared() < 1e-10f) return null;
        rotation = Quaternion.Normalize(rotation);
        return new(local.Translation, 360 / MathF.PI * MathF.Acos(Math.Clamp(Math.Abs(rotation.W), 0, 1)));
    }

    public override string ToString() =>
        FormattableString.Invariant($"Δ ({Offset.X:0.##}, {Offset.Y:0.##}, {Offset.Z:0.##}) · {Offset.Length():0.##} units · {Degrees:0.#}°");
}
