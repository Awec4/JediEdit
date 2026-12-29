using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services;

/// <summary>The weapons that have a pickup item in SWGL, from the loaded items.dat and .itm files.
/// Never changes once built, so workers can read it.</summary>
public sealed class WeaponItems
{
    private sealed class Item
    {
        public string? Type;
        public string? Tag;
        public HashSet<GameFile> Sources { get; } = [];
    }

    private readonly HashSet<string> _classes = new(StringComparer.OrdinalIgnoreCase);
    private readonly bool _hasItemData;
    private readonly Dictionary<string, HashSet<GameFile>> _sources = new(StringComparer.OrdinalIgnoreCase);

    internal IEnumerable<GameFile> SourcesFor(string name) => _sources.GetValueOrDefault(name) ?? [];

    /// <summary>The game reads items.dat first and then every .itm file. Each <c>itemname</c> selects
    /// the item that the following keys change: a built-in one, which keeps its other values, or a new one.</summary>
    internal WeaponItems(IEnumerable<GameFile> files, EnumDataService enums)
    {
        var builtInNames = enums.GetEnum("item_names");
        var builtIn = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
        var added = new List<Item>();
        var active = files.GroupBy(f => f.FileName, StringComparer.OrdinalIgnoreCase)
            .Select(copies => DuplicateResolver.Winner(copies)!)
            .OrderByDescending(f => f.Extension == ".dat").ThenBy(f => f.FileName, StringComparer.OrdinalIgnoreCase);
        foreach (var file in active)
        {
            // A placeholder has no items; treat it like an items.dat that is not loaded.
            _hasItemData |= file.Extension == ".dat" && !file.IsUnavailable;
            foreach (var block in file.Document.Tokens.OfType<FaBlockToken>())
            {
                Item? item = null;
                foreach (var pair in block.Children.OfType<FaKeyValueToken>())
                {
                    string value = pair.Value.Trim();
                    switch (pair.Key.ToLowerInvariant())
                    {
                        case "itemname" when builtInNames?.Contains(value) == true:
                            if (!builtIn.TryGetValue(value, out item)) builtIn[value] = item = new Item();
                            break;
                        case "itemname":
                            added.Add(item = new Item());
                            break;
                        case "type" when item != null: item.Type = value; break;
                        case "tag" when item != null: item.Tag = value; break;
                    }
                    item?.Sources.Add(file);
                }
            }
        }

        static bool IsWeapon(Item item) => "IT_WEAPON".Equals(item.Type, StringComparison.OrdinalIgnoreCase);
        // The missing type of a built-in item can come from an items.dat that is not loaded.
        foreach (var item in added.Where(IsWeapon)
                     .Concat(builtIn.Values.Where(i => IsWeapon(i) || i.Type == null && !_hasItemData)))
        {
            if (item.Tag is { } tag && (WeaponNames.IsClass(tag) ? tag : WeaponNames.StockClass(tag)) is { } name)
            {
                _classes.Add(name);
                if (!_sources.TryGetValue(name, out var sources)) _sources[name] = sources = [];
                sources.UnionWith(item.Sources);
            }
        }
    }

    /// <summary>Whether the game reads items from this file. It only looks in ext_data itself.</summary>
    public static bool IsSource(GameFile file)
    {
        if (file.Extension != ".itm" && !file.FileName.Equals("items.dat", StringComparison.OrdinalIgnoreCase)) return false;
        string path = (file.SourcePk3Path == null ? file.LoosePath ?? file.EntryPath : file.EntryPath).Replace('\\', '/');
        const string folder = "ext_data/";
        int start = path.LastIndexOf(folder, StringComparison.OrdinalIgnoreCase);
        // A loose file can be opened from anywhere.
        return start < 0 ? file.SourcePk3Path == null : path.IndexOf('/', start + folder.Length) < 0;
    }

    /// <summary>Warns when no item gives the weapon that a .wpn block defines.</summary>
    public IEnumerable<DiagnosticIssue> Scan(FaBlockToken weapon, EnumDataService enums)
    {
        // Classes without the prefix have a warning of their own, which says that items cannot use them.
        if (AssetReferences.WeaponClass(weapon) is not { } name || !WeaponNames.IsClass(name) || _classes.Contains(name))
            yield break;
        // The items of stock weapons are in items.dat.
        if (!_hasItemData && enums.GetEnum("swgl_weapon_classes")?.Contains(name) == true) yield break;

        yield return new DiagnosticIssue(DiagnosticSeverity.Warning, $"{name} / weaponclass",
            $"No loaded .itm file or items.dat has an item for '{name}'. NPCs can still use the weapon, but maps and the give " +
            $"command cannot refer to it by name. Add an item with the Type IT_WEAPON and the Tag {name}.",
            DiagnosticCodes.NoItemForWeapon, null, DiagnosticFixKind.None, weapon.Key, "weaponclass", null, weapon);
    }

    /// <summary>Reports a new .itm item without a classname. A built-in item keeps the one it has.</summary>
    internal static IEnumerable<DiagnosticIssue> ScanItem(FaBlockToken item, string label, EnumDataService enums)
    {
        string Value(string key) => FaDocument.FindEffective(item.Children, key, true)?.Value.Trim() ?? "";
        string name = Value("itemname");
        if (name.Length == 0 || Value("classname").Length > 0 || enums.GetEnum("item_names")?.Contains(name) != false)
            yield break;
        yield return new DiagnosticIssue(DiagnosticSeverity.Error, $"{label} / classname",
            $"The new item '{name}' needs a classname. Without it, maps cannot use this item or any item loaded after it.",
            DiagnosticCodes.MissingItemClassname, null, DiagnosticFixKind.None, item.Key, "classname", null, item);
    }
}
