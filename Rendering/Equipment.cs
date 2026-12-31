using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using JediEdit.Models.Preview;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

public sealed record Attachment(int Id, int Parent, string Target, string Path)
{
    public string Skin { get; init; } = SkinResolver.Automatic;
    public string Clip { get; init; } = "";
    public int Frame { get; init; }
    public bool Playing { get; init; }
    public ImmutableArray<SaberBlade> Blades { get; init; } = [];
    public bool Ignited { get; init; } = true;
    public bool FloorContacts { get; init; } = true;
    public string ContactEffect { get; init; } = "saber/saber_cut.efx";
    public float Length { get; init; } = 1;
    public Vector3? Colour { get; init; }
    public string Label => $"#{Id} · {Path} on {(Parent == 0 ? "body" : $"#{Parent}")} / {Target}";
}

internal sealed record Equipment(int Id, Equipment? Parent, GlmSurface? Bolt, int TagIndex, int Bone,
    Matrix4x4 Local, Attachment Spec, ModelPreviewScene Child, string Anchor, ImmutableArray<Md3Tag> Sockets, int First, int Count)
{
    internal Matrix4x4? Transform(Md3Animation? md3, Md3Sample sample, Matrix4x4[]? bones)
    {
        if (Parent != null) return Local * Parent.Transform(md3, sample, bones);
        if (Bolt != null) return VehiclePose.Bolt(Bolt, bones)?.Transform;
        if (Bone >= 0) return bones == null ? Local : Local * bones[Bone];
        return md3?.Tag(sample, TagIndex).Transform;
    }

    internal void Write(Md3Animation? md3, Md3Sample sample, Matrix4x4[]? bones,
        Vector3 center, float scale, Span<PreviewVertex> vertices)
    {
        WriteChild(Child.Vertices.Span, Transform(md3, sample, bones), md3 == null, center, scale, vertices);
    }

    internal void WriteChild(ReadOnlySpan<PreviewVertex> child, Matrix4x4? mount, bool glm,
        Vector3 center, float scale, Span<PreviewVertex> vertices)
    {
        var output = vertices.Slice(First, Count);
        if (mount is not { } transform) { output.Clear(); return; }
        transform.Translation -= center;
        if (glm) transform *= Matrix4x4.CreateRotationZ(MathF.PI / 2);
        // Undo the child's display axes and camera fit before mounting it in game units.
        Vector3 Game(Vector3 v) => Child.Md3 != null ? new(v.X, -v.Z, v.Y) : new(-v.Z, -v.X, v.Y);
        for (int i = 0; i < Count; i++)
        {
            var v = child[i];
            var position = Vector3.Transform(Game(v.Position) / Child.Scale + Child.Center, transform) * scale;
            var normal = Vector3.TransformNormal(Game(v.Normal), transform);
            var lit = ModelPreviewScene.LitVertex(position, normal, v.UV, out _);
            output[i] = i < Child.BladeRange.First ? lit : lit with { Color = v.Color, Alpha = v.Alpha };
        }
    }
}

public sealed partial record ModelPreviewScene
{
    private ImmutableArray<GlmSurface> Bolts { get; init; } = [];
    internal Vector3 Center { get; init; }
    internal float Scale { get; init; }
    private Equipment? Held { get; init; }
    internal Md3Tag? HeldMuzzle { get; private init; }

    internal ImmutableArray<Equipment> Items { get; private init; } = [];

    internal ModelPreviewScene Attach(AssetResolver assets, string path, bool left, CancellationToken token) =>
        Attach(assets, new Attachment(-1, 0, left ? "Left hand" : "Right hand", path), token);

    internal ModelPreviewScene Attach(AssetResolver assets, Attachment spec, CancellationToken token)
    {
        string path = spec.Path;
        if (spec.Id == 0 || spec.Parent == spec.Id || Items.Any(i => i.Id == spec.Id))
            throw new InvalidDataException("Invalid or cyclic attachment.");
        var parent = Items.FirstOrDefault(i => i.Id == spec.Parent);
        if (parent == null && spec.Parent != 0) throw new InvalidDataException("Missing attachment parent.");
        int depth = 1;
        for (var p = parent; p != null; p = p.Parent) depth++;
        if (depth > 8 || Items.Length >= 32) throw new InvalidDataException("Attachment limit · 8 levels or 32 items.");
        string[] names = spec.Target.ToLowerInvariant() switch
        {
            "left hand" => ["*l_hand", "tag_weapon_left", "tag_weapon_l", "tag_lhand", "tag_hand_l", "tag_weapon2", "l_hand"],
            "right hand" => ["*r_hand", "tag_weapon", "tag_weapon_right", "tag_weapon_r", "tag_rhand", "tag_hand_r", "r_hand"],
            "hips" => ["*hips", "tag_hips", "pelvis", "hips"],
            "back" => ["*back", "tag_back", "thoracic", "back"],
            "torso" => ["*torso", "tag_torso", "upper_lumbar", "torso"],
            _ => [spec.Target]
        };
        GlmSurface? bolt = null;
        int index = -1, bone = -1;
        Matrix4x4 local = default;
        string? anchor = null;
        foreach (var name in names)
        {
            bool Match(string value) => value.Equals(name, StringComparison.OrdinalIgnoreCase);
            if (parent != null)
            {
                var tag = parent.Sockets.FirstOrDefault(t => Match(t.Name));
                if (tag.Name == null) continue;
                local = tag.Transform;
            }
            else if (Md3 != null)
            {
                index = Enumerable.Range(0, Markers.Length).FirstOrDefault(i => Match(Markers[i].Name), -1);
                if (index < 0) continue;
                local = Md3.Tag(default, index).Transform;
            }
            else if (GlmMesh?.Surfaces.FirstOrDefault(b => b.IsBolt && Match(b.Name)) is { } target)
            {
                bolt = target;
                local = VehiclePose.Bolt(bolt, InitialBones)?.Transform ?? default;
            }
            else if (Skeleton != null)
            {
                bone = Enumerable.Range(0, Skeleton.Bones.Length).FirstOrDefault(i => Match(Skeleton.Bones[i].Name), -1);
                if (bone < 0) continue;
                local = Skeleton.Bones[bone].BindPose;
            }
            else continue;
            anchor = name;
            break;
        }
        if (anchor == null || !(local.GetDeterminant() > 1e-6f))
            throw new InvalidDataException($"Missing or invalid {spec.Target.ToLowerInvariant()} tag, bolt or bone.");

        var sockets = ImmutableArray.CreateBuilder<Md3Tag>();
        var bytes = assets.ReadBytes(path, cancellation: token);
        var skin = SkinResolver.Load(assets, path, spec.Skin, token);
        ImmutableArray<SaberBlade> blades = spec.Ignited
            ? [.. spec.Blades.Select(b => b with { Length = b.Length * spec.Length, Color = spec.Colour ?? b.Color })] : [];
        ModelPreviewScene child;
        Md3Tag? muzzle;
        if (path.EndsWith(".glm", StringComparison.OrdinalIgnoreCase))
        {
            var model = ModelValidation.ReadMesh(path, bytes, 0, token, strict: false);
            GlaAnimation? rig = null;
            foreach (var surface in model.Surfaces)
                if (surface.IsBolt && VehiclePose.Bolt(surface, null) is { } socket) sockets.Add(socket);
            if (assets.Resolve(model.GlaPath) != null)
            {
                rig = ModelValidation.ReadAnimation(model, assets, token);
                foreach (var joint in rig.Bones)
                {
                    var bind = joint.BindPose;
                    sockets.Add(new(joint.Name, bind.Translation, Vector3.TransformNormal(Vector3.UnitX, bind),
                        Vector3.TransformNormal(Vector3.UnitY, bind), Vector3.TransformNormal(Vector3.UnitZ, bind)));
                }
            }
            child = Create(model, token, skin, rig, blades: blades);
            muzzle = FindMuzzle(model.Surfaces, child.InitialBones);
            if (rig != null) child = child with { Clips = AnimationClip.Load(assets, model.GlaPath, rig.FrameCount, token) };
        }
        else
        {
            var model = Md3Reader.Read(bytes, token);
            child = Create(model, token, skin, blades);
            sockets.AddRange(model.Frames[0].Tags);
            int flash = FindMuzzle(model.Frames[0].Tags);
            muzzle = flash < 0 ? null : model.Frames[0].Tags[flash];
        }
        if (child.Surfaces.IsEmpty) throw new InvalidDataException("No drawable equipment surfaces.");
        int count = checked(Vertices.Length + child.Vertices.Length);
        if (count > 3 * 524288) throw new InvalidDataException("Combined model exceeds the preview triangle budget.");
        var ranges = Surfaces.ToBuilder();
        foreach (var part in child.Surfaces)
            ranges.Add(part with { First = Vertices.Length + part.First, Owner = spec.Id, Index = -1 });
        var item = new Equipment(spec.Id, parent, bolt, index, bone, local, spec, child, anchor,
            sockets.ToImmutable(), Vertices.Length, child.Vertices.Length);
        var vertices = new PreviewVertex[count];
        Vertices.Span.CopyTo(vertices);
        item.Write(Md3, default, InitialBones, Center, Scale, vertices);
        var items = Items.Add(item);
        return this with
        {
            Vertices = vertices,
            Items = items,
            Held = Held ?? item,
            HeldMuzzle = Held == null ? muzzle : HeldMuzzle,
            Surfaces = ranges.ToImmutable(),
            Summary = $"{Summary} · {path} on {anchor}",
            Warnings = string.Join(Environment.NewLine, Warnings, child.Warnings).Trim(),
            Glm = Glm == null ? null : Glm with { Attachments = items },
            Md3 = Md3?.Attach(items)
        };
    }
}
