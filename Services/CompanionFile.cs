using System;
using System.IO;
using System.Linq;
using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal sealed record CompanionFile(string FileName, string Folder, string Text)
{
    private static bool ValidName(string name) => name.Length > 0 && name[0] != '.' &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.');

    internal static bool CanCreatePickup(string? name) =>
        name != null && WeaponNames.IsClass(name) && name.Length > "weapon_".Length && ValidName(name);

    internal static bool ReservedFileName(string fileName)
    {
        // Windows treats device names as reserved even with additional extensions.
        string stem = fileName.Split('.', 2)[0].TrimEnd(' ').ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
            stem.Length == 4 && stem[..3] is "COM" or "LPT" && stem[3] is >= '1' and <= '9' or '¹' or '²' or '³';
    }

    internal string? SuggestedFolder(GameFile source)
    {
        if (Path.GetDirectoryName(source.SourcePk3Path) is { } root)
            return Path.Combine(root, Folder.Replace('/', Path.DirectorySeparatorChar));
        string? folder = Path.GetDirectoryName(source.LoosePath);
        return source.Extension == ".veh" && folder != null
            ? Path.GetFullPath(Path.Combine(folder, "..", "npcs"))
            : folder;
    }

    internal static (GameFile File, int BlockIndex)? FindNpc(GameProfile profile, string name)
    {
        (GameFile File, int BlockIndex)? alias = null;
        var files = profile.Files.Where(f => f.Extension == ".npc" && !f.IsUnavailable);
        foreach (var file in DuplicateResolver.ByPriority(files))
        {
            int index = -1;
            foreach (var block in file.Document.Tokens.OfType<FaBlockToken>())
            {
                index++;
                if (name.Equals(block.Key, StringComparison.OrdinalIgnoreCase)) return (file, index);
                if (alias == null && "CLASS_VEHICLE".Equals(
                        FaDocument.FindEffective(block.Children, "class", true)?.Value.Trim(), StringComparison.OrdinalIgnoreCase) &&
                    name.Equals(FaDocument.FindEffective(block.Children, "playerModel", true)?.Value.Trim(),
                        StringComparison.OrdinalIgnoreCase))
                    alias = (file, index);
            }
        }
        return alias;
    }

    public static CompanionFile Create(GameEntry entry, GameProfile profile, EnumDataService enums)
    {
        var block = entry.ResolveBlock() ?? throw new InvalidOperationException("Select a definition first.");
        string? Value(string key) => FaDocument.FindEffective(block.Children, key, true)?.Value.Trim();
        bool vehicle = entry.File.Extension == ".veh";
        string name = vehicle ? block.Key : AssetReferences.WeaponClass(block) ?? "";
        if (!vehicle && (entry.File.Extension != ".wpn" || profile.Kind != GameKind.SWGL))
            throw new InvalidOperationException("Weapon pickups require a SWGL weapon definition.");
        if (!vehicle && !CanCreatePickup(name))
            throw new InvalidOperationException("Set Weapon Class to weapon_ followed by a name. Ammo entries have no weapon pickup.");
        if (vehicle && !ValidName(name))
            throw new InvalidOperationException("Use letters A–Z, digits, underscores, hyphens or internal periods in the definition name.");

        var text = new StringBuilder();
        if (vehicle)
        {
            if (FindNpc(profile, name) != null)
                throw new InvalidOperationException($"An NPC for {name} is already loaded.");

            text.AppendLine(name).AppendLine("{")
                .AppendLine("\tplayerTeam\tTEAM_NEUTRAL")
                .AppendLine("\tenemyTeam\tTEAM_NEUTRAL")
                .AppendLine("\tclass\tCLASS_VEHICLE")
                .AppendLine($"\tplayerModel\t{name}");
            foreach (string key in new[] { "width", "height" })
                if (int.TryParse(Value(key), out int size) && size > 0)
                    text.AppendLine($"\t{key}\t{size}");
            string stem = ReservedFileName(name) ? "npc_" + name : name;
            return new(stem + ".npc", "ext_data/npcs", text.AppendLine("}").ToString());
        }

        if (profile.WeaponItems(enums)?.PickupFor(name) != null)
            throw new InvalidOperationException($"A pickup for {name} is already loaded.");
        string item = "ITM_" + name.ToUpperInvariant() + "_PICKUP";
        if (enums.GetEnum("item_names")?.Contains(item) == true)
            throw new InvalidOperationException($"{item} is a built-in item. Choose a different weapon class.");

        text.AppendLine("{").AppendLine($"\titemname\t{item}")
            .AppendLine($"\tclassname\t{name}")
            .AppendLine("\ttype\tIT_WEAPON")
            .AppendLine($"\ttag\t{name}")
            .AppendLine("\tcount\t1");
        void AddAsset(string key, string? path)
        {
            if (path is { Length: > 0 } && path.IndexOfAny(['"', '\r', '\n', '\0']) < 0)
                text.AppendLine($"\t{key}\t\"{path}\"");
        }
        AddAsset("worldmodel", Value("weaponmodel"));
        AddAsset("icon", Value("weaponicon"));
        return new("itm_" + name["weapon_".Length..] + ".itm", "ext_data", text.AppendLine("}").ToString());
    }
}
