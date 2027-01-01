using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;

namespace JediEdit.Services;

/// <summary>A name in a file that stands for another asset. <paramref name="Kind"/> is a
/// template <c>RefKind</c>; <paramref name="Model"/> is the model a skin belongs to.</summary>
public sealed record AssetReference(string Kind, string Name, string? Model = null);

/// <summary>Reads references from field values and finds the assets they name.</summary>
public static class AssetReferences
{
    /// <summary>What a field points at, or null when it does not name an asset the editor can find.</summary>
    internal static bool IsEmptyPlayerSlot(string key, string value) =>
        key.StartsWith("ui_", StringComparison.OrdinalIgnoreCase) &&
        (value.Equals("empty", StringComparison.OrdinalIgnoreCase) ||
         value.Equals("weapon_none", StringComparison.OrdinalIgnoreCase));

    public static string? KindOf(FieldTemplate field) => field.RefKind is { } kind
        ? PointsAtEntry(kind) || PointsAtSource(kind) ? kind : null
        : field.Type switch
        {
            "modelRef" => "modelPath",
            "skinRef" => "skin",
            "shaderRef" => "shader",
            "soundRef" => "sound",
            "effectRef" => "effect",
            _ => null
        };

    /// <summary>The assets a field value names. <paramref name="sibling"/> reads another field
    /// of the same block, because a skin name only has a meaning next to its model.</summary>
    public static IReadOnlyList<AssetReference> Parse(FieldTemplate field, string key, string value,
        Func<string, string?>? sibling = null, string? gameId = null)
    {
        value = value.Trim();
        if (value.Length == 0 || !field.IsReferenceForGame(gameId) || KindOf(field) is not { } kind) return [];
        if (IsEmptyPlayerSlot(key, value)) return [];
        switch (kind)
        {
            case "skin":
                string? model = SkinModel(key, sibling);
                return Split(value, '|').Select(part => new AssetReference(kind, part, model)).ToList();
            case "image":
                return Images(Words(value).Take(1));
            case "images":
                // The first argument of an animated map is its frame rate.
                return Images(Words(value).Skip(1));
            case "sky":
                // skyparms <far box> <cloud height> <near box>; a box is six images.
                var parts = Words(value).ToList();
                return Images(parts.Where((part, i) => i is 0 or 2 && part is not ("" or "-")).Select(part => part + "_rt"));
            case "model" when key.Equals("playerModel", StringComparison.OrdinalIgnoreCase) &&
                              "CLASS_VEHICLE".Equals(sibling?.Invoke("class")?.Trim(), StringComparison.OrdinalIgnoreCase):
                // The game reads the model of a vehicle NPC as the name of a vehicle.
                return [new AssetReference("veh", value)];
            case "saber" when value.Equals("none", StringComparison.OrdinalIgnoreCase):
                return [];
            // Lists take built-in tokens too. A base weapon is always a class.
            case WeaponNames.RefKind when field.Type is "enum" or "enumFlags":
                return Weapons(Split(value, '|').SelectMany(token => WeaponNames.Classes(field, token)));
            case "shader":
                return IsBuiltIn(value) ? [] : [new AssetReference(kind, value)];
            default:
                return [new AssetReference(kind, value)];
        }
    }

    internal static List<AssetReference> Weapons(IEnumerable<string> classes) =>
        classes.Distinct(StringComparer.OrdinalIgnoreCase).Select(name => new AssetReference(WeaponNames.RefKind, name)).ToList();

    private static List<AssetReference> Images(IEnumerable<string> names) =>
        names.Where(name => name.Length > 0 && !IsBuiltIn(name)).Select(name => new AssetReference("image", name)).ToList();

    /// <summary>Names such as <c>$lightmap</c> and <c>*white</c> are made by the renderer.</summary>
    private static bool IsBuiltIn(string name) => name[0] is '$' or '*';

    private static string[] Split(string value, char separator) =>
        value.Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string? SkinModel(string key, Func<string, string?>? sibling)
    {
        if (sibling == null) return null;
        // skin_2 belongs to model_2 and headSwapSkin to headSwapModel.
        string own = key.Replace("skin", "model", StringComparison.OrdinalIgnoreCase);
        return new[] { own, "model", "playerModel", "saberModel" }.Select(sibling)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim();
    }

    /// <summary>Splits text the way the game's effect and entity parsers do: words, quoted
    /// strings and single brackets, without comments. Empty strings count, because they hold the
    /// place of a value.</summary>
    internal static IEnumerable<string> Words(string text) => PositionedWords(text).Select(word => word.Text);

    internal static IEnumerable<(string Text, int Start)> PositionedWords(string text)
    {
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (string.CompareOrdinal(text, i, "//", 0, 2) == 0)
            {
                int end = text.IndexOf('\n', i);
                i = end < 0 ? text.Length : end;
            }
            else if (string.CompareOrdinal(text, i, "/*", 0, 2) == 0)
            {
                int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? text.Length : end + 2;
            }
            else if (c == '"')
            {
                int end = text.IndexOf('"', i + 1);
                if (end < 0) end = text.Length;
                yield return (text[(i + 1)..end], i + 1);
                i = end + 1;
            }
            else if (IsBracket(c))
            {
                yield return (c.ToString(), i);
                i++;
            }
            else
            {
                int start = i;
                while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] != '"' && !IsBracket(text[i])) i++;
                yield return (text[start..i], start);
            }
        }

        static bool IsBracket(char c) => c is '{' or '}' or '[' or ']';
    }

    /// <summary>The kind of reference that can point at a file, or null when nothing the editor
    /// reads refers to files of this type.</summary>
    internal static string? TargetKind(GameFile file) => file.Extension switch
    {
        ".mbch" => "mbch",
        ".scl" => "scl",
        ".mbtc" or ".team" => "team",
        ".sab" => "saber",
        ".npc" => "npc",
        ".veh" => "veh",
        ".vwp" => "vwp",
        ".shader" or ".mtr" => "shader",
        ".efx" => "effect",
        ".wpn" => WeaponNames.RefKind,
        ".dat" when KnownFormats.IsWeaponData(file.EntryPath) => WeaponNames.RefKind,
        _ => null
    };

    /// <summary>True for references to entries of the file list, false for models, sounds and images.</summary>
    internal static bool PointsAtEntry(string kind) =>
        kind is "mbch" or "scl" or "team" or "saber" or "npc" or "veh" or "vwp" or "weapon" or "shader" or "effect";

    /// <summary>True for references that <see cref="FindSource"/> looks up. A material name can also
    /// be an image, so "shader" is in both groups.</summary>
    private static bool PointsAtSource(string kind) =>
        kind is "model" or "modelPath" or "skin" or "sound" or "shader" or "image" or "images" or "sky";

    /// <summary>The references that point at an entry in this game: one per name it is known by.</summary>
    public static IReadOnlyList<AssetReference> To(GameEntry entry, string? gameId) =>
        // Other games only have built-in weapon names.
        TargetKind(entry.File) == WeaponNames.RefKind && gameId != GameKind.SWGL.TemplateId() ? [] : To(entry);

    private static List<AssetReference> To(GameEntry entry)
    {
        var file = entry.File;
        if (TargetKind(file) is not { } kind) return [];
        IEnumerable<string> names = kind switch
        {
            "mbch" or "scl" or "team" => MapLink.FileAliases(file, file.Document),
            "effect" => [EffectName(file)],
            WeaponNames.RefKind => WeaponClass(entry.ResolveBlock()) is { } name ? [name] : [],
            _ => entry.BlockPath is { Length: > 0 } block ? [block] : []
        };
        return names.Select(name => new AssetReference(kind, name)).ToList();
    }

    internal static string? WeaponClass(FaBlockToken? block) =>
        block != null && FaDocument.FindEffective(block.Children, "weaponclass", true)?.Value.Trim() is { Length: > 0 } name
            ? name : null;

    internal static string EffectName(GameFile file)
    {
        // A loose file does not keep its folders in EntryPath.
        string path = (file.LoosePath ?? file.EntryPath).Replace('\\', '/');
        int folder = file.LoosePath == null ? -1 : path.LastIndexOf("/effects/", StringComparison.OrdinalIgnoreCase);
        return folder >= 0 ? path[(folder + 1)..] : file.EntryPath;
    }

    /// <summary>A key that is equal for all spellings of one reference.</summary>
    internal static (string Kind, string Name) KeyOf(AssetReference reference)
    {
        string name = reference.Name.Trim();
        switch (reference.Kind)
        {
            case "shader":
                name = AssetIndex.NormalizeImageKey(name);
                break;
            case "effect":
                name = name.Replace('\\', '/').TrimStart('/');
                if (name.StartsWith("effects/", StringComparison.OrdinalIgnoreCase)) name = name["effects/".Length..];
                if (name.EndsWith(".efx", StringComparison.OrdinalIgnoreCase)) name = name[..^".efx".Length];
                break;
        }

        return (reference.Kind, name.ToLowerInvariant());
    }

    /// <summary>The entry the game would use for a reference, or null.</summary>
    internal static GameEntry? FindEntry(IEnumerable<GameEntry> entries, AssetReference reference)
    {
        if (!PointsAtEntry(reference.Kind)) return null;
        var key = KeyOf(reference);
        var matches = entries.Where(e => TargetKind(e.File) == reference.Kind && To(e).Any(r => KeyOf(r) == key))
            .ToList();
        if (matches.Count < 2) return matches.FirstOrDefault();
        var active = matches.Where(e => !e.IsShadowed).ToList();
        if (active.Count > 0) matches = active;
        // The default renderer reads only .shader files.
        if (reference.Kind == "shader" && matches.Any(e => e.Extension == ".shader"))
            matches = matches.Where(e => e.Extension == ".shader").ToList();
        // The game reads .wpn files after weapons.dat, so they have the final say.
        if (reference.Kind == WeaponNames.RefKind && matches.Any(e => e.Extension == ".wpn"))
            matches = matches.Where(e => e.Extension == ".wpn").ToList();
        var file = DuplicateResolver.Winner(matches.Select(e => e.File).Distinct())!;
        return matches.First(e => e.File == file);
    }

    /// <summary>The model, skin, sound or image a reference names, or null when it is not available. A bulk
    /// scan passes its own <paramref name="resolver"/> and <paramref name="images"/> lookup.</summary>
    internal static AssetSource? FindSource(GameProfile profile, AssetReference reference,
        AssetResolver? resolver = null, Func<string, AssetSource?>? images = null)
    {
        try
        {
            string name = reference.Name.Trim().Replace('\\', '/').TrimStart('/');
            if (reference.Kind is "shader" or "image")
            {
                return AssetIndex.GamePath(name) == null ? null : (images ?? profile.Textures.Resolve)(name);
            }

            resolver ??= new AssetResolver(profile);
            return Candidates(profile, reference, name).Where(path => AssetIndex.GamePath(path) != null)
                .Select(resolver.Resolve).FirstOrDefault(source => source != null);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static IEnumerable<string> Candidates(GameProfile profile, AssetReference reference, string name)
    {
        bool isPath = name.Contains('/');
        switch (reference.Kind)
        {
            case "model" or "modelPath":
                return isPath ? [name, name + ".glm", name + ".md3"] : [$"models/players/{name}/model.glm"];
            case "skin":
                var skins = new List<string>();
                if (reference.Model?.Replace('\\', '/').TrimStart('/') is { } model)
                {
                    string folder = model.Contains('/') ? model[..model.LastIndexOf('/')] : $"models/players/{model}";
                    skins.Add($"{folder}/model_{name}.skin");
                    skins.Add($"{folder}/{name}.skin");
                }

                // Suggestions are written as <model>/<skin file>.
                if (isPath) skins.AddRange([name, name + ".skin", $"models/players/{name}.skin"]);
                return skins;
            case "sound" when !isPath && Path.GetExtension(name).Length == 0:
                // A sound set is a folder; show its first sound.
                string set = $"sound/chars/{name}/";
                return profile.Assets.GetNames(AssetKind.Sound)
                    .Where(sound => sound.StartsWith(set, StringComparison.OrdinalIgnoreCase)).Take(1);
            case "sound":
                // The game accepts either format, whichever extension is written.
                string stem = Path.GetExtension(name).ToLowerInvariant() is ".wav" or ".mp3" ? name[..^4] : name;
                return new[] { name, stem + ".wav", stem + ".mp3" }.SelectMany(path => new[] { path, "sound/" + path });
            default:
                return [];
        }
    }
}
