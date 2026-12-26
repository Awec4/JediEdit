using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services.Preview;

internal static class ShaderDiagnostics
{
    public static IEnumerable<DiagnosticIssue> Scan(GameEntry entry, FaBlockToken? material, Func<string, AssetSource?> resolveImage)
    {
        if (entry.IsShadowed)
        {
            yield return Warning(entry.DisplayName, entry.DuplicateSummary, material, null);
        }
        foreach (var note in entry.RendererNotes)
        {
            yield return new DiagnosticIssue(note.IsWarning ? DiagnosticSeverity.Warning : DiagnosticSeverity.Information,
                $"{entry.DisplayName} / Rend2", note.Message, null, DiagnosticFixKind.None, material?.Key, null, null,
                material, Related: note.Related);
        }
        if (material == null) yield break;

        foreach (var directive in material.Children.OfType<FaKeyValueToken>())
        {
            if (directive.Key.ToLowerInvariant() is "qer_editorimage" or "q3map_lightimage" &&
                CheckImage(material.Key, material, directive, directive.Value, resolveImage) is { } issue)
                yield return issue;
        }

        int number = 0;
        foreach (var stage in material.Children.OfType<FaBlockToken>().Where(b => b.IsAnonymous))
        {
            string location = $"{material.Key} / Stage {++number}";
            foreach (var directive in stage.Children.OfType<FaKeyValueToken>())
            {
                switch (directive.Key.ToLowerInvariant())
                {
                    case "map":
                    case "clampmap":
                    case "normalmap" or "normalheightmap" or "specmap" or "specularmap" or "rmomap" or "rmosmap"
                        or "ormmap" or "ormsmap" or "moxrmap" or "mosrmap":
                        if (CheckImage(location, stage, directive, directive.Value, resolveImage) is { } issue)
                            yield return issue;
                        break;
                    case "animmap":
                    case "clampanimmap":
                    case "oneshotanimmap":
                        // The first argument is the frame rate, followed by individual image paths.
                        var frames = MaterialCompiler.AnimationArguments(directive.Value).Skip(1);
                        int frame = 0;
                        foreach (var path in frames)
                        {
                            if (CheckImage($"{location} / Frame {++frame}", stage, directive,
                                path, resolveImage) is { } frameIssue)
                                yield return frameIssue;
                        }
                        if (frame == 0)
                            yield return Warning(location, "Animation has no image frames.", stage, directive.Key);
                        break;
                }
            }
        }
    }

    private static DiagnosticIssue? CheckImage(string location, FaBlockToken scope, FaKeyValueToken directive,
        string value, Func<string, AssetSource?> resolveImage)
    {
        string path = value.Trim();
        if (path.StartsWith('$') || path.StartsWith('*')) return null;

        string message;
        try
        {
            if (resolveImage(path) != null) return null;
            message = $"Missing image '{path}'.";
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            message = $"Cannot resolve image '{path}': {ex.Message}";
        }

        return Warning(location, message, scope, directive.Key);
    }

    private static DiagnosticIssue Warning(string location, string message, FaBlockToken? scope, string? key) =>
        new(DiagnosticSeverity.Warning, key == null ? location : $"{location} / {key}", message,
            null, DiagnosticFixKind.None, scope?.Key, key, null, scope);
}
