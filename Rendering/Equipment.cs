using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using JediEdit.Models.Preview;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

internal sealed record Equipment(GlmSurface? Bolt, int TagIndex, Vector3 Center, float Scale,
    ImmutableArray<Equipment.Part> Parts)
{
    internal sealed record Part(string Name, string Shader, ImmutableArray<MeshVertex> Vertices,
        ImmutableArray<Vector2> UV, ImmutableArray<int> Indices);

    internal void Write(Md3Tag? anchor, Span<PreviewVertex> output)
    {
        if (anchor == null)
        {
            // A collapsed bolt in a later pose must not leave the previous pose's weapon behind.
            output.Clear();
            return;
        }
        var transform = anchor.Value.Transform;
        transform.Translation -= Center;
        if (Bolt != null)
            transform *= Matrix4x4.CreateRotationZ(MathF.PI / 2);
        int cursor = 0;
        foreach (var part in Parts)
            foreach (int index in part.Indices)
            {
                var vertex = part.Vertices[index];
                var position = Vector3.Transform(vertex.Position, transform) * Scale;
                var normal = Vector3.TransformNormal(vertex.Normal, transform);
                output[cursor++] = ModelPreviewScene.LitVertex(position, normal, part.UV[index], out _);
            }
    }
}

public sealed partial record ModelPreviewScene
{
    private ImmutableArray<GlmSurface> Bolts { get; init; } = [];
    private Vector3 Center { get; init; }
    private float Scale { get; init; }
    private Equipment? Held { get; init; }
    private Md3Tag? HeldMuzzle { get; init; }

    internal ModelPreviewScene Attach(AssetResolver assets, string path, bool left, CancellationToken token)
    {
        string[] names = left
            ? ["*l_hand", "tag_weapon_left", "tag_weapon_l", "tag_lhand", "tag_hand_l", "tag_weapon2"]
            : ["*r_hand", "tag_weapon", "tag_weapon_right", "tag_weapon_r", "tag_rhand", "tag_hand_r"];
        string hand = left ? "left" : "right";
        GlmSurface? bolt = null;
        int index = -1;
        Md3Tag? anchor = null;
        foreach (var name in names)
        {
            if (Md3 != null)
            {
                index = Enumerable.Range(0, Markers.Length).FirstOrDefault(i =>
                    Markers[i].Name.Equals(name, StringComparison.OrdinalIgnoreCase), -1);
                if (index < 0) continue;
                anchor = Md3.Tag(default, index);
            }
            else
            {
                bolt = Bolts.FirstOrDefault(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (bolt == null) continue;
                anchor = VehiclePose.Bolt(bolt, Glm?.Skeleton.SkinMatrices(0));
            }
            break;
        }
        if (anchor == null || !(anchor.Value.Transform.GetDeterminant() > 1e-6f))
            throw new InvalidDataException($"Missing or invalid {hand} hand tag or bolt.");

        var bytes = assets.ReadBytes(path, cancellation: token);
        var skin = SkinResolver.Load(assets, path, SkinResolver.Automatic, token);
        ImmutableArray<Equipment.Part> parts;
        ImmutableArray<string> warnings;
        Md3Tag? muzzle;
        // Equipment is rigid. Preserve the authored grip origin and game units, without a second camera fit.
        if (path.EndsWith(".glm", StringComparison.OrdinalIgnoreCase))
        {
            var model = GlmReader.Read(bytes, token);
            warnings = model.Warnings;
            muzzle = FindMuzzle(model.Surfaces, null);
            parts = model.Surfaces.Where(s => s.VisibleByDefault).Select(s => new Equipment.Part(s.SkinName,
                skin.Resolve(s.SkinName, s.Shader, false), s.Vertices, s.TextureCoordinates, s.Indices))
                .Where(Drawable).ToImmutableArray();
        }
        else
        {
            var model = Md3Reader.Read(bytes, token);
            warnings = model.CompatibilityWarnings;
            int flash = FindMuzzle(model.Frames[0].Tags);
            muzzle = flash < 0 ? null : model.Frames[0].Tags[flash];
            parts = model.Surfaces.Select(s => new Equipment.Part(s.Name,
                skin.Resolve(s.Name, s.Shaders.FirstOrDefault().Name ?? "", true), s.Frames[0], s.TextureCoordinates, s.Indices))
                .Where(Drawable).ToImmutableArray();
        }
        static bool Drawable(Equipment.Part part) => !part.Indices.IsEmpty && !SkinResolver.IsHidden(part.Shader);
        if (parts.IsEmpty) throw new InvalidDataException("No drawable equipment surfaces.");
        int count = checked(Vertices.Length + parts.Sum(p => p.Indices.Length));
        if (count > 3 * 524288) throw new InvalidDataException("Combined model exceeds the preview triangle budget.");
        var ranges = Surfaces.ToBuilder();
        int first = Vertices.Length;
        foreach (var part in parts)
        {
            ranges.Add(new(part.Name, part.Shader, first, part.Indices.Length));
            first += part.Indices.Length;
        }
        var item = new Equipment(bolt, index, Center, Scale, parts);
        var vertices = new PreviewVertex[count];
        Vertices.Span.CopyTo(vertices);
        item.Write(anchor, vertices.AsSpan(Vertices.Length));
        if (skin.Warning != null) warnings = warnings.Add(skin.Warning);
        return this with
        {
            Vertices = vertices,
            Held = item,
            HeldMuzzle = muzzle,
            Surfaces = ranges.ToImmutable(),
            Summary = $"{Summary} · {path} on {anchor.Value.Name}",
            Warnings = string.Join(Environment.NewLine, warnings.Insert(0, Warnings)).Trim(),
            Glm = Glm == null ? null : Glm with { Attachment = item },
            Md3 = Md3?.Attach(item)
        };
    }
}
