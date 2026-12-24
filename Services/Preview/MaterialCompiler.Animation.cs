using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using JediEdit.Models.Fa;

namespace JediEdit.Services.Preview;

public static partial class MaterialCompiler
{
    internal static IEnumerable<string> AnimationArguments(string value) =>
        Regex.Matches(value, "\"[^\"]*\"|\\S+").Select(match => match.Value.Trim('"'));

    private static AnimatedMap? CompileAnimation(FaKeyValueToken map, int stage, List<string> diagnostics)
    {
        var args = AnimationArguments(map.Value).Take(34).ToArray();
        if (args.Length < 2 || !double.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture,
            out double rate) || !double.IsFinite(rate) || rate <= 0 || rate > float.MaxValue ||
            (args.Length - 1) / rate >= TimeSpan.MaxValue.TotalSeconds - 1)
        {
            diagnostics.Add($"Stage {stage}: {map.Key} requires a positive frame rate and image paths.");
            return null;
        }
        if (args.Length > 33) diagnostics.Add($"Stage {stage}: preview uses the first 32 frames.");
        return new(rate, Array.AsReadOnly(args.Skip(1).Take(32).ToArray()),
            map.Key.Equals("oneShotAnimMap", StringComparison.OrdinalIgnoreCase));
    }

    private static bool Numbers(ReadOnlySpan<string> args, Span<float> output)
    {
        if (args.Length != output.Length) return false;
        for (int i = 0; i < args.Length; i++)
            if (!float.TryParse(args[i], NumberStyles.Float, CultureInfo.InvariantCulture, out output[i]) ||
                !float.IsFinite(output[i])) return false;
        return true;
    }

    private static ShaderWave? ParseWave(string value, string command)
    {
        var parts = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        Span<float> n = stackalloc float[4];
        if (parts.Length != 6 || parts[0] != command || !Numbers(parts.AsSpan(2), n) ||
            !Enum.TryParse<WaveShape>(parts[1], true, out var shape) || !Enum.IsDefined(shape) ||
            !char.IsLetter(parts[1][0])) return null;
        return new(shape, n[0], n[1], n[2], n[3]);
    }

    private static TextureModifier? ParseModifier(string value)
    {
        var parts = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        Span<float> n = stackalloc float[6];
        var args = parts.AsSpan(1);
        switch (parts[0])
        {
            case "scale" when Numbers(args, n[..2]):
                return new(ModifierKind.Transform, Matrix3x2.CreateScale(n[0], n[1]));
            case "scroll" when Numbers(args, n[..2]):
                return new(ModifierKind.Scroll, Speed: new(n[0], n[1]));
            case "rotate" when Numbers(args, n[..1]):
                return new(ModifierKind.Rotate, Speed: new(n[0], 0));
            case "transform" when Numbers(args, n):
                return new(ModifierKind.Transform, new(n[0], n[1], n[2], n[3], n[4], n[5]));
            case "stretch" when ParseWave(value, "stretch") is { } wave:
                return new(ModifierKind.Stretch, Wave: wave);
            case "turb" when Numbers(args, n[..4]):
                return new(ModifierKind.Turbulence, Wave: new(WaveShape.Sin, n[0], n[1], n[2], n[3]));
            default:
                return null;
        }
    }
}
