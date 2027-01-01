using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Audio;

namespace JediEdit.ViewModels;

public sealed partial class AssetBrowserViewModel
{
    public bool CanFindVariants => Selected is { Deleted: false, IsRoot: false } row && IsSound(row);

    private static bool IsSound(AssetRow row) => EntryPaths.Extension(row.GamePath).ToLowerInvariant() is ".wav" or ".mp3";

    /// <summary>Numbered sounds in the winning copies, starting with the set of the selected one.</summary>
    internal SoundVariantsViewModel FindVariants()
    {
        // The first active row of a path wins.
        var winners = _all.Where(r => !r.Deleted && !r.IsRoot && IsSound(r)).DistinctBy(r => r.GamePath, StringComparer.OrdinalIgnoreCase);
        var selected = Selected;
        var chosen = selected == null ? null : winners.FirstOrDefault(r =>
            r.GamePath.Equals(selected.GamePath, StringComparison.OrdinalIgnoreCase));
        return new(SoundVariants.Group(winners, r => r.GamePath), chosen, Sounds, RenameAll);
    }

    /// <summary>Renames several PK3 members at once, so that they can take each other's names. Each source gets one undo step.</summary>
    private void RenameAll(IReadOnlyList<(AssetRow Row, string Path)> renames, bool stage)
    {
        var rows = renames.Select(r => r.Row).ToHashSet();
        var taken = new List<(string Source, string Path)>();
        var steps = new List<Step>();
        foreach (var (row, name) in renames)
        {
            if (!row.Member.Archived) throw new InvalidOperationException($"{row.GamePath} is a loose file. Only PK3 members can be renamed here.");
            if (row.Deleted || !_all.Contains(row)) throw new InvalidOperationException("An asset changed. Open the variants again.");
            string path = ValidatePath(row.Member.Source, name, rows);
            if (taken.Any(t => SameSource(row, t.Source) && ArchivePaths.Conflicts(t.Path, path)))
                throw new InvalidDataException($"Two files would be named {path}.");
            taken.Add((row.Member.Source, path));
            bool original = !row.IsNew && row.Change?.Payload == null && path == row.Member.GamePath;
            steps.Add(new(row, row.Change, original ? null : (row.Change ?? new AssetEdit(row.Member, path)) with { Destination = path }));
        }
        if (!stage) return;
        var sources = steps.GroupBy(s => s.Row.Member.Source, ProfileSettings.PathComparer).ToArray();
        foreach (var source in sources)
        {
            source.First().Row.Member.Stamp.Verify(source.Key);
            if (PayloadBytes(source) > HistoryLimit)
                throw new InvalidOperationException("These replacements exceed the history limit. Save them first or rename files one by one.");
        }
        foreach (var source in sources) RecordGroup(source.Key, source.ToArray());
        ApplyGroup(steps.Select(s => (s.Row, s.After)).ToArray());
        Status = $"Renamed {steps.Count} sounds. Save to a new file to apply the changes.";
    }
}
