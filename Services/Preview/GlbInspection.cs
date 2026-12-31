using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Threading;

namespace JediEdit.Services.Preview;

internal sealed record GlbJoint(string Name, int Parent, Matrix4x4 Global, Matrix4x4 InverseBind);
internal sealed record GlbVertex(Vector3 Position, Vector3 Normal, Vector2 UV, int[] Joints, Vector4 Weights)
{
    internal Vector3 Pose(GlbJoint[] skeleton)
    {
        var result = Vector3.Zero;
        for (int i = 0; i < 4; i++)
        {
            var joint = skeleton[Joints[i]];
            result += Vector3.Transform(Position, joint.InverseBind * joint.Global) * Weights[i];
        }
        return result;
    }
}

internal sealed record GlbMaterial(string Name, Vector4 Factor, TextureImage? Image);
internal sealed record GlbPart(int FirstVertex, int FirstIndex, int IndexCount, GlbMaterial Material);
internal sealed record GlbInspection(GlbVertex[] Vertices, int[] Indices, GlbJoint[] Joints,
    GlbPart[] Parts, string[] Omitted)
{
    internal const int MaxJoints = 256, MaxParts = 4096, MaxVertices = 100000, MaxTriangles = 524288;
    internal const int MaxPixels = 32 * 1024 * 1024;
    internal const int MaxBytes = 64 * 1024 * 1024;
    internal int Seams => Vertices.GroupBy(v => v.Position).Count(g => g.Select(v => v.UV).Distinct().Skip(1).Any());
    internal static Vector3 ZUp(Vector3 v) => new(v.X, -v.Z, v.Y);

    private readonly record struct View(int Offset, int Length, int Stride);
    private sealed record Accessor(byte[] Bytes, int Offset, int Stride, int Count, int Type, string Shape)
    {
        private int Address(int i, int field) => Offset + i * Stride + field * Size(Type);
        internal int Index(int i, int field = 0)
        {
            int p = Address(i, field);
            return Type switch
            {
                5121 => Bytes[p], 5123 => BinaryPrimitives.ReadUInt16LittleEndian(Bytes.AsSpan(p)),
                5125 => checked((int)BinaryPrimitives.ReadUInt32LittleEndian(Bytes.AsSpan(p))),
                _ => throw Invalid("Expected an unsigned integer.")
            };
        }
        internal float F(int i, int field)
        {
            float value = BinaryPrimitives.ReadSingleLittleEndian(Bytes.AsSpan(Address(i, field)));
            return float.IsFinite(value) ? value : throw Invalid("Non-finite accessor value.");
        }
        internal Vector3 V(int i) => new(F(i,0), F(i,1), F(i,2));
    }

    private static InvalidDataException Invalid(string reason) => new("Invalid or unsupported GLB. " + reason);
    private static void Require(bool valid, string reason) { if (!valid) throw Invalid(reason); }
    private static int Size(int type) => type switch
    {
        5120 or 5121 => 1, 5122 or 5123 => 2, 5125 or 5126 => 4, _ => throw Invalid("Component type.")
    };
    private static int Number(JsonElement json, string key, int fallback = 0) =>
        json.TryGetProperty(key, out var value) ? value.GetInt32() : fallback;
    private static string Text(JsonElement json, string key) =>
        json.TryGetProperty(key, out var value) ? value.GetString() ?? "" : "";
    private static JsonElement Only(JsonElement json, string key)
    {
        var array = json.GetProperty(key);
        Require(array.GetArrayLength() == 1, $"Expected one {key} entry.");
        return array[0];
    }
    private static float[] Values(JsonElement value, int count)
    {
        Require(value.GetArrayLength() == count, "Vector length.");
        var numbers = value.EnumerateArray().Select(v => v.GetSingle()).ToArray();
        Require(numbers.All(float.IsFinite), "Non-finite transform or colour.");
        return numbers;
    }
    private static Matrix4x4 Matrix(float[] f) => new(f[0],f[1],f[2],f[3], f[4],f[5],f[6],f[7],
        f[8],f[9],f[10],f[11], f[12],f[13],f[14],f[15]);

    internal static bool ValidBind(Matrix4x4 matrix) =>
        float.IsFinite(matrix.GetDeterminant()) && Matrix4x4.Invert(matrix, out _) &&
        matrix.M14 == 0 && matrix.M24 == 0 && matrix.M34 == 0 && matrix.M44 == 1;
    private static Matrix4x4 Transform(JsonElement node)
    {
        if (node.TryGetProperty("matrix", out var matrix))
        {
            Require(!node.TryGetProperty("rotation", out _) && !node.TryGetProperty("scale", out _) &&
                !node.TryGetProperty("translation", out _), "Mixed matrix and TRS.");
            return Matrix(Values(matrix, 16));
        }
        var scale = node.TryGetProperty("scale", out var s) ? new Vector3(Values(s, 3)) : Vector3.One;
        var position = node.TryGetProperty("translation", out var t) ? new Vector3(Values(t, 3)) : Vector3.Zero;
        var rotation = Quaternion.Identity;
        if (node.TryGetProperty("rotation", out var r))
        {
            var q = Values(r, 4);
            rotation = new(q[0],q[1],q[2],q[3]);
            Require(Math.Abs(rotation.LengthSquared() - 1) < .001f, "Invalid rotation.");
        }
        return Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position);
    }

    internal static GlbInspection Read(byte[] data, CancellationToken token = default)
    {
        try { return Parse(data, token); }
        catch (Exception ex) when (ex is JsonException or FormatException or KeyNotFoundException or InvalidOperationException
            or OverflowException or ArgumentException or IndexOutOfRangeException)
        {
            throw Invalid("Check the JSON fields, references and binary ranges. " + ex.Message);
        }
    }

    private static GlbInspection Parse(byte[] data, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        int Int(int at) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at));
        Require(data.Length is >= 28 and <= MaxBytes && Int(0) == 0x46546C67 && Int(4) == 2 && Int(8) == data.Length, "Header or size.");
        int jsonLength = Int(12);
        Require(jsonLength > 0 && jsonLength % 4 == 0 && jsonLength <= data.Length - 28 && Int(16) == 0x4E4F534A, "JSON chunk.");
        int start = 28 + jsonLength;
        int binLength = Int(start - 8);
        Require(Int(start - 4) == 0x004E4942 && binLength > 0 && binLength <= data.Length - start && binLength % 4 == 0, "BIN chunk.");
        var omitted = new List<string>();
        // Extra chunks are opaque. Check their framing without extending the embedded buffer.
        for (int at = start + binLength; at < data.Length;)
        {
            Require(data.Length - at >= 8, "Truncated chunk header.");
            int size = Int(at);
            Require(size >= 0 && size % 4 == 0 && size <= data.Length - at - 8 &&
                Int(at + 4) is not (0x004E4942 or 0x4E4F534A), "Invalid or repeated chunk.");
            if (at == start + binLength) omitted.Add("unknown GLB chunks");
            at += 8 + size;
        }
        using var document = JsonDocument.Parse(data.AsMemory(20, jsonLength));
        var root = document.RootElement;
        Require(Text(root.GetProperty("asset"), "version") == "2.0", "Expected glTF 2.0.");
        Require(!root.TryGetProperty("extensionsRequired", out var required) || required.GetArrayLength() == 0, "Required extensions.");
        var buffer = Only(root, "buffers");
        int length = Number(buffer, "byteLength");
        Require(length > 0 && binLength - length is >= 0 and <= 3 && !buffer.TryGetProperty("uri", out _), "Embedded buffer.");
        var items = root.GetProperty("bufferViews");
        Require(items.GetArrayLength() <= 8 * MaxParts, "Too many buffer views.");
        var views = items.EnumerateArray().Select(v =>
        {
            int at = Number(v, "byteOffset"), bytes = Number(v, "byteLength"), stride = Number(v, "byteStride");
            Require(!v.TryGetProperty("extensions", out _) && Number(v, "buffer", -1) == 0 &&
                at >= 0 && bytes > 0 && (long)at + bytes <= length &&
                (!v.TryGetProperty("byteStride", out _) || stride is >= 4 and <= 252 && stride % 4 == 0), "Buffer view range or compression.");
            return new View(start + at, bytes, stride);
        }).ToArray();
        var list = root.GetProperty("accessors");
        Require(list.GetArrayLength() <= 8 * MaxParts, "Too many accessors.");
        var accessors = list.EnumerateArray().Select(a =>
        {
            Require(!a.TryGetProperty("sparse", out _) && !a.TryGetProperty("extensions", out _) &&
                (!a.TryGetProperty("normalized", out var n) || !n.GetBoolean()), "Sparse, compressed or normalized data.");
            var view = views[Number(a, "bufferView", -1)];
            int offset = Number(a, "byteOffset"), count = Number(a, "count"), type = Number(a, "componentType");
            string shape = Text(a, "type");
            int width = Size(type) * (shape switch
            {
                "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, "MAT4" => 16, _ => throw Invalid("Accessor shape.")
            });
            int stride = view.Stride == 0 ? width : view.Stride;
            Require(offset >= 0 && (offset + (long)view.Offset) % Size(type) == 0 && offset % Size(type) == 0 &&
                count > 0 && stride >= width && stride % Size(type) == 0 &&
                offset + (count - 1L) * stride + width <= view.Length, "Accessor offset, count or stride.");
            return new Accessor(data, view.Offset + offset, stride, count, type, shape);
        }).ToArray();
        var skin = Only(root, "skins");
        var ids = skin.GetProperty("joints");
        Require(ids.GetArrayLength() is > 0 and <= MaxJoints, "Expected 1–256 joints.");
        var order = ids.EnumerateArray().Select(x => x.GetInt32()).ToArray();
        var binds = accessors[Number(skin, "inverseBindMatrices", -1)];
        Require(binds.Shape == "MAT4" && binds.Type == 5126 && binds.Count == order.Length, "Inverse binds.");
        var nodes = root.GetProperty("nodes");
        int total = nodes.GetArrayLength();
        Require(total is > 0 and <= 1024 && order.All(i => i >= 0 && i < total) && order.Distinct().Count() == order.Length, "Joint node IDs.");
        var parents = Enumerable.Repeat(-1, total).ToArray();
        int instances = 0;
        for (int i = 0; i < total; i++)
        {
            var node = nodes[i];
            if (node.TryGetProperty("mesh", out _) || node.TryGetProperty("skin", out _))
            {
                Require(Number(node, "mesh", -1) == 0 && Number(node, "skin", -1) == 0, "Skin reference.");
                instances++;
            }
            if (!node.TryGetProperty("children", out var children)) continue;
            foreach (var child in children.EnumerateArray())
            {
                int id = child.GetInt32();
                Require(parents[id] < 0, "Multiple parents.");
                parents[id] = i;
            }
        }
        Require(instances == 1, "Expected one skinned instance.");
        if (skin.TryGetProperty("skeleton", out var skeletonRoot))
            Require((uint)skeletonRoot.GetInt32() < total, "Skeleton node.");
        ValidateReferences(root, parents, accessors, omitted);
        var global = new Matrix4x4[total];
        var state = new byte[total];
        Matrix4x4 Visit(int index)
        {
            if (state[index] == 2) return global[index];
            Require(state[index] == 0, "Cyclic hierarchy.");
            state[index] = 1;
            var m = Transform(nodes[index]);
            if (parents[index] >= 0) m *= Visit(parents[index]);
            Require(float.IsFinite(m.GetDeterminant()) && float.IsFinite(m.Translation.LengthSquared()) &&
                m.M14 == 0 && m.M24 == 0 && m.M34 == 0 && m.M44 == 1, "Invalid global transform.");
            state[index] = 2;
            return global[index] = m;
        }
        for (int i = 0; i < total; i++) Visit(i);
        var skeleton = new GlbJoint[order.Length];
        for (int i = 0; i < order.Length; i++)
        {
            int node = order[i], parent = parents[node];
            while (parent >= 0 && !order.Contains(parent)) parent = parents[parent];
            var matrix = Matrix(Enumerable.Range(0, 16).Select(j => binds.F(i, j)).ToArray());
            Require(ValidBind(matrix), "Invalid inverse bind.");
            skeleton[i] = new(Text(nodes[node], "name"), Array.IndexOf(order, parent), global[node], matrix);
        }
        var primitives = Only(root, "meshes").GetProperty("primitives");
        Require(primitives.GetArrayLength() is > 0 and <= MaxParts, "Primitive count.");
        var materials = ReadMaterials(root, views, data, omitted, token);
        var vertices = new List<GlbVertex>();
        var triangles = new List<int>();
        var parts = new List<GlbPart>();
        foreach (var primitive in primitives.EnumerateArray())
        {
            var material = primitive.TryGetProperty("material", out var id)
                ? materials[id.GetInt32()] : new GlbMaterial("", Vector4.One, null);
            parts.Add(ReadPart(primitive, accessors, skeleton, material, vertices, triangles, omitted, token));
        }
        return new([.. vertices], [.. triangles], skeleton, [.. parts], [.. omitted.Distinct()]);
    }

    private static GlbPart ReadPart(JsonElement primitive, Accessor[] accessors, GlbJoint[] skeleton,
        GlbMaterial material, List<GlbVertex> vertices, List<int> triangles, List<string> omitted, CancellationToken token)
    {
        Require(Number(primitive, "mode", 4) == 4 && !primitive.TryGetProperty("extensions", out _), "Expected uncompressed triangles.");
        var attributes = primitive.GetProperty("attributes");
        Accessor Attribute(string name, string shape, params int[] types)
        {
            var value = accessors[Number(attributes, name, -1)];
            Require(value.Shape == shape && types.Contains(value.Type) && value.Offset % 4 == 0 && value.Stride % 4 == 0, name);
            return value;
        }
        var positions = Attribute("POSITION", "VEC3", 5126);
        var normals = Attribute("NORMAL", "VEC3", 5126);
        var uvs = Attribute("TEXCOORD_0", "VEC2", 5126);
        var weights = Attribute("WEIGHTS_0", "VEC4", 5126);
        var joints = Attribute("JOINTS_0", "VEC4", 5121, 5123);
        int count = positions.Count;
        Require(vertices.Count + count <= MaxVertices, "More than 100,000 vertices.");
        foreach (var attr in attributes.EnumerateObject())
        {
            Require(accessors[attr.Value.GetInt32()].Count == count, "Mismatched attribute lengths.");
            if (attr.Name is not ("POSITION" or "NORMAL" or "TEXCOORD_0" or "WEIGHTS_0" or "JOINTS_0"))
            {
                Require(!attr.Name.StartsWith("JOINTS_") && !attr.Name.StartsWith("WEIGHTS_"), "More than four influences.");
                omitted.Add(attr.Name);
            }
        }
        var indices = accessors[Number(primitive, "indices", -1)];
        Require(indices.Type is 5123 or 5125 && indices.Shape == "SCALAR" && indices.Count % 3 == 0 &&
            triangles.Count + indices.Count <= 3 * MaxTriangles && indices.Stride == Size(indices.Type), "Triangle index format or count.");
        if (primitive.TryGetProperty("targets", out var targets))
        {
            omitted.Add("morph targets");
            foreach (var target in targets.EnumerateArray())
            foreach (var field in target.EnumerateObject())
                Require(accessors[field.Value.GetInt32()].Count == count, "Morph target accessor.");
        }
        int firstVertex = vertices.Count;
        for (int i = 0; i < count; i++)
        {
            if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
            int[] js = [joints.Index(i,0), joints.Index(i,1), joints.Index(i,2), joints.Index(i,3)];
            var w = new Vector4(weights.V(i), weights.F(i,3));
            float sum = Vector4.Dot(w, Vector4.One);
            Require(js.All(j => j < skeleton.Length) && Vector4.Min(w, Vector4.Zero) == Vector4.Zero &&
                float.IsFinite(sum) && sum > 0, "Joint index or weight.");
            var vertex = new GlbVertex(positions.V(i), normals.V(i), new(uvs.F(i,0), uvs.F(i,1)), js, w / sum);
            Require(float.IsFinite(vertex.Pose(skeleton).LengthSquared()), "Non-finite posed position.");
            vertices.Add(vertex);
        }
        int firstIndex = triangles.Count;
        for (int i = 0; i < indices.Count; i++)
        {
            int index = indices.Index(i);
            Require(index < count, "Vertex index outside mesh.");
            triangles.Add(firstVertex + index);
        }
        return new(firstVertex, firstIndex, indices.Count, material);
    }

    private static List<GlbMaterial> ReadMaterials(JsonElement root, View[] views, byte[] data,
        List<string> omitted, CancellationToken token)
    {
        IEnumerable<JsonElement> Entries(string key)
        {
            if (!root.TryGetProperty(key, out var array)) return [];
            Require(array.GetArrayLength() <= MaxParts, $"Too many {key}.");
            return array.EnumerateArray();
        }

        var images = new List<TextureImage>();
        long pixels = 0;
        foreach (var png in Entries("images"))
        {
            token.ThrowIfCancellationRequested();
            Require(!png.TryGetProperty("uri", out _) && Text(png, "mimeType") == "image/png", "Expected embedded PNG.");
            var view = views[Number(png, "bufferView", -1)];
            var bytes = data.AsSpan(view.Offset, view.Length);
            Require(view.Stride == 0 && bytes.Length >= 24 && bytes[..8].SequenceEqual(new byte[] {137,80,78,71,13,10,26,10}) &&
                BinaryPrimitives.ReadInt32BigEndian(bytes[8..]) == 13 && bytes.Slice(12,4).SequenceEqual("IHDR"u8) &&
                BinaryPrimitives.ReadInt32BigEndian(bytes[16..]) is > 0 and <= 4096 &&
                BinaryPrimitives.ReadInt32BigEndian(bytes[20..]) is > 0 and <= 4096, "PNG dimensions.");
            pixels += (long)BinaryPrimitives.ReadInt32BigEndian(bytes[16..]) * BinaryPrimitives.ReadInt32BigEndian(bytes[20..]);
            Require(pixels <= MaxPixels, "Embedded images exceed 128 MiB decoded.");
            if (!GameImageDecoder.DecodeImage(bytes.ToArray(), ".png", out int width, out int height, out var rgba, false))
                throw Invalid("PNG decoding failed.");
            images.Add(new(width, height, rgba));
        }
        var textures = new List<TextureImage?>();
        foreach (var texture in Entries("textures"))
        {
            if (texture.TryGetProperty("extensions", out _)) omitted.Add("optional texture extensions");
            if (texture.TryGetProperty("source", out var source)) textures.Add(images[source.GetInt32()]);
            else
            {
                textures.Add(null);
                omitted.Add("textures without a source");
            }
            if (texture.TryGetProperty("sampler", out var sampler))
            {
                Require((uint)sampler.GetInt32() < root.GetProperty("samplers").GetArrayLength(), "Texture sampler.");
                omitted.Add("sampler settings");
            }
        }
        var materials = new List<GlbMaterial>();
        foreach (var material in Entries("materials"))
        {
            var factor = Vector4.One;
            TextureImage? image = null;
            string name = Text(material, "name");
            foreach (string key in new[] { "normalTexture", "emissiveTexture", "occlusionTexture" })
                if (material.TryGetProperty(key, out var channel)) CheckMap(channel);
            foreach (var channel in material.EnumerateObject())
                if (channel.Name is not ("name" or "pbrMetallicRoughness")) omitted.Add(channel.Name);
            if (material.TryGetProperty("pbrMetallicRoughness", out var pbr))
            {
                if (pbr.TryGetProperty("baseColorFactor", out var f))
                {
                    var rgba = Values(f, 4);
                    Require(rgba.All(x => x is >= 0 and <= 1), "Base colour range.");
                    factor = new Vector4(rgba);
                }
                if (pbr.TryGetProperty("baseColorTexture", out var map))
                {
                    image = CheckMap(map);
                }
                if (pbr.TryGetProperty("metallicRoughnessTexture", out var metallic)) CheckMap(metallic);
                foreach (var channel in pbr.EnumerateObject())
                    if (channel.Name is not ("baseColorFactor" or "baseColorTexture")) omitted.Add(channel.Name);
            }
            materials.Add(new(name, factor, image));
        }
        return materials;

        TextureImage? CheckMap(JsonElement map)
        {
            Require(Number(map, "texCoord") == 0, "Texture UV set reference.");
            return textures[Number(map, "index", -1)];
        }
    }

    // Omitted channels may still refer to binary data. Check their indices before accepting the pose.
    private static void ValidateReferences(JsonElement root, int[] parents,
        Accessor[] accessors, List<string> omitted)
    {
        if (root.TryGetProperty("scene", out var active))
            Require((uint)active.GetInt32() < root.GetProperty("scenes").GetArrayLength(), "Default scene.");
        if (root.TryGetProperty("scenes", out var scenes))
            foreach (var scene in scenes.EnumerateArray())
                if (scene.TryGetProperty("nodes", out var roots))
                    foreach (var node in roots.EnumerateArray()) Require(parents[node.GetInt32()] == -1, "Scene root.");
        if (root.TryGetProperty("animations", out var animations))
        {
            omitted.Add("animation channels");
            foreach (var animation in animations.EnumerateArray())
            {
                var samplers = animation.GetProperty("samplers");
                foreach (var sampler in samplers.EnumerateArray())
                    Require((uint)Number(sampler,"input",-1) < accessors.Length &&
                        (uint)Number(sampler,"output",-1) < accessors.Length, "Animation accessor.");
                foreach (var channel in animation.GetProperty("channels").EnumerateArray())
                    Require((uint)Number(channel,"sampler",-1) < samplers.GetArrayLength() &&
                        (!channel.GetProperty("target").TryGetProperty("node", out var node) ||
                            (uint)node.GetInt32() < parents.Length), "Animation target.");
            }
        }
        foreach (var node in root.GetProperty("nodes").EnumerateArray())
            if (node.TryGetProperty("camera", out var camera))
            {
                Require((uint)camera.GetInt32() < root.GetProperty("cameras").GetArrayLength(), "Camera index.");
                if (!omitted.Contains("cameras")) omitted.Add("cameras");
            }
    }
}
