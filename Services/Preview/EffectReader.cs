using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using JediEdit.Models.Fa;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

/// <summary>Reads the primitives of an <c>.efx</c> document the way the game does: later lines win, and a value
/// that is not a number leaves the previous one.</summary>
public static partial class EffectReader
{
    public const int MaxPrimitives = 24;
    private const int DefaultRepeatDelay = 300;
    private const int MaxFlags = 7;
    private const int MaxTransitionFlags = 4;

    public static EffectDefinition Read(FaDocument document) => Read(document, null);

    internal static EffectDefinition Read(FaDocument document, Models.Game.GameFile? file)
    {
        // The game only looks at the first key outside the primitives.
        var (key, value) = Pairs(document.Tokens).FirstOrDefault();
        int repeat = Is(key, "repeatDelay") ? Integer(value) : DefaultRepeatDelay;
        var primitives = document.Tokens.OfType<FaBlockToken>()
            .Select(block => (Block: block, Type: TypeOf(block.Key)))
            .Where(p => p.Type != null)
            .Take(MaxPrimitives)
            .Select((p, i) => ReadPrimitive(p.Block, p.Type!.Value, i + 1) with
            {
                SourceFile = file, SourceBlock = file == null ? null : p.Block
            });
        return new(repeat, [.. primitives]);
    }

    private static EffectPrimitiveType? TypeOf(string key)
    {
        foreach (var type in Enum.GetValues<EffectPrimitiveType>())
            if (Is(key, type.ToString())) return type;
        return null;
    }

    private static EffectPrimitive ReadPrimitive(FaBlockToken block, EffectPrimitiveType type, int number)
    {
        var p = new EffectPrimitive(type, $"{type} {number}");
        foreach (var (key, value) in Pairs(block.Children))
        {
            p = key.ToLowerInvariant() switch
            {
                "count" => p with { Count = Range(value) ?? p.Count },
                "life" => p with { Life = Range(value) ?? p.Life },
                "delay" => p with { Delay = Range(value) ?? p.Delay },
                "origin" => p with { Origin = Vector(value) ?? p.Origin },
                "origin2" => p with { Origin2 = Vector(value) ?? p.Origin2 },
                "velocity" or "vel" => p with { Velocity = Vector(value) ?? p.Velocity },
                "acceleration" or "accel" => p with { Acceleration = Vector(value) ?? p.Acceleration },
                "gravity" => p with { Gravity = Range(value) ?? p.Gravity },
                "radius" => p with { Radius = Range(value) ?? p.Radius },
                "height" => p with { Height = Range(value) ?? p.Height },
                "rotation" => p with { Rotation = Range(value) ?? p.Rotation },
                "rotationdelta" => p with { RotationDelta = Range(value) ?? p.RotationDelta },
                "angle" or "angles" => p with { Angle = Vector(value) ?? p.Angle },
                "angledelta" => p with { AngleDelta = Vector(value) ?? p.AngleDelta },
                "density" => p with { Density = Range(value) ?? p.Density },
                "variance" => p with { Variance = Range(value) ?? p.Variance },
                // These turn physics on.
                "bounce" or "intensity" => Range(value) is { } bounce
                    ? p with { Bounce = bounce, Flags = p.Flags | EffectFlags.UsePhysics } : p,
                "min" => Vector(value) is { } min
                    ? p with { Min = min.First, Flags = p.Flags | EffectFlags.UsePhysics | EffectFlags.UseBBox } : p,
                "max" => Vector(value) is { } max
                    ? p with { Max = max.First, Flags = p.Flags | EffectFlags.UsePhysics | EffectFlags.UseBBox } : p,
                // Several lines add up.
                "flags" or "flag" => p with { Flags = p.Flags | Flags<EffectFlags>(value, MaxFlags).Aggregate(EffectFlags.None, (a, b) => a | b) },
                "spawnflags" or "spawnflag" => p with
                {
                    SpawnFlags = p.SpawnFlags | Flags<EffectSpawnFlags>(value, MaxFlags).Aggregate(EffectSpawnFlags.None, (a, b) => a | b)
                },
                _ => p
            };
        }

        p = p with
        {
            Shaders = Names(block, "shaders", "shader"), Models = Names(block, "models", "model"),
            Sounds = Names(block, "sounds", "sound"),
            PlayFx = Names(block, "playfx"), ImpactFx = Names(block, "impactfx"),
            DeathFx = Names(block, "deathfx"), EmitFx = Names(block, "emitfx")
        };
        // Each list turns its flag on.
        if (!p.Models.IsEmpty) p = p with { Flags = p.Flags | EffectFlags.UseModel };
        if (!p.ImpactFx.IsEmpty) p = p with { Flags = p.Flags | EffectFlags.ImpactFx | EffectFlags.UsePhysics };
        if (!p.DeathFx.IsEmpty) p = p with { Flags = p.Flags | EffectFlags.DeathFx };
        if (!p.EmitFx.IsEmpty) p = p with { Flags = p.Flags | EffectFlags.EmitFx };
        foreach (var group in block.Children.OfType<FaBlockToken>())
        {
            p = group.Key.ToLowerInvariant() switch
            {
                "rgb" => p with { Color = ReadColor(group, p.Color) },
                "alpha" => p with { Alpha = ReadTransition(group, p.Alpha) },
                "size" or "width" => p with { Size = ReadTransition(group, p.Size) },
                "size2" or "width2" => p with { Size2 = ReadTransition(group, p.Size2) },
                "length" or "height" => p with { Length = ReadTransition(group, p.Length) },
                _ => p
            };
        }

        return p;
    }

    private static ImmutableArray<string> Names(FaBlockToken block, params string[] keys) =>
    [
        .. block.Children.SelectMany(token => token switch
        {
            FaKeyValueToken pair when keys.Any(key => Is(pair.Key, key)) => [pair.Value],
            FaListToken list when keys.Any(key => Is(list.Key, key)) => list.Items.Select(i => i.Value),
            _ => Enumerable.Empty<string>()
        }).Select(name => name.Trim()).Where(name => name.Length > 0)
    ];

    private static EffectTransition ReadTransition(FaBlockToken group, EffectTransition t)
    {
        foreach (var (key, value) in Pairs(group.Children))
        {
            t = key.ToLowerInvariant() switch
            {
                "start" => t with { Start = Range(value) ?? t.Start },
                "end" => t with { End = Range(value) ?? t.End },
                "parm" or "parms" => t with { Parameter = Range(value) ?? t.Parameter },
                "flags" or "flag" => t with { Flags = t.Flags | TransitionFlags(value) },
                _ => t
            };
        }

        return t;
    }

    private static EffectColorTransition ReadColor(FaBlockToken group, EffectColorTransition t)
    {
        foreach (var (key, value) in Pairs(group.Children))
        {
            t = key.ToLowerInvariant() switch
            {
                "start" => t with { Start = Vector(value) ?? t.Start },
                "end" => t with { End = Vector(value) ?? t.End },
                "parm" or "parms" => t with { Parameter = Range(value) ?? t.Parameter },
                "flags" or "flag" => t with { Flags = t.Flags | TransitionFlags(value) },
                _ => t
            };
        }

        return t;
    }

    private static EffectTransitionFlags TransitionFlags(string value)
    {
        var flags = Flags<EffectTransitionFlags>(value, MaxTransitionFlags).ToList();
        // With four words the game notices an unknown one and drops the whole line.
        return flags.Count == MaxTransitionFlags && flags.Contains(EffectTransitionFlags.None)
            ? EffectTransitionFlags.None : flags.Aggregate(EffectTransitionFlags.None, (a, b) => a | b);
    }

    /// <summary>One value per word. Unknown words are 0.</summary>
    private static IEnumerable<T> Flags<T>(string value, int limit) where T : struct, Enum =>
        value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(limit)
            .Select(word => Array.Find(Enum.GetNames<T>(), name => Is(word, name)) is { } name ? Enum.Parse<T>(name) : default);

    private static bool Is(string? text, string name) => name.Equals(text, StringComparison.OrdinalIgnoreCase);

    /// <summary>Keys with their value. Where the game expects one value, it takes the first of a list.</summary>
    private static IEnumerable<(string Key, string Value)> Pairs(IEnumerable<FaToken> scope)
    {
        foreach (var token in scope)
        {
            if (token is FaKeyValueToken pair) yield return (pair.Key, pair.Value);
            else if (token is FaListToken list) yield return (list.Key, list.Items.FirstOrDefault()?.Value ?? "");
        }
    }

    private static EffectRange? Range(string value)
    {
        var match = RangePattern().Match(value);
        if (!match.Success) return null;
        float first = float.Parse(match.Groups[1].ValueSpan, NumberStyles.Float, CultureInfo.InvariantCulture);
        float second = match.Groups[2].Success
            ? float.Parse(match.Groups[2].ValueSpan, NumberStyles.Float, CultureInfo.InvariantCulture) : first;
        return float.IsFinite(first) && float.IsFinite(second) ? new(first, second) : null;
    }

    /// <summary>One vector or two. The game drops a line with an incomplete one.</summary>
    private static EffectVectorRange? Vector(string value)
    {
        var numbers = new List<float>();
        for (int at = 0; numbers.Count < 6 && NumberPattern().Match(value, at) is { Success: true } match; at += match.Length)
            numbers.Add(float.Parse(match.Groups[1].ValueSpan, NumberStyles.Float, CultureInfo.InvariantCulture));
        if (numbers.Count is not (3 or 6) || !numbers.TrueForAll(float.IsFinite)) return null;
        var first = new Vector3(numbers[0], numbers[1], numbers[2]);
        return new(first, numbers.Count == 3 ? first : new(numbers[3], numbers[4], numbers[5]));
    }

    private static int Integer(string value)
    {
        var match = IntegerPattern().Match(value);
        return match.Success && double.TryParse(match.ValueSpan, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
            ? (int)Math.Clamp(number, int.MinValue, int.MaxValue) : 0;
    }

    // Text after the numbers is ignored, also without a space between them.
    private const string Number = @"[+-]?(?:[0-9]+\.?[0-9]*|\.[0-9]+)(?:[eE][+-]?[0-9]+)?";

    [GeneratedRegex($@"^\s*({Number})(?:\s*({Number}))?")]
    private static partial Regex RangePattern();

    [GeneratedRegex($@"\G\s*({Number})")]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"^\s*[+-]?[0-9]+")]
    private static partial Regex IntegerPattern();
}
