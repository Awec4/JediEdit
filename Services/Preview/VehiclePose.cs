using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using JediEdit.Models.Fa;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

public enum DamageRegion { Unmapped, Front, Back, Left, Right }

internal sealed record VehiclePose(Matrix4x4[]? Bones, string Label, string? Warning = null, int FrameCount = 0)
{
    internal GlaAnimation? Animation { get; init; }

    public static VehiclePose Load(AssetResolver resolver, GlmModel mesh, int selection = 0,
        CancellationToken token = default)
    {
        string path = mesh.GlaPath;
        int frames = 0;
        GlaAnimation? animation = null;
        try
        {
            animation = ModelValidation.ReadAnimation(mesh, resolver, token);
            frames = animation.FrameCount;
            if (selection == 2) return new(null, "GLM bind pose", null, frames) { Animation = animation };
            string sequence = "GLA";
            int frame = selection - 3;
            if (selection < 2)
            {
                string cfgPath = path[..(path.LastIndexOf('/') + 1)] + "animation.cfg";
                var cfg = Encoding.UTF8.GetString(resolver.ReadBytes(cfgPath, 1024 * 1024, token));
                (sequence, frame) = SelectFrame(cfg, selection == 1);
            }
            return new(animation.SkinMatrices(frame), $"{sequence} frame {frame}", null, frames) { Animation = animation };
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException
            or UnauthorizedAccessException or OverflowException or NotSupportedException)
        {
            string requested = selection == 0 ? "Flight pose" : "Requested pose";
            return new(null, "GLM bind pose", $"{requested} unavailable. Using GLM bind pose. {ex.Message}", frames) { Animation = animation };
        }
    }

    /// <summary>The tag that marks a model as a vehicle when no .veh file names it.</summary>
    public static bool HasExhaust(GlmModel model) =>
        model.Surfaces.Any(s => s.IsBolt && s.Name.Equals("*exhaust1", StringComparison.OrdinalIgnoreCase));

    // G_ShipSurfaceForSurfName uses case-sensitive prefixes, independently of FX bolts.
    public static DamageRegion Region(string name)
    {
        bool Starts(string prefix) => name.StartsWith(prefix, StringComparison.Ordinal);
        if (Starts("nose") || Starts("f_gear") || Starts("glass")) return DamageRegion.Front;
        if (Starts("body")) return DamageRegion.Back;
        if (Starts("l_wing1") || Starts("l_wing2") || Starts("l_gear")) return DamageRegion.Left;
        if (Starts("r_wing1") || Starts("r_wing2") || Starts("r_gear")) return DamageRegion.Right;
        return DamageRegion.Unmapped;
    }

    private static (string Sequence, int Frame) SelectFrame(string cfg, bool resting)
    {
        var lines = FaParser.Parse(cfg.TrimStart('\uFEFF')).Tokens.OfType<FaKeyValueToken>().ToList();
        string[] choices = resting ? ["BOTH_VS_IDLE", "BOTH_GEARS_OPEN", "BOTH_WINGS_CLOSE"]
            : ["BOTH_WINGS_OPEN", "BOTH_GEARS_CLOSE", "BOTH_VS_IDLE"];
        foreach (string sequence in choices)
        {
            var line = lines.LastOrDefault(l => l.Key.Equals(sequence, StringComparison.OrdinalIgnoreCase));
            if (line == null) continue;
            var parts = line.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 4 || !int.TryParse(parts[0], out int start) || start < 0 ||
                !int.TryParse(parts[1], out int count) || count < 1 ||
                !float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float fps) ||
                !float.IsFinite(fps) || fps == 0)
                throw new InvalidDataException($"Invalid {sequence} animation.");
            // g_client reverses the endpoints for negative speed. G2_TimingModel
            // freezes at endFrame + 1 in reverse and endFrame - 1 going forward.
            return (sequence, checked(fps < 0 ? start + 1 : start + count - 1));
        }
        throw new InvalidDataException("No matching animation in animation.cfg.");
    }

    internal static Vector3 Position(GlmSurface surface, int index, Matrix4x4[]? bones)
    {
        var point = surface.Vertices[index].Position;
        if (bones == null) return point;
        var transformed = Vector3.Zero;
        foreach (var weight in surface.Weights[index])
            transformed += Vector3.Transform(point, bones[weight.BoneIndex]) * weight.Weight;
        return transformed;
    }

    // G2_ProcessSurfaceBolt uses vertex order, not triangle indices. WP_CalcVehMuzzle
    // takes NEGATIVE_Y from the bolt matrix. GLM model forward is -Y before root rotation.
    internal static Vector3? BoltDirection(GlmSurface surface, Matrix4x4[]? bones)
    {
        return Bolt(surface, bones) is { } tag ? -tag.AxisY : null;
    }

    internal static Md3Tag? Bolt(GlmSurface surface, Matrix4x4[]? bones)
    {
        var v = surface.Vertices;
        if (v.Length < 3) return null;
        var origin = Position(surface, 2, bones);
        var first = Position(surface, 0, bones);
        var axis = Vector3.Normalize(first - origin);
        var edge = Position(surface, 1, bones) - first;
        var projected = edge - Vector3.Dot(edge, axis) * axis;
        if (!(projected.LengthSquared() > 1e-10f * edge.LengthSquared())) return null;
        var y = Vector3.Normalize(projected);
        return new(surface.Name, origin, axis, y, Vector3.Normalize(Vector3.Cross(axis, y)));
    }

}
