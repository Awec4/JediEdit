using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.ViewModels;

/// <summary>Describes a save before it happens. The checks mirror those of the asset writer,
/// which still makes the final decision.</summary>
public sealed partial class AssetBrowserViewModel
{
    private const int ListedProblems = 5;

    /// <summary>Reviews saving the selected row's source to <paramref name="target"/>.</summary>
    public AssetReview Review(string target)
    {
        var member = Selected!.Member;
        target = Path.GetFullPath(target);
        var staged = ChangesFor(member.Source).OrderBy(r => r.GamePath, StringComparer.OrdinalIgnoreCase).ToArray();
        var texts = Dirty(member).ToArray();
        var problems = new List<string>();
        if (File.Exists(target)) problems.Add("Choose a new filename. The destination already exists.");
        if (member.Archived && !target.EndsWith(".pk3", StringComparison.OrdinalIgnoreCase))
            problems.Add("Choose a new .pk3 file.");
        if (ChangedOnDisk(member.Stamp, member.Source) is { } changed) problems.Add(changed);

        var conflicts = member.Archived ? OutputConflicts(member.Source, problems) : [];
        var projection = new Projection(this, member, target);
        var rows = new List<AssetReviewRow>();
        foreach (var row in staged)
        {
            string? conflict = conflicts.GetValueOrDefault(row) ??
                (row.Change!.Payload is FileReplacement input ? ChangedOnDisk(input.Stamp, input.Path) : null);
            rows.Add(Describe(row, texts) with { Winners = projection.For(row), Conflict = conflict });
        }
        var preflight = new List<string>();
        rows.AddRange(texts.Select(file => DescribeText(file, member.Source, staged, projection, preflight)));
        problems.AddRange(preflight.Distinct(StringComparer.Ordinal));

        var others = _staged.Where(r => !SameSource(r, member.Source))
            .GroupBy(r => r.Member.Source, ProfileSettings.PathComparer)
            .OrderBy(group => group.Key, ProfileSettings.PathComparer)
            .Select(group => new AssetReviewGroup("Still staged, not saved now", group.Key,
                group.OrderBy(r => r.GamePath, StringComparer.OrdinalIgnoreCase)
                    .Select(r => Describe(r, Dirty(r.Member))).ToArray()))
            .ToArray();

        var saved = new AssetReviewGroup($"Save {rows.Count} change{(rows.Count == 1 ? "" : "s")} to a new file",
            $"{member.Source} → {target}", rows);
        return new(member.Source, target, saved, others, problems, Notes(staged, texts.Length > 0));
    }

    private string Notes(IReadOnlyList<AssetRow> staged, bool hasText)
    {
        string notes = "Winners are a projection: they compare the output with the loaded sources. " +
            "After saving, the staged changes of this source are cleared.";
        if (hasText) notes += " Text edits stay unsaved in the editor.";
        if (staged.Any(r => !r.IsNew && (r.Deleted || Moved(r))))
            notes += _referenceUndo.Any(batch => staged.Contains(batch.Row)) ||
                staged.Any(row => row.Change?.Payload is TextReplacement && row.GamePath.EndsWith(".skin", StringComparison.OrdinalIgnoreCase))
                ? "\nOnly explicitly accepted reference edits are included. Check remaining references before saving."
                : "\nReferences are not rewritten. Omitting an asset does not remove it from other archives.";
        return notes;
    }

    private static bool Moved(AssetRow row) =>
        !row.IsNew && !row.Deleted && !row.GamePath.Equals(row.Member.GamePath, StringComparison.OrdinalIgnoreCase);

    private static AssetReviewRow Describe(AssetRow row, IEnumerable<GameFile> texts)
    {
        var change = row.Change!;
        string operation = row.State + row.PayloadSuffix;
        if (!row.IsNew && row.Member.Index is int index) operation += $" #{index + 1}";
        string? before = row.IsNew ? null : row.Member.SizeText;
        string? after = null;
        if (!row.Deleted)
        {
            // A copy or move without its own bytes takes the unsaved text of the original with it.
            long size = change.Payload?.Length ?? row.Member.Size;
            if (change.Payload == null && texts.FirstOrDefault(f => Edits(f, row)) is { } file) size = file.ComparisonBytes.Length;
            after = $"{size:N0} B";
        }
        return new(operation, change.DuplicatedFrom ?? (row.IsNew ? null : row.Member.GamePath), change.Destination,
            before == null || before == after ? after! : after == null ? $"{before} removed" : $"{before} → {after}",
            change.Payload?.Sha256);
    }

    private static bool Edits(GameFile file, AssetRow row) =>
        file.NormalizedPath.Equals(row.Member.GamePath, StringComparison.OrdinalIgnoreCase);

    private AssetReviewRow DescribeText(GameFile file, string source, IReadOnlyList<AssetRow> staged,
        Projection projection, List<string> preflight)
    {
        string path = file.EntryPath.Replace('\\', '/');
        var related = staged.Where(r => !r.IsNew && Edits(file, r)).ToArray();
        string destination = related.FirstOrDefault()?.Change!.Destination ?? path;
        string? conflict = null;
        if (related.Any(r => r.Deleted || r.Change!.Payload != null))
            conflict = "The member itself is also replaced or deleted.";
        else if (_all.Count(r => !r.IsNew && SameSource(r, source) && Edits(file, r)) > 1)
            conflict = "Several members share this path.";
        else
        {
            byte[]? bytes = null;
            try { bytes = file.ToBytes(); }
            catch (UnsupportedCharacterException ex) { conflict = ex.Message; }
            // The writer runs the same load-blocking preflight over the exact documents
            // going into the output (the file itself, plus any payload-less copies).
            if (bytes != null) AddPreflightProblems(file, source, staged, related, bytes, preflight);
        }
        return new("Unsaved text", path, destination, $"{file.RawBytes.Length:N0} B → {file.ComparisonBytes.Length:N0} B",
            Winners: projection.For(destination), Conflict: conflict, Text: file);
    }

    private void AddPreflightProblems(GameFile file, string source, IReadOnlyList<AssetRow> staged,
        IReadOnlyList<AssetRow> related, byte[] bytes, List<string> problems)
    {
        string original = related.FirstOrDefault()?.Change!.Destination ?? file.EntryPath;
        var outputs = new List<GameFile>
        {
            original == file.EntryPath ? file : new(bytes, original, source, null, file.AddOrder)
        };
        outputs.AddRange(staged.Where(c => c.IsNew && c.Change is { Payload: null, Destination: not null } && Edits(file, c))
            .Select(c => new GameFile(bytes, c.Change!.Destination!, source, null, file.AddOrder)));
        problems.AddRange(SavePreflight.FindBlockingProblems(outputs, _templates));
    }

    private static string? ChangedOnDisk(AssetStamp stamp, string path)
    {
        try
        {
            stamp.Verify(path);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ex.Message;
        }
    }

    /// <summary>Paths the writer would refuse. Registering unchanged members first
    /// attributes a conflict to the change that causes it.</summary>
    private Dictionary<AssetRow, string> OutputConflicts(string source, List<string> problems)
    {
        var conflicts = new Dictionary<AssetRow, string>();
        var untouched = new List<string>();
        var paths = new ArchivePaths();
        foreach (string folder in _directories.GetValueOrDefault(source) ?? []) Register(folder, null);
        foreach (var row in _all.Where(r => SameSource(r, source) && !r.Deleted && !r.IsRoot)
                     .OrderBy(r => r.Change != null))
            Register(row.Change == null ? row.Member.Name : row.GamePath, row);

        problems.AddRange(untouched.Take(ListedProblems));
        if (untouched.Count > ListedProblems)
            problems.Add($"and {untouched.Count - ListedProblems} more unsafe or conflicting paths");
        return conflicts;

        void Register(string name, AssetRow? row)
        {
            try { paths.Register(name); }
            catch (InvalidDataException ex)
            {
                if (row?.Change != null) conflicts[row] = ex.Message;
                else untouched.Add(ex.Message);
            }
        }
    }

    /// <summary>Which copy wins once the output is opened beside the loaded sources. They count as they
    /// are on disk, since staged changes to them are not part of this save.</summary>
    private sealed class Projection
    {
        private readonly ILookup<string, AssetMember> _loaded;
        private readonly HashSet<string> _outputPaths;
        private readonly AssetMember _source;
        private readonly string _target;

        public Projection(AssetBrowserViewModel browser, AssetMember source, string target)
        {
            _source = source;
            _target = target;
            _loaded = browser._all.Where(r => r is { IsNew: false, Member.IsArchiveRoot: false })
                .Select(r => r.Member).ToLookup(m => m.GamePath, StringComparer.OrdinalIgnoreCase);
            // The name chosen for a loose copy decides which path it has in the game.
            _outputPaths = (source.Archived
                ? browser._all.Where(r => SameSource(r, source.Source) && !r.Deleted && !r.IsRoot).Select(r => r.GamePath)
                : [AssetMember.LooseGamePath(target)]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public string For(AssetRow row)
        {
            if (!_source.Archived)
            {
                string path = AssetMember.LooseGamePath(_target);
                return path.Equals(row.GamePath, StringComparison.OrdinalIgnoreCase) ? For(path)
                    : $"The output is {path} in the game.\n{For(path)}\n{For(row.GamePath)}";
            }
            return row.Deleted ? For(row.Member.GamePath) :
                Moved(row) ? $"{For(row.GamePath)}\n{For(row.Member.GamePath)}" : For(row.GamePath);
        }

        public string For(string path)
        {
            var copies = _loaded[path].ToList();
            if (_outputPaths.Contains(path))
                copies.Add(new AssetMember(_target, default, path, 0, _source.Archived ? 0 : null, 0, int.MaxValue));
            string text = $"Projected winner of {path}: {Winner(copies)}";
            // Players usually keep one of the two, so say what the other case leaves.
            return copies.Count > 0 && ProfileSettings.PathComparer.Equals(Best(copies).Source, _source.Source)
                ? $"{text}. Without that source: {Winner(copies.Where(m => !ProfileSettings.PathComparer.Equals(m.Source, _source.Source)).ToList())}"
                : text;
        }

        private static AssetMember Best(List<AssetMember> copies) =>
            copies.Aggregate((best, next) => next.PriorityAgainst(best) > 0 ? next : best);

        private string Winner(List<AssetMember> copies)
        {
            if (copies.Count == 0) return "no loaded copy";
            var best = Best(copies);
            // Archives with one name in different folders have no defined order.
            var tied = copies.Where(m => m.PriorityAgainst(best) == 0).Select(m => Name(m.Source))
                .Distinct(ProfileSettings.PathComparer).ToArray();
            return tied.Length == 1 ? tied[0] : $"undecided between {string.Join(" and ", tied)}";
        }

        private string Name(string path) =>
            ProfileSettings.PathComparer.Equals(path, _target) ? "the output" : path;
    }
}
