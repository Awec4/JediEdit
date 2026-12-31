using System;
using System.IO;
using System.Threading;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

internal sealed record ModelValidation(GlmModel Mesh, GlaAnimation Animation)
{
    public string Summary => $"Valid model · {Mesh.LodCount} detail levels · {Mesh.BoneCount} bones · {Animation.FrameCount} frames";

    internal static InvalidDataException Invalid(string field, int offset, object value, string expected) =>
        new($"{field} at byte {offset} (0x{offset:X}) is {value}, expected {expected}.")
        {
            Data = { ["field"] = field, ["offset"] = offset, ["expected"] = expected, ["observed"] = value }
        };

    public static GlmModel ReadMesh(string path, byte[] bytes, int level, CancellationToken token, bool strict = true)
    {
        int checking = level;
        try
        {
            var mesh = GlmReader.ReadLod(bytes, level, token, strict);
            // Keep only the requested mesh. Other levels can be much larger than the displayed one.
            for (int i = 0; i < mesh.LodCount; i++)
            {
                if (i == level) continue;
                checking = i;
                GlmReader.ReadLod(bytes, i, token, strict);
            }
            return mesh;
        }
        catch (InvalidDataException ex) { throw new InvalidDataException($"{path} · LOD {checking} · {ex.Message}", ex); }
    }

    public static GlaAnimation ReadAnimation(GlmModel mesh, AssetResolver assets, CancellationToken token,
        Func<string, byte[]?>? member = null)
    {
        try
        {
            var animation = member?.Invoke(mesh.GlaPath) is { } bytes
                ? GlaReader.ReadOwned(bytes, token) : assets.ResolveGla(mesh, token);
            if (animation.Bones.Length != mesh.BoneCount)
                throw Invalid("GLA bone count", 84, animation.Bones.Length, $"{mesh.BoneCount} to match GLM");
            animation.ValidatePlayback(token);
            return animation;
        }
        catch (InvalidDataException ex) { throw new InvalidDataException($"{mesh.GlaPath} · {ex.Message}", ex); }
    }

    internal static GlaAnimation Override(GlmModel mesh, AssetResolver assets, string path, CancellationToken token)
    {
        if (!path.EndsWith(".gla", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Expected a .gla path.");
        var replacement = ReadAnimation(mesh with { AnimationName = path }, assets, token);
        if (assets.Resolve(mesh.GlaPath) != null)
        {
            var original = ReadAnimation(mesh, assets, token);
            for (int i = 0; i < original.Bones.Length; i++)
            {
                var a = original.Bones[i];
                var b = replacement.Bones[i];
                if (a.Parent != b.Parent || !a.Name.Equals(b.Name, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Incompatible skeleton at bone {i} · expected {a.Name} under {a.Parent}.");
            }
        }
        return replacement;
    }

    public static ModelValidation Check(AssetResolver assets, string path, CancellationToken token,
        byte[]? model = null, Func<string, byte[]?>? member = null)
    {
        try { model ??= assets.ReadBytes(path, cancellation: token); }
        catch (FileNotFoundException ex) { throw new FileNotFoundException($"Model not found: {path}", path, ex); }
        var mesh = ReadMesh(path, model, 0, token);
        return new(mesh, ReadAnimation(mesh, assets, token, member));
    }
}
