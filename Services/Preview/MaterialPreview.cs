using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Rendering;

namespace JediEdit.Services.Preview;

/// <summary>The definition one game renderer uses. <paramref name="IsSelected"/> is false when it differs from
/// the definition being edited.</summary>
public sealed record MaterialVersion(CompiledMaterial Material, string Source, string Note, bool IsSelected)
{
    internal PreviewWarning[] Stages { get; init; } = [];
}

/// <summary>The row a preview was made from, so that a player can tell a refresh from another choice.</summary>
public sealed record PreviewSource(GameFile File, string? BlockPath, int BlockIndex);

/// <summary>A snapshot of the selected definition and of what each game renderer uses for its name.</summary>
public readonly record struct MaterialPreview(CompiledMaterial Material, TextureLoader Textures, int Stage,
    MaterialVersion Classic, MaterialVersion Rend2, GameRenderer OwnTarget)
{
    public PreviewSource? Source { get; init; }
    internal GameProfile? Profile { get; init; }

    /// <summary>Vulkan reads the same files as Classic.</summary>
    public MaterialVersion For(GameRenderer target) => target == GameRenderer.Rend2 ? Rend2 : Classic;

    internal static MaterialPreview Create(GameProfile profile, GameFile file, FaBlockToken block,
        CompiledMaterial material, int stage)
    {
        bool rend2File = file.Extension == ".mtr";
        return new(material, profile.Textures, stage,
            Version(profile, file, block, material, GameRenderer.Classic),
            Version(profile, file, block, material, GameRenderer.Rend2),
            rend2File ? GameRenderer.Rend2 : GameRenderer.Classic) { Profile = profile };
    }

    private static MaterialVersion Version(GameProfile profile, GameFile file, FaBlockToken block,
        CompiledMaterial material, GameRenderer target)
    {
        bool rend2 = target == GameRenderer.Rend2;
        bool ownFormat = rend2 == (file.Extension == ".mtr");
        var used = profile.Shaders.Resolve(block.Key, target);
        // Without a replacement both renderers read .shader files, so the selection stands for either.
        if (ownFormat || (rend2 && used?.Extension == ".shader"))
            return Selected(rend2 && ownFormat && used?.ResolveBlock() != block ? "Rend2 does not load this definition." : "");
        if (rend2 && used == null && profile.Shaders.UnavailableReplacement(file) is { } unread)
            return Selected($"Rend2 reads {ShaderResolver.Describe(unread)}, but its text was not loaded. Showing the selected one.");
        if (used?.ResolveBlock() is not { } other)
            return Selected($"{(rend2 ? "Rend2 has" : "Classic and Vulkan have")} no definition with this name. Showing the selected one.");

        var compiled = MaterialCompiler.Compile(other, target: target);
        return compiled.Passes.Count == 0
            ? Selected($"The definition in {ShaderResolver.Describe(used.File)} has no supported stages. Showing the selected one.")
            : new(compiled, ShaderResolver.Describe(used.File), "", false) { Stages = PreviewWarning.Stages(used.File, other, compiled) };

        MaterialVersion Selected(string note)
        {
            // Keep the instance when nothing changes, so switching renderers does not reload the images.
            var version = rend2 ? MaterialCompiler.Compile(block, target: target) : material;
            if (version.Passes.Count == material.Passes.Count && version.Passes.All(p => p.Lighting == null) &&
                version.Diagnostics.SequenceEqual(material.Diagnostics))
                version = material;
            return new(version, ShaderResolver.Describe(file), note, true) { Stages = PreviewWarning.Stages(file, block, version) };
        }
    }
}
