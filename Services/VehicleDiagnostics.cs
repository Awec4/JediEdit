using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;
using JediEdit.Services.Preview;

namespace JediEdit.Services;

public sealed class VehicleDiagnostics(GameProfile profile)
{
    private readonly ConcurrentDictionary<string, VehicleTags> _models = new(StringComparer.OrdinalIgnoreCase);

    internal void Clear() => _models.Clear();

    internal VehicleTags Resolve(string model, bool fighter = false)
    {
        if (string.IsNullOrWhiteSpace(model)) return new("No vehicle model specified.");
        return _models.GetOrAdd((fighter ? "fighter:" : "other:") + model, _ =>
        {
            string path = $"models/players/{model}/model.glm";
            try
            {
                var resolver = new AssetResolver(profile);
                var mesh = GlmReader.Read(resolver.ReadBytes(path));
                if (!fighter) return VehicleTags.From(mesh);
                try
                {
                    string glaPath = mesh.GlaPath.Replace('\\', '/').TrimStart('/');
                    string cfgPath = glaPath[..(glaPath.LastIndexOf('/') + 1)] + "animation.cfg";
                    var cfg = Encoding.UTF8.GetString(resolver.ReadBytes(cfgPath, 1024 * 1024));
                    var (sequence, frame) = FlightFrame(cfg);
                    var bones = GlaReader.ReadFrame(resolver.ReadBytes(glaPath), mesh.BoneCount, frame);
                    return VehicleTags.From(mesh, bones, $"{sequence} frame {frame}");
                }
                catch (Exception ex) when (AssetFailure(ex))
                {
                    return VehicleTags.From(mesh, warning: $"Using GLM bind pose for {model}. Flight pose unavailable. {ex.Message}");
                }
            }
            catch (Exception ex) when (AssetFailure(ex))
            {
                return new($"Cannot check tags in {path}. {ex.Message}");
            }
        });
    }

    private static bool AssetFailure(Exception ex) => ex is IOException or InvalidDataException
        or ArgumentException or UnauthorizedAccessException or OverflowException or NotSupportedException;

    private static (string Sequence, int Frame) FlightFrame(string cfg)
    {
        var lines = FaParser.Parse(cfg.TrimStart('\uFEFF')).Tokens.OfType<FaKeyValueToken>().ToList();
        foreach (string sequence in new[] { "BOTH_WINGS_OPEN", "BOTH_GEARS_CLOSE", "BOTH_VS_IDLE" })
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
        throw new InvalidDataException("No wing-open, gear-closed or idle animation.");
    }

    internal IEnumerable<DiagnosticIssue> Scan(FaBlockToken block)
    {
        var fields = block.Children.OfType<FaKeyValueToken>().ToList();
        string Value(string key) => fields.LastOrDefault(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.Value ?? "";
        var model = Value("model");
        bool fighter = Value("type").Equals("VH_FIGHTER", StringComparison.OrdinalIgnoreCase);
        var tags = Resolve(model, fighter);
        DiagnosticIssue Issue(string key, string message, DiagnosticSeverity severity = DiagnosticSeverity.Warning) =>
            new(severity, $"{block.Key} / {key}", message, null, DiagnosticFixKind.None, block.Key, key, null, block);

        var weapons = new[] { Value("weap1"), Value("weap2") };
        var pilotWeapons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields)
        {
            var key = field.Key;
            string value = field.Value.Trim();
            if (value.Length == 0) continue;
            if (VehicleTags.IsWeaponSlot(key, out _))
            {
                pilotWeapons.Add(value);
                if (weapons.Any(w => w.Length > 0) && !weapons.Contains(value, StringComparer.OrdinalIgnoreCase))
                    yield return Issue(key, $"{value} matches neither weap1 nor weap2. Check the active weapon assignments.");
            }
            else if (key.StartsWith("weap", StringComparison.OrdinalIgnoreCase) && int.TryParse(key.AsSpan(4), out int number))
            {
                if (number > 2)
                    yield return Issue(key, $"Only two pilot weapons are supported. {key} is ignored. Turrets have separate slots.");
                else if (number > 0) pilotWeapons.Add(value);
            }
        }
        if (pilotWeapons.Count > 2)
            yield return Issue("weap1", $"Found {pilotWeapons.Count} pilot weapon names. Only two pilot weapons (weap1 and weap2) can fire. Turrets have separate slots.");

        if (tags.PoseWarning != null) yield return Issue("model", tags.PoseWarning);
        if (tags.Failure != null)
        {
            yield return Issue("model", tags.Failure);
            yield break;
        }

        var directions = new List<(string Tag, string Weapon, Vector3 Direction)>();
        foreach (var field in fields)
        {
            string key = field.Key, value = field.Value.Trim();
            if (value.Length == 0) continue;
            if (tags.Requirement(key, value) is { } reason)
            {
                yield return Issue(key, $"{model} — {reason}", DiagnosticSeverity.Error);
                continue;
            }
            if (!VehicleTags.IsWeaponSlot(key, out int slot)) continue;
            string tag = tags.Muzzle(slot)!;
            if (tags.Direction(tag) is not { } direction)
            {
                yield return Issue(key, $"{tag} has a degenerate tag triangle. Check the model before firing.");
                continue;
            }

            float angle = Angle(direction, -Vector3.UnitY);
            if (angle > 3)
                yield return Issue(key, $"{tag} points {angle:F1}° off forward in {tags.Pose}. Check intended convergence and animation.");
            foreach (var other in directions)
            {
                if (!other.Weapon.Equals(value, StringComparison.OrdinalIgnoreCase)) continue;
                float spread = Angle(direction, other.Direction);
                if (spread > 1)
                {
                    yield return Issue(key, $"{tag} and {other.Tag} for {value} diverge by {spread:F1}° in {tags.Pose}.");
                    break;
                }
            }
            directions.Add((tag, value, direction));
        }

        foreach (var (key, prefix, limit) in new[] { ("exhaustFX", "*exhaust", 12), ("trailFX", "*trail", 4) })
        {
            if (Value(key).Length == 0 || !tags.Has(prefix + "1")) continue;
            int gap = 0;
            for (int i = 2; i <= limit; i++)
            {
                if (!tags.Has(prefix + i))
                {
                    if (gap == 0) gap = i;
                }
                else if (gap != 0)
                {
                    yield return Issue(key, $"Missing {prefix}{gap}. The game stops there and skips {prefix}{i} and later tags.");
                    break;
                }
            }
        }

        if (fighter)
        {
            foreach (string side in new[] { "l", "r" })
            {
                string expected = $"*{side}_wingdamage";
                if (tags.Has($"*{side}wingdamage") && !tags.Has(expected))
                    yield return Issue("model", $"Found *{side}wingdamage. Fighter damage effects look for {expected}. Wing hits can induce roll independently of these effects.");
            }
            if (tags.WingsOnSameSide)
                yield return Issue("model", $"Left and right wing hit surfaces lie on the same side of the GLM centerline in {tags.Pose}. Check hit locations. Even light wing damage can induce roll.");
            if (!tags.HasHitSurfaces && fields.Any(f => f.Key.StartsWith("health_", StringComparison.OrdinalIgnoreCase)))
                yield return Issue("model", "No mesh names match fighter hit regions (nose, glass, body, wing or gear prefixes). Direct surface hits cannot use the configured regional health. Collision damage is separate.");
            if (tags.HasWing("l") != tags.HasWing("r"))
                yield return Issue("model", "Only one side has recognized wing hit surfaces (l_wing1/2, r_wing1/2 or gear). Asymmetric wing damage can induce roll.");
        }
    }

    internal static float Angle(Vector3 a, Vector3 b) =>
        MathF.Acos(Math.Clamp(Vector3.Dot(a, b), -1, 1)) * 180 / MathF.PI;
}

// Retain only tag directions and surface names, never the decoded mesh.
internal sealed class VehicleTags(string? failure = null)
{
    public string? Failure { get; } = failure;
    private readonly Dictionary<string, Vector3?> _tags = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _surfaces = new(StringComparer.Ordinal);
    internal bool WingsOnSameSide { get; private set; }

    internal string Pose { get; private init; } = "GLM bind pose";
    internal string? PoseWarning { get; private init; }

    internal static VehicleTags From(GlmModel model, Matrix4x4[]? bones = null,
        string pose = "GLM bind pose", string? warning = null)
    {
        var result = new VehicleTags { Pose = pose, PoseWarning = warning };
        foreach (var surface in model.Surfaces)
        {
            result._surfaces.Add(surface.Name);
            if (surface.IsBolt) result._tags.TryAdd(surface.Name, BoltDirection(surface, bones));
        }
        // Fighter damage is keyed by the hit mesh name, independently of FX bolts.
        var wings = model.Surfaces.Where(s => s.Name is "l_wing1" or "l_wing2" or "r_wing1" or "r_wing2")
            .Where(s => s.Vertices.Length > 0).ToList();
        if (wings.Any(s => s.Name[0] == 'l') && wings.Any(s => s.Name[0] == 'r'))
        {
            var vertices = wings.SelectMany(s => Enumerable.Range(0, s.Vertices.Length).Select(i => Position(s, i, bones)));
            result.WingsOnSameSide = vertices.All(v => v.X < 0) || vertices.All(v => v.X > 0);
        }
        return result;
    }

    private static Vector3 Position(GlmSurface surface, int index, Matrix4x4[]? bones)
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
    private static Vector3? BoltDirection(GlmSurface surface, Matrix4x4[]? bones)
    {
        var v = surface.Vertices;
        if (v.Length < 3) return null;
        var origin = Position(surface, 0, bones);
        var axis = Vector3.Normalize(origin - Position(surface, 2, bones));
        var edge = Position(surface, 1, bones) - origin;
        var projected = edge - Vector3.Dot(edge, axis) * axis;
        if (!(projected.LengthSquared() > 1e-10f * edge.LengthSquared())) return null;
        return -Vector3.Normalize(projected);
    }

    internal string? FieldNote(string key)
    {
        if (key.Equals("model", StringComparison.OrdinalIgnoreCase))
            return Failure ?? PoseWarning ?? $"Tag analysis uses {Pose}.";
        if (Failure == null && IsWeaponSlot(key, out int slot) && Muzzle(slot) is { } tag &&
            Direction(tag) is { } direction)
            return $"{tag} · {VehicleDiagnostics.Angle(direction, -Vector3.UnitY):F2}° off forward · {Pose}";
        return null;
    }

    internal bool Has(string tag) => _tags.ContainsKey(tag);
    internal bool HasHitSurfaces => HasWing("l") || HasWing("r") || _surfaces.Any(s =>
        s.StartsWith("body", StringComparison.Ordinal) || s.StartsWith("nose", StringComparison.Ordinal) ||
        s.StartsWith("glass", StringComparison.Ordinal) || s.StartsWith("f_gear", StringComparison.Ordinal));
    internal bool HasWing(string side) => _surfaces.Any(s =>
        s.StartsWith(side + "_wing1", StringComparison.Ordinal) ||
        s.StartsWith(side + "_wing2", StringComparison.Ordinal) ||
        s.StartsWith(side + "_gear", StringComparison.Ordinal));
    internal Vector3? Direction(string tag) => _tags[tag];
    internal string? Muzzle(int slot) => Has($"*muzzle{slot}") ? $"*muzzle{slot}" :
        Has($"*flash{slot}") ? $"*flash{slot}" : null;

    internal static bool IsWeaponSlot(string key, out int slot)
    {
        slot = 0;
        return key.StartsWith("weapMuzzle", StringComparison.OrdinalIgnoreCase) && int.TryParse(key.AsSpan(10), out slot);
    }

    internal string? Requirement(string key, string value)
    {
        if (Failure != null) return null;
        string? required = key.ToLowerInvariant() switch
        {
            "droidnpc" => "*droidunit",
            "exhaustfx" or "turbofx" => "*exhaust1",
            "trailfx" => "*trail1",
            "nosefx" => "*nosedamage",
            "lwingfx" => "*l_wingdamage",
            "rwingfx" => "*r_wingdamage",
            _ => null
        };
        if (required != null) return Has(required) ? null : $"Requires missing model tag {required}.";
        if (key.Equals("turret1GunnerViewTag", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("turret2GunnerViewTag", StringComparison.OrdinalIgnoreCase))
            return value.StartsWith('*') && !Has(value) ? $"Missing gunner view tag {value}." : null;
        if (!IsWeaponSlot(key, out int slot))
        {
            if (key.ToLowerInvariant() is not ("turret1muzzle1" or "turret1muzzle2" or "turret2muzzle1" or "turret2muzzle2")
                || !int.TryParse(value, out slot) || slot == 0) return null;
        }
        if (slot is < 1 or > 12) return "Vehicle muzzle index must be between 1 and 12.";
        return Muzzle(slot) == null ? $"Requires missing model tag *muzzle{slot} or *flash{slot}." : null;
    }
}
