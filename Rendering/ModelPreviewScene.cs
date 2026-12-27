using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using JediEdit.Models.Preview;
using JediEdit.Services;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

public sealed record VehicleMarker(string Name, Vector3 Origin, Vector3? FiringDirection, Vector3? TagDirection = null);
public sealed record RegionSurfaces(DamageRegion Region, string Names);
public readonly record struct ModelSurface(string Name, string Shader, int First, int Count);
/// <param name="Start">The time at which animations of the material begin.</param>
public readonly record struct MaterialBatch(int First, int Count, PreparedMaterial Material, TimeSpan Start = default);

public sealed partial record ModelPreviewScene(ReadOnlyMemory<PreviewVertex> Vertices, string Summary, string Warnings)
{
    public ReadOnlyMemory<PreviewVertex> DamageVertices { get; private init; }
    public ImmutableArray<VehicleMarker> Markers { get; private init; } = [];
    public ImmutableArray<RegionSurfaces> Regions { get; private init; } = [];
    internal string? ModelPath { get; init; }
    public string? Selection { get; private init; }
    public int FrameCount { get; private init; }
    public ImmutableArray<AnimationClip> Clips { get; init; } = [];
    public Md3Animation? Md3 { get; private init; }
    public GlmAnimation? Glm { get; private init; }
    public bool CanPlay => (Md3 != null || Glm != null) && FrameCount > 1;
    public bool HasMd3Tags => Md3 != null && !Markers.IsEmpty;
    public bool IsVehicle => !Regions.IsEmpty;
    public ImmutableArray<ModelSurface> Surfaces { get; private init; } = [];
    public ReadOnlyMemory<MaterialBatch> Batches { get; init; }
    public TimeSpan MaterialDuration { get; init; }
    public bool IsLit
    {
        get
        {
            foreach (var batch in Batches.Span)
                if (batch.Material.IsLit) return true;
            return false;
        }
    }
    internal (int First, int Count) BladeRange { get; private init; }
    public bool HasAnimation => MaterialDuration > TimeSpan.Zero;

    private readonly record struct Mesh(ImmutableArray<int> Indices, ImmutableArray<MeshVertex> Vertices,
        ImmutableArray<Vector2> TextureCoordinates, string Name, string Shader, Md3Surface? Source = null, GlmSurface? Glm = null);

    internal static ModelPreviewScene ShaderGeometry(AssetResolver assets, string path, CancellationToken token)
    {
        var bytes = assets.ReadBytes(path, cancellation: token);
        var skin = SkinResolver.Load(assets, path, SkinResolver.Automatic, token);
        return path.EndsWith(".glm", StringComparison.OrdinalIgnoreCase)
            ? Create(GlmReader.Read(bytes, token), token, skin)
            : Create(Md3Reader.Read(bytes, token), token, skin);
    }

    public static ModelPreviewScene Create(Md3Model model, CancellationToken cancellation = default, SkinResolver? skin = null,
        ImmutableArray<SaberBlade> blades = default) =>
        Build(model.Surfaces.Select(s => new Mesh(s.Indices, s.Frames[0], s.TextureCoordinates,
                s.Name, s.Shaders.FirstOrDefault().Name ?? "", s)).ToArray(),
            $"Tags {model.Frames[0].Tags.Length} · Frames {model.Frames.Length}",
            string.Join(Environment.NewLine, model.CompatibilityWarnings), cancellation, skin: skin, md3: model, blades: blades);

    public static ModelPreviewScene Create(GlmModel model, CancellationToken cancellation = default,
        SkinResolver? skin = null, GlaAnimation? gla = null, string? warning = null,
        ImmutableArray<SaberBlade> blades = default)
    {
        if (gla != null && gla.Bones.Length != model.BoneCount)
            throw new InvalidDataException("GLA bone count mismatch.");
        var bones = gla?.SkinMatrices(0);
        string pose = gla == null ? "Bind pose" : $"GLA · Frames {gla.FrameCount}";
        var warnings = warning == null ? model.Warnings : model.Warnings.Add(warning);
        var bolts = model.Surfaces.Where(s => s.IsBolt).ToImmutableArray();
        return Build(model.Surfaces.Where(s => s.VisibleByDefault)
                .Select(s => new Mesh(s.Indices, Skin(s, bones, cancellation), s.TextureCoordinates,
                    s.SkinName, s.Shader, Glm: s)).ToArray(),
            $"{pose} · LOD 0 · Bones {model.BoneCount} · Bolts {bolts.Length} · {model.GlaPath}",
            string.Join(Environment.NewLine, warnings), cancellation, ghoul2: true, skin: skin, gla: gla,
            blades: blades, bolts: bolts, bones: bones) with
        {
            Bolts = bolts
        };
    }

    private static ImmutableArray<MeshVertex> Skin(GlmSurface surface, Matrix4x4[]? bones, CancellationToken token)
    {
        if (bones == null) return surface.Vertices;
        var vertices = ImmutableArray.CreateBuilder<MeshVertex>(surface.Vertices.Length);
        for (int i = 0; i < surface.Vertices.Length; i++)
        {
            if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
            vertices.Add(SkeletalPose.Skin(surface, i, bones));
        }
        return vertices.MoveToImmutable();
    }

    internal static ModelPreviewScene CreateVehicle(GlmModel model, VehiclePose pose, CancellationToken cancellation,
        int highlight = -1, SkinResolver? skin = null)
    {
        var surfaces = model.Surfaces.Where(s => s.VisibleByDefault).ToArray();
        if (surfaces.Sum(s => (long)s.Indices.Length) > 3 * 524288)
            throw new InvalidDataException("Vehicle exceeds the preview triangle budget.");
        string? selected = highlight >= 0 ? model.Surfaces[highlight].Name : null;
        var meshes = surfaces.Select(s => new Mesh(s.Indices, Skin(s, pose.Bones, cancellation),
            s.TextureCoordinates, s.Name, s.Shader)).ToArray();

        var markers = ImmutableArray.CreateBuilder<VehicleMarker>();
        var tags = VehicleTags.From(model, pose.Bones);
        var muzzles = Enumerable.Range(1, 12).Select(tags.Muzzle).Where(t => t != null)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var surface in model.Surfaces.Where(s => s.IsBolt && s.Vertices.Length >= 3))
        {
            // MDX_TAG_ORIGIN is vertex 2. Direction uses the same basis as WP_CalcVehMuzzle.
            var origin = VehiclePose.Position(surface, 2, pose.Bones);
            markers.Add(new(surface.Name, origin, muzzles.Contains(surface.Name) ? tags.Direction(surface.Name) : null, tags.Direction(surface.Name)));
        }
        var warnings = pose.Warning == null ? model.Warnings : model.Warnings.Add(pose.Warning);
        return Build(meshes, $"{pose.Label} / {markers.Count} tags", string.Join(Environment.NewLine, warnings),
            cancellation, true, markers.ToImmutable(), selected, skin) with { FrameCount = pose.FrameCount, Selection = selected };
    }

    private static Vector3 Display(Vector3 v) => new(-v.Y, v.Z, -v.X);

    internal static Vector3 Tint(DamageRegion region) => region switch
    {
        DamageRegion.Front => new(1f, .72f, .22f),
        DamageRegion.Back => new(.73f, .52f, 1f),
        DamageRegion.Left => new(.24f, .87f, .75f),
        DamageRegion.Right => new(1f, .4f, .45f),
        _ => new(.55f, .61f, .69f)
    };

    private static ModelPreviewScene Build(Mesh[] meshes, string details, string warnings,
        CancellationToken cancellation, bool ghoul2 = false, ImmutableArray<VehicleMarker> markers = default,
        string? selected = null, SkinResolver? skin = null, Md3Model? md3 = null, GlaAnimation? gla = null,
        ImmutableArray<SaberBlade> blades = default, ImmutableArray<GlmSurface> bolts = default, Matrix4x4[]? bones = null)
    {
        if (skin != null)
        {
            meshes = meshes.Select(m => m with { Shader = skin.Resolve(m.Name, m.Shader, !ghoul2) })
                .Where(m => !SkinResolver.IsHidden(m.Shader)).ToArray();
            if (skin.Path != null) details += $" · Skin {skin.Path}";
            if (skin.Warning != null) warnings = (warnings + Environment.NewLine + skin.Warning).Trim();
        }
        var ranges = ImmutableArray.CreateBuilder<ModelSurface>();
        var rig = blades.IsDefaultOrEmpty ? null : BladeRig.Resolve(blades, md3, bolts, bones, ref warnings);
        int bodyCount = meshes.Sum(s => s.Indices.Length);
        int count = bodyCount + (rig?.Count ?? 0);
        if (rig != null) details += $" · Blades {rig.Bindings.Length}/{blades.Length}";
        // Bound both the expanded triangle list and the backend's clip-space buffer.
        if (count > 3 * 524288)
            throw new InvalidDataException("Model exceeds the preview budget of 524288 triangles.");

        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        foreach (var surface in meshes)
        {
            cancellation.ThrowIfCancellationRequested();
            if (surface.Source is { Frames.Length: > 1 } source)
            {
                // Fit the entire clip once. Repeated triangle indices need only one visit per pose.
                var indices = surface.Indices.Distinct().ToArray();
                foreach (var pose in source.Frames)
                {
                    cancellation.ThrowIfCancellationRequested();
                    foreach (int index in indices) Include(pose[index].Position);
                }
            }
            else foreach (int index in surface.Indices) Include(surface.Vertices[index].Position);
        }

        void Include(Vector3 position)
        {
            min = Vector3.Min(min, position);
            max = Vector3.Max(max, position);
        }

        if (count == 0 && md3 != null)
            foreach (var frame in md3.Frames)
                foreach (var tag in frame.Tags) Include(tag.Origin);
        rig?.Fit(md3, bones, Include);
        var center = float.IsFinite(min.X) ? (min + max) * 0.5f : Vector3.Zero;
        float scale = 3f / Math.Max(Vector3.Distance(min, max), 0.001f);
        var animation = md3 == null ? null : new Md3Animation(md3.Frames,
            meshes.Select(m => m.Source!).ToImmutableArray(), center, scale) { Blades = rig };
        var vertices = new PreviewVertex[count];
        var damage = markers.IsDefault ? Array.Empty<PreviewVertex>() : new PreviewVertex[count];
        var sceneMarkers = animation?.Markers(default) ?? ImmutableArray<VehicleMarker>.Empty;
        if (count > 0)
        {
            if (!markers.IsDefault)
                sceneMarkers = markers.Select(m => new VehicleMarker(m.Name, Display((m.Origin - center) * scale),
                    m.FiringDirection is { } d ? Display(d) : null, m.TagDirection is { } axis ? Display(axis) : null)).ToImmutableArray();
            int cursor = 0;
            foreach (var surface in meshes)
            {
                var pose = surface.Vertices;
                var tint = selected == surface.Name ? Vector3.One : Tint(VehiclePose.Region(surface.Name));
                if (!surface.Indices.IsEmpty)
                    ranges.Add(new(surface.Name, surface.Shader, cursor, surface.Indices.Length));
                foreach (int index in surface.Indices)
                {
                    if ((cursor & 4095) == 0) cancellation.ThrowIfCancellationRequested();
                    var vertex = pose[index];
                    var p = (vertex.Position - center) * scale;
                    var normal = vertex.Normal;
                    // Ghoul2's root matrix rotates the authored mesh 90 degrees about Z.
                    if (ghoul2)
                    {
                        p = new(-p.Y, p.X, p.Z);
                        normal = new(-normal.Y, normal.X, normal.Z);
                    }
                    vertices[cursor] = LitVertex(p, normal, surface.TextureCoordinates[index], out float diffuse);
                    if (damage.Length != 0)
                        damage[cursor] = vertices[cursor] with { Color = tint * (0.55f + 0.45f * diffuse) };
                    cursor++;
                }
            }
        }

        rig?.Write(animation, default, bones, center, scale, vertices.AsSpan(bodyCount));
        string geometry = count == 0 ? "No drawable triangles" :
            $"Surfaces {meshes.Length} · Vertices {meshes.Sum(s => s.Vertices.Length)} · Triangles {count / 3}";
        return new(vertices, $"{geometry} · {details}", warnings)
        {
            BladeRange = (bodyCount, rig?.Count ?? 0),
            Rig = rig,
            InitialBones = bones,
            Center = center,
            Scale = scale,
            DamageVertices = damage,
            Md3 = animation,
            Glm = gla == null ? null : new(gla, meshes.Select(m => m.Glm!).ToImmutableArray(), center, scale) { Blades = rig },
            FrameCount = md3?.Frames.Length ?? gla?.FrameCount ?? 0,
            Surfaces = ranges.ToImmutable(),
            Markers = sceneMarkers,
            Regions = markers.IsDefault ? [] : Enum.GetValues<DamageRegion>().Select(region =>
                new RegionSurfaces(region, string.Join(", ", meshes.Where(m => VehiclePose.Region(m.Name) == region)
                    .Select(m => m.Name)))).ToImmutableArray()
        };
    }

    private static readonly Vector3 Light = Vector3.Normalize(new Vector3(-1, -2, 3));

    internal static PreviewVertex LitVertex(Vector3 p, Vector3 normal, Vector2 uv, out float diffuse)
    {
        diffuse = Math.Max(0, Vector3.Dot(Light, normal));
        var color = new Vector3(0.83f, 0.9f, 1f) * (0.32f + 0.68f * diffuse);
        return new(new(p.X, p.Z, -p.Y), color, uv, 1, new(normal.X, normal.Z, -normal.Y));
    }
}
