using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Game;

namespace JediEdit.Services;

/// <summary>The save-time gate shared by ordinary Save and mixed asset saves: the exact
/// pending editor documents about to be written must not crash the game or lose
/// characters. Ordinary diagnostic errors are not included here; callers confirm those
/// with the user before writing.</summary>
internal static class SavePreflight
{
    internal static List<string> FindBlockingProblems(IEnumerable<GameFile> files, TemplateService templates)
    {
        var list = files.ToList();
        return list
            .Select(f => (File: f, Template: templates.FindForFile(f.EntryPath)))
            .Where(f => f.Template != null)
            .SelectMany(f => LoadErrorCheck.Find(f.File.Document, f.Template!)
                .Select(i => $"{f.File.FileName} - {i.Field} ({i.Code}): {i.Message}"))
            .Concat(list.Select(f => (File: f, Problem: f.UnsupportedCharacter()))
                .Where(f => f.Problem != null)
                .Select(f => $"{f.File.FileName} - {f.Problem}"))
            .ToList();
    }

    internal static string FormatErrorCounts(IReadOnlyList<(GameFile File, int Count)> errors)
    {
        const int shown = 8;
        string more = errors.Count > shown ? $"\n...and {errors.Count - shown} more." : string.Empty;
        return string.Join("\n", errors.Take(shown).Select(f => $"{f.File.FileName}: {f.Count}")) + more;
    }

    internal static string FormatBlockingProblems(IReadOnlyList<string> problems)
    {
        const int shown = 8;
        string more = problems.Count > shown ? $"\n\n...and {problems.Count - shown} more." : string.Empty;
        return "Fix these problems first. Nothing was saved.\n\n" +
            string.Join("\n\n", problems.Take(shown)) + more;
    }
}
