using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal sealed record SimilarityMatch(GameEntry Entry, double Percent, int Matching, int Changed,
    int Unpaired, bool Equivalent, bool WholeFile)
{
    public string Label => Equivalent ? "Equivalent" : $"{Math.Min(99.9, Math.Floor(Percent * 10) / 10):0.#}% similar";
    public string Reason => $"{Label} · {(WholeFile ? "file" : "entry")} · {Matching} matching, {Changed} changed, {Unpaired} added or missing" +
        (Percent == 100 && !Equivalent ? " · different order" : "");
}

internal sealed class EntrySimilarity
{
    private sealed record Field(string Path, string Value, int Weight);
    private sealed class Print(List<Field> fields)
    {
        public readonly Dictionary<string, Field> Fields = fields.ToDictionary(f => f.Path);
        public readonly int Weight = fields.Sum(f => f.Weight);
        public readonly bool EnoughEvidence = fields.Count >= 4 && fields.Count(IsEvidence) >= 2;
    }

    private static bool IsEvidence(Field field) =>
        field.Weight == 4 && field.Value is not ("" or "=" or "=0" or "=1" or "0" or "1");

    private sealed record Snapshot(int Revision, Print File, Print[] Blocks);
    private readonly ConditionalWeakTable<GameFile, Snapshot> _cache = new();
    private sealed record Input(GameFile File, GameEntry[] Entries, int Revision, Snapshot? Cached, string? Text);
    private sealed record Item(GameEntry Entry, Print Print, bool WholeFile, GameFile ContentKey, bool Shadowed);

    // Capture edits on the UI thread. Workers never traverse the live document.
    public Func<Dictionary<GameEntry, List<SimilarityMatch>>> Prepare(IEnumerable<GameEntry> entries,
        int minimum, CancellationToken token, GameEntry? anchor = null)
    {
        var inputs = entries.Where(e => !e.File.IsUnavailable && !e.File.IsUnloadedBinary)
            .GroupBy(Format).Where(group => group.Skip(1).Any()).SelectMany(group => group)
            .GroupBy(e => e.File).Select(group =>
        {
            var file = group.Key;
            if (!_cache.TryGetValue(file, out var cached) || cached.Revision != file.Revision) cached = null;
            return new Input(file, group.ToArray(), file.Revision, cached, cached == null ? file.EditedText : null);
        }).ToArray();
        var states = inputs.SelectMany(i => i.Entries).ToDictionary(e => e, e => (e.ContentKey, e.IsShadowed));
        return () =>
        {
            var items = new List<Item>();
            foreach (var input in inputs)
            {
                token.ThrowIfCancellationRequested();
                if (!input.File.IsTextContent) continue;
                var snapshot = input.Cached;
                if (snapshot == null)
                {
                    var doc = input.File.ParseCopy(input.Text);
                    var blocks = input.Entries.Any(e => e.BlockIndex >= 0)
                        ? GameEntry.TopLevelBlocks(doc).Select(b => Fingerprint(b.Children, token)).ToArray()
                        : [];
                    snapshot = new(input.Revision, Fingerprint(doc.Tokens, token), blocks);
                    _cache.AddOrUpdate(input.File, snapshot);
                }
                var first = input.Entries[0];
                items.Add(new(first, snapshot.File, true, states[first].ContentKey, states[first].IsShadowed));
                foreach (var entry in input.Entries)
                    if (entry.BlockIndex >= 0 && entry.BlockIndex < snapshot.Blocks.Length)
                        items.Add(new(entry, snapshot.Blocks[entry.BlockIndex], false,
                            states[entry].ContentKey, states[entry].IsShadowed));
            }
            var result = new Dictionary<GameEntry, List<SimilarityMatch>>();
            foreach (var group in items.Where(i => anchor != null || i.Print.EnoughEvidence)
                         .GroupBy(i => (Format(i.Entry), i.WholeFile)))
                Find(group.ToArray(), minimum, anchor, result, token);
            return result;
        };

        static string Format(GameEntry entry) => KnownFormats.HasStructuredDatForm(entry.File.EntryPath)
            ? entry.File.FileName.ToLowerInvariant() : entry.Extension;
    }

    private static Print Fingerprint(List<FaToken> tokens, CancellationToken token)
    {
        List<Field> fields = [];
        Visit(tokens, "");
        return new(fields);

        void Visit(List<FaToken> children, string parent)
        {
            var counts = new Dictionary<string, int>();
            foreach (var child in children)
            {
                token.ThrowIfCancellationRequested();
                if (child.Kind is FaTokenKind.Blank or FaTokenKind.Comment) continue;
                var key = child switch
                {
                    FaKeyValueToken kv => kv.Key,
                    FaBlockToken block => block.Key,
                    FaListToken list => list.Key,
                    _ => ""
                };
                // Keys match case-insensitively, like the parser's own lookups; the
                // occurrence count still separates repeated keys in document order.
                var id = $"{child.Kind}:{key.Length}:{key.ToLowerInvariant()}";
                counts[id] = counts.GetValueOrDefault(id) + 1;
                var path = $"{parent}/{id}:{counts[id]}";
                switch (child)
                {
                    case FaBlockToken block:
                        fields.Add(new(path, block.HeaderValue, 1));
                        Visit(block.Children, path);
                        break;
                    case FaListToken list:
                        fields.Add(new(path, "", 1));
                        Visit(list.Children, path);
                        break;
                    case FaKeyValueToken kv:
                        int weight = key.ToLowerInvariant() is "name" or "description" or "displayname" ? 1 : 4;
                        fields.Add(new(path, kv.HasValue ? "=" + kv.Value : "", weight));
                        break;
                    case FaListItemToken item:
                        fields.Add(new(path, item.Value, 4));
                        break;
                    default:
                        fields.Add(new(path, child.RawText.Trim(), 4));
                        break;
                }
            }
        }
    }

    private static void Find(Item[] items, int minimum, GameEntry? anchor,
        Dictionary<GameEntry, List<SimilarityMatch>> result, CancellationToken token)
    {
        if (items.Length < 2) return;
        var postings = new Dictionary<Field, List<int>>();
        for (int i = 0; i < items.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            foreach (var field in items[i].Print.Fields.Values)
            {
                if (!postings.TryGetValue(field, out var list)) postings[field] = list = [];
                list.Add(i);
            }
        }

        for (int i = 0; i < items.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var left = items[i];
            if (anchor != null && (left.WholeFile ? left.Entry.File != anchor.File : left.Entry != anchor)) continue;
            var seen = new HashSet<int>();
            int remaining = left.Print.Weight;
            // Any qualifying pair must share a field in this rare-first prefix.
            foreach (var field in left.Print.Fields.Values.OrderBy(f => postings[f].Count))
            {
                foreach (int j in postings[field])
                {
                    token.ThrowIfCancellationRequested();
                    if (anchor == null ? j <= i : j == i) continue;
                    var right = items[j];
                    if ((anchor != null && right.Shadowed) || !seen.Add(j)) continue;
                    if (left.Entry.File != right.Entry.File && left.ContentKey == right.ContentKey && anchor == null) continue;
                    if (Math.Min(left.Print.Weight, right.Print.Weight) * 100d <
                        minimum * (double)Math.Max(left.Print.Weight, right.Print.Weight)) continue;
                    var match = Compare(left.Print, right, minimum, anchor == null);
                    if (match == null) continue;
                    Add(anchor ?? left.Entry, match);
                    if (anchor == null) Add(right.Entry, match with { Entry = left.Entry });
                }
                remaining -= field.Weight;
                if (remaining * 100d < minimum * (double)left.Print.Weight) break;
            }
        }

        void Add(GameEntry entry, SimilarityMatch match)
        {
            if (!result.TryGetValue(entry, out var matches)) result[entry] = matches = [];
            matches.Add(match);
        }
    }

    private static SimilarityMatch? Compare(Print left, Item other, int minimum, bool automatic)
    {
        var right = other.Print;
        int union = right.Weight, shared = 0, matching = 0, changed = 0, evidence = 0;
        foreach (var field in left.Fields.Values)
        {
            if (!right.Fields.TryGetValue(field.Path, out var candidate)) union += field.Weight;
            else if (candidate.Value != field.Value) changed++;
            else
            {
                matching++;
                shared += field.Weight;
                if (IsEvidence(field)) evidence++;
            }
        }
        if (automatic && (matching < 4 || evidence < 2)) return null;
        double percent = 100d * shared / union;
        if (percent < minimum) return null;
        int unpaired = left.Fields.Count + right.Fields.Count - 2 * (matching + changed);
        return new(other.Entry, percent, matching, changed, unpaired,
            shared == union && left.Fields.Values.SequenceEqual(right.Fields.Values), other.WholeFile);
    }
}
