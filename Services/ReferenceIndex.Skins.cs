using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;

namespace JediEdit.Services;

internal sealed record SkinInput(AssetMember Member, string Path, AssetEdit? Change, bool Ambiguous);

public sealed partial class ReferenceIndex
{
    internal static LiteralScan ScanSkinLiterals(GameProfile profile, IReadOnlyList<SkinInput> inputs,
        int limit, CancellationToken token, AssetMember? target = null)
    {
        token.ThrowIfCancellationRequested();
        if (inputs.Count == 0) return new([], []);
        var hits = new List<LiteralOccurrence>();
        var gaps = new List<ReferenceGap>();
        var paths = profile.ArchiveMembers.ToLookup(m => m.GamePath, StringComparer.OrdinalIgnoreCase);
        var images = profile.Textures.CreateScanProbe();
        foreach (var group in inputs.GroupBy(i => i.Member.Source, ProfileSettings.PathComparer))
        {
            token.ThrowIfCancellationRequested();
            ZipArchive? archive = null;
            try
            {
                foreach (var input in group)
                {
                    token.ThrowIfCancellationRequested();
                    var member = input.Member;
                    var id = new AssetIdentity(member.Source, member.Index);
                    try
                    {
                        if (member.Archived && input.Change?.Payload == null) archive ??= ZipFile.OpenRead(group.Key);
                        var bytes = SaveService.ReadMember(member, input.Change?.Payload, limit, token, archive);
                        var file = new GameFile(bytes, input.Path, member.Archived ? member.Source : null,
                            member.Archived ? null : member.Source, 0) { ArchiveIndex = member.Index, SourceStamp = member.Stamp };
                        if (!file.IsTextContent) throw new InvalidDataException("Binary skin.");
                        int offset = 0;
                        foreach (var line in file.Document.Tokens)
                        {
                            token.ThrowIfCancellationRequested();
                            string raw = line.RawText;
                            int start = offset;
                            offset += raw.Length;
                            if (line is FaBlankToken or FaCommentToken) continue;
                            if (SkinResolver.Mapping(raw) is not { } mapping)
                            {
                                gaps.Add(new(id, input.Path, "Unrecognized skin mapping.", start));
                                continue;
                            }
                            string spelling = mapping.Material;
                            if (SkinResolver.IsHidden(spelling) ||
                                mapping.Surface.StartsWith("tag_", StringComparison.OrdinalIgnoreCase)) continue;
                            start += mapping.Start;
                            if (mapping.Surface.Length == 0 || spelling.IndexOfAny(['"', ',', '*', '$', '%', '|', '?']) >= 0 ||
                                AssetIndex.GamePath(spelling.TrimStart('/', '\\')) == null ||
                                profile.Shaders.ResolveReference(spelling) != null)
                            {
                                gaps.Add(new(id, input.Path, "Indirect or invalid material.", start));
                                continue;
                            }
                            var source = AssetReferences.FindSource(profile, new("image", spelling), images: images);
                            var matches = AssetMember.MatchingMembers(profile, paths, source);
                            if (matches.Count == 0) gaps.Add(new(id, input.Path, "Unresolved material " + spelling, start));
                            if (target != null && !matches.Contains(target)) continue;
                            hits.Add(new(file, id, file.Revision, start, spelling.Length, spelling, "image",
                                source?.EntryName.Replace('\\', '/') ?? spelling, matches.LastOrDefault(),
                                matches.SkipLast(1).ToArray(), input.Ambiguous, input));
                        }
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
                    {
                        gaps.Add(new(id, input.Path, ex.Message));
                    }
                }
            }
            finally { archive?.Dispose(); }
        }
        return new(hits, gaps);
    }
}
