using System;
using System.Collections.Immutable;
using System.Numerics;

namespace JediEdit.Models.Preview;

/// <summary>The primitives of an effect, named as in the file.</summary>
public enum EffectPrimitiveType
{
    Particle, Line, Tail, Cylinder, Electricity, Emitter, Decal, OrientedParticle, Sound, Light, CameraShake, Flash, FxRunner
}

/// <summary>Flags of a primitive, named as in the file. Only those that matter to the preview.</summary>
[Flags]
public enum EffectFlags
{
    None = 0, UseAlpha = 1, SetShaderTime = 2, LocalizedFlash = 4, UsePhysics = 8, ExpensivePhysics = 16,
    ImpactFx = 32, ImpactKills = 64, DeathFx = 128, EmitFx = 256, PlayerView = 512, DepthHack = 1024, Relative = 2048
}

/// <summary>Spawn flags, named as in the file.</summary>
[Flags]
public enum EffectSpawnFlags
{
    None = 0, OrgOnSphere = 1, OrgOnCylinder = 2, AxisFromSphere = 4, Org2FromTrace = 8, TraceImpactFx = 16,
    Org2IsOffset = 32, CheapOrgCalc = 64, CheapOrg2Calc = 128, AbsoluteVel = 256, AbsoluteAccel = 512,
    RandRotAroundFwd = 1024, EvenDistribution = 2048, RgbComponentInterpolation = 4096, AffectedByWind = 8192
}

/// <summary>How a value moves from start to end. As in the game, nonlinear and wave together mean clamp.</summary>
[Flags]
public enum EffectTransitionFlags { None = 0, Linear = 1, Random = 2, Nonlinear = 4, Wave = 8, Clamp = Nonlinear | Wave }

/// <summary>A random range as the file has it. The first value can be the larger one.</summary>
public readonly record struct EffectRange(float First, float Second)
{
    public EffectRange(float value) : this(value, value) { }
    public float Largest => Math.Max(First, Second);
    public float At(float fraction) => First + fraction * (Second - First);
}

public readonly record struct EffectVectorRange(Vector3 First, Vector3 Second)
{
    public EffectVectorRange(Vector3 value) : this(value, value) { }
    public Vector3 At(Vector3 fraction) => First + fraction * (Second - First);
}

public sealed record EffectTransition
{
    public EffectRange Start { get; init; } = new(1);
    public EffectRange End { get; init; } = new(1);
    public EffectRange Parameter { get; init; }
    public EffectTransitionFlags Flags { get; init; }
}

public sealed record EffectColorTransition
{
    public EffectVectorRange Start { get; init; } = new(Vector3.One);
    public EffectVectorRange End { get; init; } = new(Vector3.One);
    public EffectRange Parameter { get; init; }
    public EffectTransitionFlags Flags { get; init; }
}

/// <summary>One primitive with the game's defaults for missing values. Times are in milliseconds, vectors are
/// forward, right and up from the effect.</summary>
public sealed record EffectPrimitive(EffectPrimitiveType Type, string Label)
{
    public EffectRange Count { get; init; } = new(1);
    public EffectRange Life { get; init; } = new(50);
    public EffectRange Delay { get; init; }
    public EffectFlags Flags { get; init; }
    public EffectSpawnFlags SpawnFlags { get; init; }
    public bool EvenDistribution => SpawnFlags.HasFlag(EffectSpawnFlags.EvenDistribution);

    public EffectVectorRange Origin { get; init; }
    public EffectVectorRange Origin2 { get; init; }
    public EffectVectorRange Velocity { get; init; }
    public EffectVectorRange Acceleration { get; init; }
    public EffectRange Gravity { get; init; }
    public EffectRange Radius { get; init; } = new(10);
    public EffectRange Height { get; init; } = new(10);
    public EffectRange Rotation { get; init; }
    public EffectRange RotationDelta { get; init; }

    public EffectColorTransition Color { get; init; } = new();
    public EffectTransition Alpha { get; init; } = new();
    public EffectTransition Size { get; init; } = new();
    public EffectTransition Length { get; init; } = new();
    public ImmutableArray<string> Shaders { get; init; } = [];

    /// <summary>Whether a copy stays for its life. The others only trigger something once.</summary>
    public bool HasLife => Type is not (EffectPrimitiveType.Decal or EffectPrimitiveType.Sound or
        EffectPrimitiveType.CameraShake or EffectPrimitiveType.FxRunner);

    public bool IsDrawn => Type is EffectPrimitiveType.Particle or EffectPrimitiveType.OrientedParticle or
        EffectPrimitiveType.Line or EffectPrimitiveType.Tail or EffectPrimitiveType.Light or EffectPrimitiveType.Flash;
}

/// <summary>What the preview plays, captured from a document. Later edits do not change it.</summary>
public sealed record EffectDefinition(int RepeatDelay, ImmutableArray<EffectPrimitive> Primitives);
