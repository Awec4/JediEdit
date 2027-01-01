using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;

namespace JediEdit.Services;

internal sealed record LiteralOccurrence(GameFile File, AssetIdentity Source, int Revision, int Start, int Length,
    string Spelling, string Kind, string GamePath, AssetMember? Winner, IReadOnlyList<AssetMember> Alternatives,
    bool AmbiguousSource, SkinInput? Skin = null, int BlockIndex = -1)
{
    /// <summary>Whether the recorded range still holds the scanned name.</summary>
    internal bool IsCurrent => File.Revision == Revision && File.CurrentText is var text &&
        Start >= 0 && Start <= text.Length - Length && text.AsSpan(Start, Length).SequenceEqual(Spelling);
}

internal sealed record ReferenceGap(AssetIdentity Source, string GamePath, string Reason, int? Start = null,
    string? Kind = null, string? Name = null);

internal sealed record LiteralScan(IReadOnlyList<LiteralOccurrence> Occurrences, IReadOnlyList<ReferenceGap> Gaps);

public sealed partial class ReferenceIndex
{
    // Capture decoded ranges, never byte offsets. An empty scan is not proof that a target is unused.
    internal LiteralScan ScanLiterals(GameProfile profile, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var found = new List<LiteralOccurrence>();
        var gaps = new List<ReferenceGap>();
        var resolver = AssetResolver.ForScan(profile);
        var images = profile.Textures.CreateScanProbe();
        var paths = profile.ArchiveMembers.ToLookup(m => m.GamePath, StringComparer.OrdinalIgnoreCase);
        foreach (var file in profile.Files)
        {
            token.ThrowIfCancellationRequested();
            var id = new AssetIdentity(file.SourcePk3Path ?? file.LoosePath ?? file.EntryPath, file.ArchiveIndex);
            void Gap(string reason, FoundReference? hit = null) => gaps.Add(new(id, file.EntryPath, reason,
                hit?.Start, hit?.Reference.Kind, hit?.Reference.Name));
            if (file.IsUnavailable || !file.IsTextContent)
            {
                Gap(file.UnavailableReason ?? "Unreadable or binary input.");
                continue;
            }
            var template = templates.FindForFile(file.EntryPath, profile.Kind);
            if (template == null)
            {
                Gap("Unsupported format. No field template.");
                continue;
            }
            bool ambiguous = paths[file.EntryPath.Replace('\\', '/')].Count(m =>
                ProfileSettings.PathComparer.Equals(m.Source, id.Source)) > 1;
            int revision = file.Revision;
            string text = file.CurrentText;
            foreach (var hit in ScanAll(file.Extension, template, file.ParseText(text),
                         profile.Kind.TemplateId(), revision, literalPaths: true))
            {
                token.ThrowIfCancellationRequested();
                string kind = hit.Reference.Kind;
                if (kind is not ("sound" or "modelPath" or "model" or "image" or "shader")) continue;
                string spelling = hit.Reference.Name;
                if (kind == "shader")
                {
                    if (profile.Shaders.ResolveReference(spelling) != null)
                    {
                        Gap("Material name resolves indirectly.", hit);
                        continue;
                    }
                    kind = "image";
                }
                string path = spelling.Replace('\\', '/');
                if (path.Length == 0 || path.IndexOfAny(['$', '*', '%', '{', '}', '|', '?']) >= 0 ||
                    (kind is "sound" or "model" or "modelPath" && !path.Contains('/') && !Path.HasExtension(path)) ||
                    AssetIndex.GamePath(path.TrimStart('/')) == null ||
                    hit.Start < 0 || hit.Start > text.Length - hit.Length ||
                    !text.AsSpan(hit.Start, hit.Length).SequenceEqual(spelling))
                {
                    Gap("Dynamic, derived or unlocated name.", hit);
                    continue;
                }

                var source = AssetReferences.FindSource(profile, new(kind, spelling), resolver, images);
                var matches = AssetMember.MatchingMembers(profile, paths, source);
                if (matches.Count == 0) Gap("No readable winner for " + spelling, hit);
                found.Add(new(file, id, revision, hit.Start, hit.Length, spelling, kind,
                    source?.EntryName.Replace('\\', '/') ?? path, matches.LastOrDefault(),
                    matches.SkipLast(1).ToArray(), ambiguous, BlockIndex: hit.BlockIndex));
            }
        }
        return new(found, gaps);
    }

    // Resolve again without reusing per-scan caches. A reload, edit or new overriding package invalidates the proposal.
    internal static bool CanPropose(GameProfile profile, LiteralOccurrence hit,
        ILookup<string, AssetMember>? paths = null)
    {
        if (hit.Winner == null || hit.Alternatives.Count != 0 || hit.AmbiguousSource ||
            (hit.Skin == null && !profile.Files.Contains(hit.File)) || !hit.IsCurrent) return false;
        try
        {
            hit.File.SourceStamp?.Verify(hit.Source.Source);
            if (hit.Skin?.Change?.Payload is FileReplacement replacement) replacement.Stamp.Verify(replacement.Path);
            if (hit.Skin != null && profile.Shaders.ResolveReference(hit.Spelling) != null) return false;
            hit.Winner.Stamp.Verify(hit.Winner.Source);
            var source = AssetReferences.FindSource(profile, new(hit.Kind, hit.Spelling));
            paths ??= profile.ArchiveMembers.ToLookup(m => m.GamePath, StringComparer.OrdinalIgnoreCase);
            if (paths[hit.File.EntryPath.Replace('\\', '/')].Count(m =>
                    ProfileSettings.PathComparer.Equals(m.Source, hit.Source.Source)) > 1) return false;
            var current = AssetMember.MatchingMembers(profile, paths, source);
            return current.Count == 1 && current[0] == hit.Winner;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
