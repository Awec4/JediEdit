using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Models.Fa;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

public sealed partial class EntryFormViewModel
{
    internal Func<EntryFormViewModel, Task>? OpenOrCreateCompanion { get; init; }
    internal Func<AssetReference, GameEntry?>? FindReferenceEntry { get; init; }
    private string? WeaponClass => FindFieldValue("weaponclass")?.Trim();
    public bool ShowCompanion => CompanionLabel != null;

    private GameEntry? FindCompanionSource()
    {
        if (_targetBlock == null || FindReferenceEntry == null) return null;
        string Value(string key) => FindFieldValue(key)?.Trim() ?? "";
        if (_template.Format == "npc")
        {
            string npcClass = Value("class");
            if (npcClass.Length > 0 && !npcClass.Equals("CLASS_VEHICLE", StringComparison.OrdinalIgnoreCase))
                return null;
            string model = Value("playerModel");
            string name = npcClass.Length > 0 && model.Length > 0 ? model : _targetBlock.Key;
            return FindReferenceEntry(new("veh", name));
        }
        // A missing key can inherit a built-in value. A field being cleared must not reuse its old value.
        string? Override(string key) => Value(key) is { Length: > 0 } value ? value :
            FaDocument.FindEffective(_targetBlock.Children, key, true) == null ? null : "";
        if (_template.Format is "itm" or "items" && _profile?.WeaponItems(_enums) is { } items &&
            items.WeaponForItem(Value("itemname"), Override("type"), Override("tag")) is { } weapon)
            return FindReferenceEntry(new(WeaponNames.RefKind, weapon));
        return null;
    }

    internal (GameFile File, int BlockIndex)? CompanionTarget => _template.Format switch
    {
        "veh" when _targetBlock != null && _profile != null => CompanionFile.FindNpc(_profile, _targetBlock.Key),
        "wpn" when WeaponClass is { } name => _profile?.WeaponItems(_enums)?.PickupFor(name),
        "npc" or "itm" or "items" when FindCompanionSource() is { } source => (source.File, source.BlockIndex),
        _ => null
    };

    public string? CompanionLabel
    {
        get
        {
            if (OpenOrCreateCompanion == null || _targetBlock == null) return null;
            return _template.Format switch
            {
                "veh" => CompanionTarget != null ? "Open NPC" : "Create NPC…",
                "wpn" when _profile?.Kind == GameKind.SWGL && CompanionFile.CanCreatePickup(WeaponClass) =>
                    CompanionTarget != null ? "Open ITM" : "Create ITM…",
                "npc" when CompanionTarget != null => "Open VEH",
                "itm" or "items" when CompanionTarget != null => "Open WPN",
                _ => null
            };
        }
    }

    public Task OpenOrCreateCompanionAsync() => OpenOrCreateCompanion?.Invoke(this) ?? Task.CompletedTask;

    /// <summary>The names other files used for this one when its links were last looked up.</summary>
    private IReadOnlyList<string> _linkedAliases = [];

    private void RefreshUsedByMaps()
    {
        _linkedAliases = MapLink.FileAliases(_file, _file.Document);
        UsedByMaps = string.Join(", ", _mapLinks?.MapsUsingFile(_file, _file.Document) ?? []);
    }

    /// <summary>Renaming a class or team changes which files refer to it.</summary>
    private void RefreshLinksAfterRename()
    {
        if (_file.Extension == ".arena" || _template.Format == "bot")
        {
            foreach (var section in Sections) PopulateRelatedFiles(section);
            return;
        }
        if (_linkedAliases.SequenceEqual(MapLink.FileAliases(_file, _file.Document))) return;

        // Renaming a team also changed the links themselves.
        if (_profile != null) _mapLinks = _profile.MapLinks;
        RefreshUsedByMaps();
        foreach (var section in Sections) PopulateRelatedFiles(section);
        RefreshVisibleTabs();
    }

    private void PopulateRelatedFiles(FormSectionViewModel section)
    {
        bool Edits(string extension) => _template.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
        bool Titled(string title) => section.Title.Equals(title, StringComparison.OrdinalIgnoreCase);

        section.RelatedFiles.Clear();
        section.RelatedSiegeFiles.Clear();
        string? teamExtension = Edits(".mbch") ? ".mbtc" : Edits(".scl") ? ".team" : null;
        if (_template.Format == "bot" && _targetBlock != null &&
            section.Fields.Any(f => f.Key.Equals("personality", StringComparison.OrdinalIgnoreCase)))
        {
            section.RelatedHeading = "Winning personality";
            if (FaDocument.FindEffective(_targetBlock.Children, "personality", true) is not { } token ||
                _profile?.BotPersonality(token.Value) is not { } personality) return;
            section.RelatedFiles.Add(new FormRelatedFileViewModel(personality,
                () => _openFile?.Invoke(personality) ?? Task.CompletedTask));
        }
        else if (_template.Format == "jkb")
        {
            section.RelatedHeading = "Return to bot";
        }
        else if (Edits(".arena") && section.Fields.Any(f => f.Key.Equals("map", StringComparison.OrdinalIgnoreCase)) &&
            _targetBlock != null)
        {
            section.RelatedHeading = "Map file";
            if (_profile?.ArenaMap(FaDocument.FindEffective(_targetBlock.Children, "map", true)?.Value) is not { } map)
                return;
            section.RelatedFiles.Add(new FormRelatedFileViewModel(map,
                () => _openFile != null ? _openFile(map) : Task.CompletedTask));
        }
        else if (teamExtension != null && Titled("Identity"))
        {
            PopulateRelatedTeamFiles(section, teamExtension);
            PopulateRelatedSiegeFiles(section);
        }
        else if ((Edits(".mbtc") || Edits(".team")) && Titled("Team"))
        {
            PopulateRelatedSiegeFiles(section);
        }
    }

    private void PopulateRelatedTeamFiles(FormSectionViewModel section, string extension)
    {
        if (_profile == null)
        {
            return;
        }

        foreach (var teamFile in FindTeamFilesReferencing(_file, extension))
        {
            var target = teamFile;
            section.RelatedFiles.Add(new FormRelatedFileViewModel(
                target,
                () => _openFile != null ? _openFile(target) : Task.CompletedTask));
        }
    }

    private void PopulateRelatedSiegeFiles(FormSectionViewModel section)
    {
        if (_profile == null)
        {
            return;
        }

        foreach (var siegeFile in FindSiegeFilesUsing(_file))
        {
            var target = siegeFile;
            section.RelatedSiegeFiles.Add(new FormRelatedFileViewModel(
                target,
                () => _openFile != null ? _openFile(target) : Task.CompletedTask));
        }
    }

    // Forms are built on workers while the user can edit other files, so these lookups must not
    // read documents. GameProfile.BuildEntries does, to compare the contents of duplicates.
    private IReadOnlyList<GameFile> FindSiegeFilesUsing(GameFile targetFile) =>
        _mapLinks?.SiegeFilesFor(_mapLinks.MapsUsingFile(targetFile, targetFile.Document)) ?? [];

    private IReadOnlyList<GameFile> FindTeamFilesReferencing(GameFile classFile, string extension) =>
        _mapLinks?.TeamFilesUsing(MapLink.FileAliases(classFile, classFile.Document), extension) ?? [];

    /// <summary>Opens a class file matching the given class name or alias:
    /// .mbch for MB2 teams, .scl for JA siege teams.</summary>
    public async Task<bool> OpenClassInFormAsync(string? className)
    {
        if (_profile == null || _openFile == null || string.IsNullOrWhiteSpace(className))
        {
            return false;
        }

        string extension = _template.Extensions.Contains(".team", StringComparer.OrdinalIgnoreCase) ||
                           _template.Extensions.Contains(".scl", StringComparer.OrdinalIgnoreCase)
            ? ".scl"
            : ".mbch";
        string target = className.Trim();
        var match = _profile.BuildEntries()
            .Where(e => e.Extension.Equals(extension, StringComparison.OrdinalIgnoreCase) &&
                        ClassFileMatches(e.File, target))
            .OrderBy(e => e.IsShadowed ? 1 : 0)
            .Select(e => e.File)
            .FirstOrDefault();
        if (match == null)
        {
            return false;
        }

        await _openFile(match);
        return true;
    }

    private static bool ClassFileMatches(GameFile file, string className)
    {
        string stem = Path.GetFileNameWithoutExtension(file.FileName);
        if (stem.Equals(className, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        try
        {
            return MapLink.FileAliases(file, file.Document)
                .Any(alias => alias.Equals(className, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception)
        {
            return false;
        }
    }
}
