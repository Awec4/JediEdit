using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using JediEdit.Rendering;

namespace JediEdit.Services.Preview;

internal sealed record GlbExport(byte[] Bytes, string[] Notes)
{
    // Authoring convention: one game unit is one inch. Rotate Z-up to Y-up without reflecting a limb.
    internal const float Metres = .0254f;
    internal static Vector3 Convert(Vector3 p) => new Vector3(p.X, p.Z, -p.Y) * Metres;
    internal static Matrix4x4 Convert(Matrix4x4 m)
    {
        var axes = new Matrix4x4(1,0,0,0, 0,0,-1,0, 0,1,0,0, 0,0,0,1);
        var result = Matrix4x4.Transpose(axes) * m * axes;
        result.Translation *= Metres;
        return result;
    }
    private static float[] Values(Matrix4x4 m) =>
        [m.M11,m.M12,m.M13,m.M14,m.M21,m.M22,m.M23,m.M24,m.M31,m.M32,m.M33,m.M34,m.M41,m.M42,m.M43,m.M44];
    private static float[] Values(Vector3 v) => [v.X, v.Y, v.Z];

    internal static GlbExport Create(ModelPreviewScene scene, CancellationToken token = default)
    {
        if (scene.GlmMesh is not { } mesh || scene.Skeleton is not { } rig || scene.IsVehicle)
            throw new InvalidDataException("Choose a skinned character GLM with a valid GLA.");
        using var data = new MemoryStream();
        using var bin = new BinaryWriter(data);
        var views = new List<object>();
        var accessors = new List<object>();
        var nodes = new List<object>();
        var primitives = new List<object>();
        var images = new List<object>();
        var materials = new List<object>();
        var textures = new List<object>();
        var names = new Dictionary<TextureImage, int>(ReferenceEqualityComparer.Instance);
        var notes = new List<string> { "Bind pose only. Animation clips are omitted." };
        int vertices = 0, triangles = 0;
        if (scene.Warnings.Length != 0) notes.Add(scene.Warnings);
        if (!scene.Items.IsEmpty) notes.Add("Omitted attached equipment and effects.");
        int View(Action write)
        {
            while (data.Length % 4 != 0) bin.Write((byte)0);
            long start = data.Length;
            write();
            views.Add(new { buffer = 0, byteOffset = start, byteLength = data.Length - start });
            if (data.Length > 256L * 1024 * 1024) throw new InvalidDataException("GLB exceeds the 256 MiB export limit.");
            return views.Count - 1;
        }
        int ArrayView(int count, string type, int componentType, Action<int> write, float[]? min = null, float[]? max = null)
        {
            int view = View(() =>
            {
                for (int i = 0; i < count; i++)
                {
                    if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                    write(i);
                }
            });
            accessors.Add(new { bufferView = view, componentType, count, type, min, max });
            return accessors.Count - 1;
        }
        void Write(Vector3 v) { bin.Write(v.X); bin.Write(v.Y); bin.Write(v.Z); }
        var joints = rig.Bones;
        var descendants = Enumerable.Range(0, joints.Length).ToLookup(i => joints[i].Parent);
        for (int i = 0; i < joints.Length; i++)
        {
            var joint = joints[i];
            if (!GlbInspection.ValidBind(joint.BindPose))
                throw new InvalidDataException($"Cannot export joint {i} ({joint.Name}). Invalid bind matrix.");
            if (!GlbInspection.ValidBind(joint.InverseBindPose))
                throw new InvalidDataException($"Cannot export joint {i} ({joint.Name}). Invalid inverse bind matrix.");
            var local = joint.Parent < 0 ? joint.BindPose : joint.BindPose * joints[joint.Parent].InverseBindPose;
            nodes.Add(new { name = joint.Name, matrix = Values(Convert(local)), children = descendants.Contains(i) ? descendants[i].ToArray() : null });
        }
        nodes.Add(new { name = mesh.Name, mesh = 0, skin = 0 });
        int inverseBindMatrices = ArrayView(joints.Length, "MAT4", 5126, i =>
        {
            foreach (float x in Values(Convert(joints[i].InverseBindPose))) bin.Write(x);
        });
        var visible = scene.Surfaces.Where(s => s.Owner == 0 && s.Index >= 0 && s.Count > 0).ToDictionary(s => s.Index);
        for (int index = 0; index < mesh.Surfaces.Length; index++)
        {
            var part = mesh.Surfaces[index];
            if (!visible.TryGetValue(index, out var range))
            {
                notes.Add($"Omitted {part.Name} · {(part.IsBolt ? "attachment point" : "hidden or empty")}");
                continue;
            }
            int count = part.Vertices.Length;
            vertices += count;
            triangles += part.Indices.Length / 3;
            var lo = new Vector3(float.PositiveInfinity);
            var hi = new Vector3(float.NegativeInfinity);
            foreach (var vertex in part.Vertices)
            {
                var p = Convert(vertex.Position);
                lo = Vector3.Min(lo, p);
                hi = Vector3.Max(hi, p);
            }
            int positions = ArrayView(count, "VEC3", 5126, i => Write(Convert(part.Vertices[i].Position)), Values(lo), Values(hi));
            int normals = ArrayView(count, "VEC3", 5126, i =>
            {
                var n = Convert(part.Vertices[i].Normal);
                Write(n.LengthSquared() > 0 ? Vector3.Normalize(n) : Vector3.UnitY);
            });
            int uv = ArrayView(count, "VEC2", 5126, i => { bin.Write(part.TextureCoordinates[i].X); bin.Write(part.TextureCoordinates[i].Y); });
            int bones = ArrayView(count, "VEC4", 5123, i =>
            {
                var weights = part.Weights[i];
                for (int j = 0; j < 4; j++) bin.Write(checked((ushort)(j < weights.Length ? weights[j].BoneIndex : 0)));
            });
            int influence = ArrayView(count, "VEC4", 5126, i =>
            {
                var weights = part.Weights[i];
                for (int j = 0; j < 4; j++) bin.Write(j < weights.Length ? weights[j].Weight : 0f);
            });
            int indices = ArrayView(part.Indices.Length, "SCALAR", 5125, i =>
                bin.Write(part.Indices[i % 3 == 0 ? i : i % 3 == 1 ? i + 1 : i - 1]));
            int? image = null;
            if (scene.Atlas(range.First, default) is { Missing: false } atlas && !atlas.Path.StartsWith('$'))
            {
                if (!names.TryGetValue(atlas.Image, out int id))
                {
                    var png = GameImageDecoder.EncodePng(atlas.Image.Width, atlas.Image.Height, atlas.Image.Rgba.ToArray());
                    int view = View(() => bin.Write(png));
                    id = images.Count;
                    names.Add(atlas.Image, id);
                    images.Add(new { bufferView = view, mimeType = "image/png" });
                    textures.Add(new { source = id });
                }
                image = id;
            }
            else notes.Add($"{part.Name} · no resolved base image");
            foreach (var batch in scene.Batches.Span)
                if (batch.First == range.First)
                {
                    foreach (var pass in batch.Material.Passes.Span)
                        if (batch.Material.Passes.Length > 1 || pass.Definition.Animation != null || pass.Definition.Glow ||
                            pass.Definition.Lighting != null || !pass.Definition.Modifiers.IsEmpty || pass.Definition.Blend != BlendMode.Opaque)
                            notes.Add($"{part.Name} · stage {pass.Definition.Stage} reduced to base image only");
                }
            int material = materials.Count;
            materials.Add(new { name = range.Shader, pbrMetallicRoughness = new
                { metallicFactor = 0, baseColorTexture = image.HasValue ? new { index = image.Value } : null } });
            primitives.Add(new { attributes = new { POSITION = positions, NORMAL = normals, TEXCOORD_0 = uv, JOINTS_0 = bones, WEIGHTS_0 = influence },
                indices, material, extras = new { surface = part.Name, index } });
        }
        if (primitives.Count == 0) throw new InvalidDataException("No visible body triangles.");
        var json = JsonSerializer.SerializeToUtf8Bytes(new
        {
            asset = new { version = "2.0", generator = "JediEdit" }, scene = 0,
            scenes = new[] { new { nodes = new[] { 0, joints.Length } } }, nodes,
            meshes = new[] { new { primitives } }, skins = new[] { new { joints = Enumerable.Range(0, joints.Length), inverseBindMatrices, skeleton = 0 } },
            materials, textures = textures.Count == 0 ? null : textures, images = images.Count == 0 ? null : images,
            buffers = new[] { new { byteLength = data.Length } }, bufferViews = views, accessors
        }, new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull });
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        static int Align(long size) => checked((int)((size + 3) & ~3L));
        writer.Write(0x46546C67); writer.Write(2); writer.Write(28 + Align(json.Length) + Align(data.Length));
        writer.Write(Align(json.Length)); writer.Write(0x4E4F534A); writer.Write(json);
        while (output.Length % 4 != 0) writer.Write((byte)32);
        writer.Write(Align(data.Length)); writer.Write(0x004E4942); data.WriteTo(output);
        while (output.Length % 4 != 0) writer.Write((byte)0);
        if (joints.Length > GlbInspection.MaxJoints)
            notes.Add($"Inspect GLB supports at most {GlbInspection.MaxJoints} joints. This export has {joints.Length}.");
        if (vertices > GlbInspection.MaxVertices || triangles > GlbInspection.MaxTriangles ||
            output.Length > GlbInspection.MaxBytes || primitives.Count > GlbInspection.MaxParts ||
            names.Keys.Any(i => i.Width > 4096 || i.Height > 4096) ||
            names.Keys.Sum(i => (long)i.Width * i.Height) > GlbInspection.MaxPixels)
            notes.Add("This file exceeds the size, geometry or image limits of Inspect GLB.");
        return new(output.ToArray(), [.. notes.Distinct()]);
    }
}
