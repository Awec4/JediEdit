using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;

namespace JediEdit.Services;

// Each validation gets its own dependency indexes. Never install proposed files
// in the saved profile or cache a result that depends on a previous proposal.
internal static class McpDependencies
{
    internal static bool NeedsProfile(GameFile file, GameKind game) =>
        file.IsMaterialFile || EffectDependencies.IsSource(file) || file.Extension == ".veh" ||
        (game == GameKind.SWGL && file.Extension == ".wpn");

    internal static IEnumerable<(GameFile File, DiagnosticIssue Issue)> Scan(
        GameProfile profile, TemplateService templates, IReadOnlyList<GameFile> package)
    {
        var enums = templates.Enums.ForGame(profile.Kind);
        var materials = package.Where(f => f.IsMaterialFile).ToList();
        var shaders = profile.Shaders;
        if (materials.Count > 0)
        {
            // A replacement masks the entire old shader file, including removed definitions.
            var paths = materials.Select(f => f.NormalizedPath).ToHashSet(StringComparer.Ordinal);
            shaders = ShaderResolver.Snapshot(materials.Concat(profile.Files.Where(f =>
                f.IsMaterialFile && !paths.Contains(f.NormalizedPath))));
            var images = profile.Textures.CreateScanProbe();
            foreach (var file in materials)
            {
                var blocks = GameEntry.TopLevelBlocks(file.Document);
                foreach (var entry in shaders.EntriesFor(file))
                {
                    entry.RendererNotes = shaders.CompareRenderers(entry);
                    foreach (var issue in ShaderDiagnostics.Scan(entry, entry.ResolveBlock(blocks), images))
                        yield return (file, issue);
                }
            }
        }

        EffectDependencies? effects = null;
        WeaponItems? items = null;
        var vehicles = new VehicleDiagnostics(profile);
        foreach (var file in package)
        {
            if (EffectDependencies.IsSource(file))
            {
                effects ??= new EffectDependencies(profile, templates, new(), package, shaders.Names);
                foreach (var issue in effects.Scan(file, file.Document))
                    yield return (file, issue);
            }
            else if (file.Extension == ".veh")
            {
                foreach (var block in GameEntry.TopLevelBlocks(file.Document))
                foreach (var issue in vehicles.Scan(block))
                    yield return (file, issue);
            }
            else if (file.Extension == ".wpn" && profile.Kind == GameKind.SWGL)
            {
                if (items == null)
                {
                    var proposed = package.Where(WeaponItems.IsSource).ToList();
                    var names = proposed.Select(f => f.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    items = new WeaponItems(proposed.Concat(profile.Files.Where(f =>
                        WeaponItems.IsSource(f) && !names.Contains(f.FileName))), enums);
                }
                foreach (var block in GameEntry.TopLevelBlocks(file.Document))
                foreach (var issue in items.Scan(block, enums))
                    yield return (file, issue);
            }
        }
    }
}
