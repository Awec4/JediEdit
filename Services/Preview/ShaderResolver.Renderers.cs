using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Rendering;

namespace JediEdit.Services.Preview;

/// <summary>What one renderer does differently with an entry, and the entry it uses or replaces.</summary>
internal sealed record RendererNote(bool IsWarning, string Code, string Message, GameEntry? Related);

public sealed partial class ShaderResolver
{
    /// <summary>Compares the definitions Classic and Rend2 use. This reads documents that the user can
    /// edit, so call it on the UI thread or while loading. Workers can read the result.</summary>
    internal IReadOnlyList<RendererNote> CompareRenderers(GameEntry entry)
    {
        var index = Current;
        // Without its text there is nothing to compare; the row reports the load failure.
        if (entry.IsShadowed || entry.File.IsUnavailable) return [];
        return entry.Extension == ".mtr" ? DescribeMaterial(index, entry).ToList()
            : index.Replacements.Count > 0 ? DescribeShader(index, entry).ToList() : [];
    }

    private static IEnumerable<RendererNote> DescribeShader(Index index, GameEntry entry)
    {
        var replacement = index.Replacements.GetValueOrDefault(entry.File);
        if (replacement is { IsUnavailable: true })
        {
            yield return new(true, DiagnosticCodes.RendererUsesDifferentDefinition, $"Rend2 reads {Describe(replacement)} instead of this file, " +
                $"but its text was not loaded: {replacement.UnavailableReason}.", index.Rows[replacement][0]);
            yield break;
        }

        if (entry.BlockPath == null)
        {
            if (replacement != null)
                yield return new(false, DiagnosticCodes.RendererUsesDifferentDefinition, $"Rend2 reads {Describe(replacement)} instead of this file.", index.Rows[replacement][0]);
            yield break;
        }

        var used = index.Rend2.GetValueOrDefault(Normalize(entry.BlockPath));
        if (used != null && IsSame(used, entry)) yield break;
        if (used != null)
        {
            yield return new(false, DiagnosticCodes.RendererUsesDifferentDefinition, $"Rend2 uses the definition in {Describe(used.File)}. {Difference(entry, used)}", used);
        }
        else if (replacement != null)
        {
            yield return new(true, DiagnosticCodes.RendererNoDefinition, $"Rend2 has no definition for this material. {Describe(replacement)} replaces " +
                "this whole file and omits it.", index.Rows[replacement][0]);
        }
    }

    private static IEnumerable<RendererNote> DescribeMaterial(Index index, GameEntry entry)
    {
        if (!index.Shaders.TryGetValue(entry.File.NormalizedPath, out var original))
        {
            yield return new(true, DiagnosticCodes.Rend2IgnoresMtrLocation, "Rend2 does not load this file, because it only looks for .mtr files next to a " +
                $".shader file. Expected {Path.ChangeExtension(entry.File.EntryPath, ".shader")}.", null);
            yield break;
        }

        var originalRows = index.Rows[original];
        if (index.Replacements.GetValueOrDefault(original) != entry.File)
        {
            yield return new(false, DiagnosticCodes.RendererUsesDifferentDefinition, $"This file is empty, so Rend2 reads {Describe(original)}.", originalRows[0]);
            yield break;
        }

        if (entry.BlockPath != null)
        {
            var classic = index.Winners.GetValueOrDefault(Normalize(entry.BlockPath));
            yield return classic == null
                ? new(false, DiagnosticCodes.RendererOnlyDefinition, "Only Rend2 defines this material. Classic and Vulkan do not.", null)
                : new(false, DiagnosticCodes.RendererUsesDifferentDefinition, $"Classic and Vulkan use the definition in {Describe(classic.File)}. " +
                    Difference(classic, entry), classic);
        }

        var names = Names(index.Rows[entry.File]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var omitted = Names(originalRows).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(name => !names.Contains(name)).ToList();
        if (omitted.Count > 0)
        {
            yield return new(false, DiagnosticCodes.ReplacementOmitsDefinitions, $"This file replaces all of {Describe(original)} and omits {omitted.Count} " +
                $"material{(omitted.Count == 1 ? "" : "s")}: {string.Join(", ", omitted)}.",
                originalRows.First(row => row.BlockPath != null && Normalize(row.BlockPath) == omitted[0]));
        }

        static IEnumerable<string> Names(IEnumerable<GameEntry> rows) =>
            rows.Where(row => row.BlockPath != null).Select(row => Normalize(row.BlockPath!));
    }

    internal static string Describe(GameFile file) => $"{file.EntryPath} ({file.OriginDescription})";

    // An edit can rebuild the index while the grid still holds the previous entries.
    internal static bool IsSame(GameEntry a, GameEntry b) => a.File == b.File && a.BlockIndex == b.BlockIndex;

    private static string Difference(GameEntry classic, GameEntry rend2)
    {
        if (classic.ResolveBlock() is not { } before || rend2.ResolveBlock() is not { } after) return string.Empty;
        if (Content(before).SequenceEqual(Content(after))) return "Both definitions have the same content.";

        var changes = new List<string>();
        var old = Stages(before);
        var stages = Stages(after);
        if (!Content(before, stages: false).SequenceEqual(Content(after, stages: false))) changes.Add("global properties changed");
        var changed = Enumerable.Range(0, Math.Min(old.Count, stages.Count))
            .Where(i => !Content(old[i]).SequenceEqual(Content(stages[i]))).Select(i => i + 1).ToList();
        if (changed.Count > 0) changes.Add($"stage{(changed.Count == 1 ? "" : "s")} {string.Join(", ", changed)} changed");
        int extra = stages.Count - old.Count;
        if (extra != 0) changes.Add($"{Math.Abs(extra)} stage{(Math.Abs(extra) == 1 ? "" : "s")} {(extra > 0 ? "added" : "removed")}");
        return $"In Rend2: {(changes.Count == 0 ? "directives in a different order" : string.Join(", ", changes))}.";
    }

    private static List<FaBlockToken> Stages(FaBlockToken material) =>
        material.Children.OfType<FaBlockToken>().Where(block => block.IsAnonymous).ToList();

    /// <summary>The words the game reads, without comments, layout and letter case.</summary>
    private static IEnumerable<string> Content(FaBlockToken block, bool stages = true)
    {
        foreach (var child in block.Children)
        {
            if (child is FaKeyValueToken directive)
            {
                yield return directive.Key.ToLowerInvariant();
                foreach (string word in directive.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                    yield return word.ToLowerInvariant();
                yield return "\n";
            }
            else if (child is FaBlockToken nested && (stages || !nested.IsAnonymous))
            {
                yield return nested.Key.ToLowerInvariant() + "{";
                foreach (string word in Content(nested)) yield return word;
                yield return "}";
            }
        }
    }
}
