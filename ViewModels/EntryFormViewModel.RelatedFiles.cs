using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

public sealed partial class EntryFormViewModel
{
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

    private List<GameFile> FindSiegeFilesUsing(GameFile targetFile)
    {
        if (_profile == null)
        {
            return [];
        }

        var links = _mapLinks ?? _profile.MapLinks;
        var mapNames = links.MapsUsingFile(targetFile, targetFile.Document);
        if (mapNames.Count == 0)
        {
            return [];
        }

        var wanted = new HashSet<string>(mapNames, StringComparer.OrdinalIgnoreCase);
        var entries = _profile.BuildEntries();
        return entries
            .Where(e => e.Extension.Equals(".siege", StringComparison.OrdinalIgnoreCase) &&
                        wanted.Contains(Path.GetFileNameWithoutExtension(e.File.EntryPath)))
            .OrderBy(e => e.IsShadowed ? 1 : 0)
            .ThenBy(e => e.File.FileName, StringComparer.OrdinalIgnoreCase)
            .GroupBy(e => e.File.NormalizedPath, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First().File)
            .OrderBy(f => f.FileName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private List<GameFile> FindTeamFilesReferencing(GameFile classFile, string extension)
    {
        if (_profile == null)
        {
            return [];
        }

        var aliases = MapLink.FileAliases(classFile, classFile.Document);
        if (aliases.Count == 0)
        {
            return [];
        }

        var entries = _profile.BuildEntries();
        return entries
            .Where(e => e.Extension.Equals(extension, StringComparison.OrdinalIgnoreCase) &&
                        TeamReferencesClass(e.File.Document, aliases))
            .OrderBy(e => e.IsShadowed ? 1 : 0)
            .ThenBy(e => e.File.FileName, StringComparer.OrdinalIgnoreCase)
            .GroupBy(e => e.File.NormalizedPath, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First().File)
            .OrderBy(f => f.FileName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool TeamReferencesClass(FaDocument document, IReadOnlyList<string> aliases)
    {
        static bool Matches(FaKeyValueToken token, IReadOnlyList<string> names)
        {
            string value = token.Value.Trim();
            return value.Length > 0 &&
                   names.Any(name => value.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        var classes = document.Tokens.OfType<FaBlockToken>()
            .FirstOrDefault(b => b.Key.Equals("Classes", StringComparison.OrdinalIgnoreCase));
        if (classes != null &&
            classes.Children.OfType<FaKeyValueToken>().Any(kv =>
                kv.Key.StartsWith("class", StringComparison.OrdinalIgnoreCase) && Matches(kv, aliases)))
        {
            return true;
        }

        foreach (var block in document.Tokens.OfType<FaBlockToken>()
                     .Where(b => b.Key.StartsWith("SubclassesForClass", StringComparison.OrdinalIgnoreCase)))
        {
            if (block.Children.OfType<FaKeyValueToken>().Any(kv =>
                    kv.Key.StartsWith("subclass", StringComparison.OrdinalIgnoreCase) && Matches(kv, aliases)))
            {
                return true;
            }
        }

        return false;
    }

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
