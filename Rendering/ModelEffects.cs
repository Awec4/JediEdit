using System;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using JediEdit.Models.Preview;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

public sealed partial record ModelPreviewScene
{
    private BladeRig? Rig { get; init; }
    internal Matrix4x4[]? InitialBones { get; init; }
    internal ModelEffects? Effects { get; init; }
    internal MotionEffects? Motion { get; init; }
    public bool CanReplay => Effects != null;
    internal float EffectScale => Scale;

    private static readonly string[] FlashTags = ["tag_flash", "tag_flash1", "tag_muzzle", "tag_muzzle1"];
    private static readonly string[] FlashBolts = ["*flash", "*flash1", "*muzzle", "*muzzle1"];

    private static int FindMuzzle(ImmutableArray<Md3Tag> tags)
    {
        foreach (string name in FlashTags)
            for (int i = 0; i < tags.Length; i++)
                if (tags[i].Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    private static Md3Tag? FindMuzzle(ImmutableArray<GlmSurface> surfaces, Matrix4x4[]? bones)
    {
        foreach (string name in FlashBolts)
            foreach (var surface in surfaces)
                if (surface.IsBolt && surface.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    return VehiclePose.Bolt(surface, bones);
        return null;
    }

    // EffectScene points up (+Y on screen). Rotate that axis onto the firing direction,
    // keeping the roll of the tag and the same camera fit as the weapon.
    internal Matrix4x4? EffectPlacement(int blade, Md3Sample sample, Matrix4x4[]? bones = null, string? mount = null,
        AttachmentPlayback? children = null)
    {
        bones ??= InitialBones;
        Md3Tag? tag;
        float offset = 0;
        if (mount != null)
        {
            if (Md3 != null)
            {
                int index = Enumerable.Range(0, Md3.Tags.Length).FirstOrDefault(i => Md3.Tags[i].Name == mount, -1);
                tag = index < 0 ? null : Md3.Tag(sample, index);
            }
            else tag = Bolts.FirstOrDefault(b => b.Name.Equals(mount, StringComparison.OrdinalIgnoreCase)) is { } b
                ? VehiclePose.Bolt(b, bones) : null;
        }
        else if (blade > 0)
        {
            if (Rig?.Bindings.FirstOrDefault(b => b.Number == blade) is not { } binding) return null;
            tag = Md3 != null ? Md3.Tag(sample, binding.Tag) : VehiclePose.Bolt(binding.Bolt!, bones);
            offset = binding.Blade.Length * .75f;
        }
        else if (Held != null)
        {
            if (HeldMuzzle is not { } muzzle) return null;
            if (Held.Transform(Md3, sample, bones ?? InitialBones) is not { } hand) return null;
            if ((children == null ? muzzle.Transform : children.Muzzle) is not { } local) return null;
            var transform = local * hand;
            tag = new(muzzle.Name, transform.Translation, Vector3.TransformNormal(Vector3.UnitX, transform),
                Vector3.TransformNormal(Vector3.UnitY, transform), Vector3.TransformNormal(Vector3.UnitZ, transform));
        }
        else if (Md3 != null)
        {
            int index = FindMuzzle(Md3.Tags);
            tag = index < 0 ? null : Md3.Tag(sample, index);
        }
        else tag = FindMuzzle(Bolts, bones);
        if (tag is not { } anchor || !(Scale > 0)) return null;
        bool bolt = anchor.Name.StartsWith('*');
        Vector3 DisplayAxis(Vector3 v) => Md3 == null ? Display(v) : EffectScene.Display(v);
        var forward = Vector3.Normalize(DisplayAxis(bolt ? -anchor.AxisY : anchor.AxisX));
        var across = DisplayAxis(bolt ? anchor.AxisX : anchor.AxisY);
        var depth = Vector3.Normalize(Vector3.Cross(across, forward));
        if (!float.IsFinite(depth.LengthSquared())) return null;
        across = Vector3.Cross(forward, depth);
        var origin = (DisplayAxis(anchor.Origin - Center) + forward * offset) * Scale;
        return new(across.X, across.Y, across.Z, 0, forward.X, forward.Y, forward.Z, 0,
            depth.X, depth.Y, depth.Z, 0, origin.X, origin.Y, origin.Z, 1);
    }
}

internal sealed record ModelEffects(int Blade, EffectScene? Burst, EffectScene? Trail,
    EffectScene? Mounted = null, string? Mount = null, bool Follow = false, bool Continuous = false)
{
    internal TimeSpan Duration => Continuous ? EffectSimulator.MaxDuration : TimeSpan.FromTicks(Math.Max(
        Mounted?.Duration.Ticks ?? 0, Math.Max(Burst?.Duration.Ticks ?? 0, Trail?.Duration.Ticks ?? 0)))
        + TimeSpan.FromMilliseconds(300);
    internal bool Incomplete => Burst?.IsIncomplete == true || Trail?.IsIncomplete == true || Mounted?.IsIncomplete == true;
    internal Matrix4x4 Projectile(Matrix4x4 muzzle, TimeSpan time)
    {
        float progress = (float)(time.TotalMilliseconds / Math.Max(1, Trail!.Duration.TotalMilliseconds));
        return Matrix4x4.CreateTranslation(0, 2.5f * progress, 0) * muzzle;
    }
}
