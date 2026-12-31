using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Text;

namespace JediEdit.Tests;

/// <summary>Generates small Ghoul2 models, skeletons and vehicle archives.</summary>
internal static class ModelFixtures
{
    /// <summary>One triangle in GLM coordinates, where forward is -Y. Names starting with * are tags.</summary>
    internal sealed record Part(string Name, Vector3 A, Vector3 B, Vector3 C);

    internal static Part Mesh(string name, Vector3 at) => new(name, at, at + Vector3.UnitX, at + Vector3.UnitZ);

    /// <summary>A tag at <paramref name="origin"/> that points forward, turned by a yaw angle.</summary>
    internal static Part Tag(string name, Vector3 origin, float yaw = 0)
    {
        var top = origin + Vector3.UnitZ;
        return new(name, top, top + Vector3.Transform(Vector3.UnitY, Turn(yaw)), origin);
    }

    internal static Quaternion Turn(float degrees) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitZ, degrees * MathF.PI / 180);

    /// <summary>A one-bone, one-LOD GLM. The first part is the parent of all others.</summary>
    internal static byte[] Glm(string skeleton, params Part[] parts)
    {
        const int header = 164, surfaceSize = 40 + 12 + 3 * 40 + 4;
        int hierarchy = header + 4 * parts.Length;
        int lod = hierarchy + 144 * parts.Length + 4 * (parts.Length - 1);
        int end = lod + 4 + (4 + surfaceSize) * parts.Length;
        using var memory = new MemoryStream();
        using var writer = new BinaryWriter(memory);
        void Name(string value) => writer.Write(Encoding.ASCII.GetBytes(value.PadRight(64, '\0')));
        void Ints(params int[] values) { foreach (int value in values) writer.Write(value); }
        void Vector(Vector3 v) { writer.Write(v.X); writer.Write(v.Y); writer.Write(v.Z); }

        writer.Write("2LGM"u8);
        Ints(6);
        Name("model.glm");
        Name(skeleton);
        Ints(0, 1, 1, lod, parts.Length, hierarchy, end);
        for (int i = 0; i < parts.Length; i++)
            Ints(hierarchy - header + 144 * i + (i == 0 ? 0 : 4 * (parts.Length - 1)));
        for (int i = 0; i < parts.Length; i++)
        {
            Name(parts[i].Name);
            Ints(parts[i].Name.StartsWith('*') ? 1 : 0);
            Name("textures/test");
            Ints(0, i == 0 ? -1 : 0, i == 0 ? parts.Length - 1 : 0);
            if (i == 0) Ints(Enumerable.Range(1, parts.Length - 1).ToArray());
        }

        Ints(end - lod);
        for (int i = 0; i < parts.Length; i++) Ints(4 * parts.Length + surfaceSize * i);
        for (int i = 0; i < parts.Length; i++)
        {
            Ints(0, i, 0, 3, 52, 1, 40, 1, 172, surfaceSize);
            Ints(0, 1, 2);
            foreach (var point in new[] { parts[i].A, parts[i].B, parts[i].C })
            {
                Vector(Vector3.UnitZ);
                Vector(point);
                Ints(0, 255);
            }
            Ints(0, 0, 0, 0, 0, 0, 0);
        }
        Assert.Equal(end, memory.Length);
        var data = memory.ToArray();
        for (int i = 0; i < parts.Length; i++)
        {
            int start = lod + 4 + 4 * parts.Length + surfaceSize * i;
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(start + 8), -start);
        }
        return data;
    }

    internal static byte[] TwoLevels()
    {
        var first = Glm("models/test/rig", Mesh("body", default), Mesh("detail", Vector3.UnitX),
            Tag("*r_hand", Vector3.UnitX));
        var second = first[BitConverter.ToInt32(first, 148)..];
        var bytes = first.Concat(second).ToArray();
        void Set(int p, int v) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(p), v);
        Set(144, 2);
        Set(160, bytes.Length);
        for (int i = 0; i < 3; i++)
        {
            int start = first.Length + 4 + BitConverter.ToInt32(second, 4 + i * 4);
            Set(start + 8, -start);
            if (i == 1) Set(start + 20, 0);
        }
        return bytes;
    }

    /// <summary>A one-bone GLA with one rotation and translation per frame.</summary>
    internal static byte[] Gla(params (Quaternion Rotation, Vector3 Offset)[] frames)
    {
        const int skeleton = 104, indices = skeleton + 172;
        int pool = indices + 3 * frames.Length;
        var data = new byte[pool + 14 * frames.Length];
        void Int(int p, int value) => BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(p), value);
        void Short(int p, float value) =>
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(p), (ushort)MathF.Round(value));
        "2LGA"u8.CopyTo(data);
        Int(4, 6);
        Int(76, frames.Length);
        Int(80, indices);
        Int(84, 1);
        Int(88, pool);
        Int(92, skeleton);
        Int(96, data.Length);
        Int(100, skeleton - 100);
        Int(skeleton + 68, -1);
        for (int i = 0; i < frames.Length; i++)
        {
            data[indices + 3 * i] = (byte)i;
            var (q, offset) = frames[i];
            float[] rotation = [q.W, q.X, q.Y, q.Z], translation = [offset.X, offset.Y, offset.Z];
            for (int j = 0; j < 4; j++) Short(pool + 14 * i + 2 * j, (rotation[j] + 2) * 16383);
            for (int j = 0; j < 3; j++) Short(pool + 14 * i + 8 + 2 * j, (translation[j] + 512) * 64);
        }
        return data;
    }

    /// <summary>Tags face sideways at rest; frame 1, the flight pose, turns them forward.</summary>
    internal const string TurningFighter = "turning";

    /// <summary>The flight pose, frame 19, leaves the muzzles 122 degrees off forward.</summary>
    internal const string MisalignedFighter = "misaligned";

    /// <summary>Has only an idle animation, and mesh names that match no damage region.</summary>
    internal const string UnmappedFighter = "unmapped";

    internal static string ModelPath(string fighter) => $"models/players/{fighter}/model.glm";

    internal static string VehiclePath(string fighter) => $"ext_data/vehicles/{fighter}.veh";

    internal static string WriteVehicles(string path)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        var turning = Still(16);
        turning[1] = (Turn(90), Vector3.Zero);
        turning[14] = (Quaternion.Identity, new(0, 0, 10));
        Fighter(zip, TurningFighter,
            [
                Mesh("body_wing", Vector3.Zero), Mesh("l_wing1", new(0, 20, 0)), Mesh("r_wing1", new(0, -20, 0)),
                .. Enumerable.Range(1, 4).Select(i => Tag($"*muzzle{i}", new(5, 10 * i - 25, 0), -90))
            ],
            turning, "BOTH_GEARS_CLOSE 0 14 -1 -20\nBOTH_VS_IDLE 14 1 -1 20\n",
            " weap1 laser\n weap2 torpedo\n weap3 bomb\n weapMuzzle1 laser\n weapMuzzle2 atst_rocket\n droidNPC random\n");

        var misaligned = Still(20);
        misaligned[19] = (Turn(122), Vector3.Zero);
        Fighter(zip, MisalignedFighter,
            [
                Mesh("nose", Vector3.Zero), Mesh("l_wing1", new(20, 0, 0)), Mesh("r_wing1", new(-20, 0, 0)),
                .. Enumerable.Range(1, 4).Select(i => Tag($"*muzzle{i}", new(10 * i - 25, -5, 0)))
            ],
            misaligned, "BOTH_WINGS_OPEN 10 10 -1 20\nBOTH_VS_IDLE 0 1 -1 20\n",
            " weap1 laser\n noseFX boom\n" +
            string.Concat(Enumerable.Range(1, 4).Select(i => $" weapMuzzle{i} laser\n")));

        Fighter(zip, UnmappedFighter,
            [
                Mesh("hull", Vector3.Zero), Mesh("wingl", new(20, 0, 0)), Mesh("wingr", new(-20, 0, 0)),
                .. Enumerable.Range(1, 6).Select(i => Tag($"*muzzle{i}", new(10 * i - 35, -5, 0), 1))
            ],
            Still(1), "BOTH_VS_IDLE 0 1 -1 20\n", " weap1 laser\n weapMuzzle1 laser\n health_front 100\n");
        return path;
    }

    private static (Quaternion, Vector3)[] Still(int frames) =>
        Enumerable.Repeat((Quaternion.Identity, Vector3.Zero), frames).ToArray();

    private static void Fighter(ZipArchive zip, string name, Part[] parts, (Quaternion, Vector3)[] frames,
        string animations, string fields)
    {
        string folder = $"models/players/{name}/";
        Add(zip, ModelPath(name), Glm(folder + name, parts));
        Add(zip, folder + name + ".gla", Gla(frames));
        Add(zip, folder + "animation.cfg", Encoding.ASCII.GetBytes(animations));
        Add(zip, VehiclePath(name), Encoding.ASCII.GetBytes(
            $"{name}\n{{\n name {name}\n type VH_FIGHTER\n model {name}\n{fields}}}\n"));
    }

    private static void Add(ZipArchive zip, string name, byte[] bytes)
    {
        using var stream = zip.CreateEntry(name).Open();
        stream.Write(bytes);
    }
}
