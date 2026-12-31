using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal enum Verdict { Good, Bad, Unknown }
internal sealed record PackageChoice(string Path, bool Always = false, string Group = "");

/// <summary>Replay ddmin with cached answers. Back invalidates only the answer being corrected.</summary>
internal sealed class ConflictSearch
{
    private readonly PackageChoice[] _packages;
    private readonly int[] _groups;
    private readonly Dictionary<string, Verdict> _answers = [];
    private readonly Stack<string> _history = [];
    private string _key = "";
    internal string[] Current { get; private set; } = [];
    internal bool Finished { get; private set; }
    internal bool Found { get; private set; }
    internal bool CanGoBack => _history.Count > 0;
    internal bool Uncertain => _answers.ContainsValue(Verdict.Unknown);

    internal ConflictSearch(GameProfile profile, PackageChoice[] packages)
    {
        if (profile.Files.Any(f => f.HasPendingEdits))
            throw new InvalidOperationException("Save or revert unsaved edits before starting a conflict search.");
        _packages = packages;
        _groups = packages.Select((p, i) => p.Always ? -1 : string.IsNullOrWhiteSpace(p.Group) ? i :
            Array.FindIndex(packages, q => !q.Always &&
                q.Group.Trim().Equals(p.Group.Trim(), StringComparison.OrdinalIgnoreCase))).ToArray();
        Advance();
    }

    internal void Answer(Verdict answer)
    {
        if (Finished) throw new InvalidOperationException("Search finished.");
        _answers.Add(_key, answer);
        _history.Push(_key);
        Advance();
    }

    internal void Back()
    {
        if (_history.TryPop(out string? key)) _answers.Remove(key);
        Advance();
    }

    private Verdict? Ask(int[] groups)
    {
        _key = string.Join(",", groups);
        if (_answers.TryGetValue(_key, out var answer)) return answer;
        Current = Paths(groups);
        return null;
    }

    private string[] Paths(int[] groups) => _packages.Where((_, i) => _groups[i] < 0 || groups.Contains(_groups[i]))
        .Select(p => p.Path).ToArray();

    private void Advance()
    {
        Finished = Found = false;
        int[] best = _groups.Where(i => i >= 0).Distinct().ToArray();
        if (Ask(best) is not { } initial) return;
        if (initial != Verdict.Bad) { Finished = true; return; }
        if (Ask([]) is not { } baseline) return;
        if (baseline == Verdict.Bad) best = [];
        int parts = 2;
        while (best.Length > 1)
        {
            var chunks = best.Chunk((best.Length + parts - 1) / parts).ToArray();
            bool reduced = false;
            foreach (var trial in chunks.Concat(chunks.Select(chunk => best.Except(chunk).ToArray())))
            {
                if (Ask(trial) is not { } result) return;
                if (result != Verdict.Bad) continue;
                best = trial;
                parts = Math.Max(2, parts - 1);
                reduced = true;
                break;
            }
            if (reduced) continue;
            if (parts >= best.Length) break;
            parts = Math.Min(best.Length, parts * 2);
        }
        Current = Paths(best);
        Finished = Found = true;
    }

    internal GameProfile Load(ProfileSettings source, out List<string> failures, FileSizeLimits? limits = null)
    {
        var trial = new GameProfile(new ProfileSettings
        {
            Name = "Conflict search", Kind = source.Kind, GameDirectory = source.GameDirectory,
            Pk3Paths = Current.ToList(), LoosePaths = source.LoosePaths.ToList()
        });
        failures = new ProfileLoader(limits).LoadSavedPaths(trial);
        return trial;
    }
}
