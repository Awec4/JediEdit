using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal sealed record UsageKey(string Source, string Path, int? Member, AssetStamp Stamp, uint Crc,
    string Mode, GameKind? Game, int TextLimit, int Version = UsageCache.Version);

// Only verified per-input facts are reusable. Every scan rebuilds registrations and incoming edges.
internal sealed class UsageCache
{
    internal const int Version = 2;
    private const int Budget = 32 * 1024 * 1024;
    private static readonly ConditionalWeakTable<GameProfile, UsageCache> Profiles = new();
    internal static UsageCache For(GameProfile profile) => Profiles.GetValue(profile, _ => new());

    internal sealed record Entry(byte[] Data, uint Crc)
    {
        internal AssetUsage.References? Decode()
        {
            if (PayloadCrc32.Append(0, Data) != Crc) return null;
            try { return JsonSerializer.Deserialize<AssetUsage.References>(Data); }
            catch (JsonException) { return null; }
        }
    }

    private volatile Dictionary<UsageKey, Entry> _entries = [];

    internal sealed class Scan(UsageCache owner, bool full)
    {
        private readonly Dictionary<UsageKey, Entry> _previous = full ? [] : owner._entries;
        private readonly Dictionary<UsageKey, Entry> _next = [];
        private int _remaining = Budget;
        internal int Hits { get; private set; }

        internal AssetUsage.References? Get(UsageKey key)
        {
            if (!_previous.TryGetValue(key, out var entry) || entry.Data.Length > _remaining ||
                entry.Decode() is not { } data) return null;
            _next[key] = entry;
            _remaining -= entry.Data.Length;
            Hits++;
            return data;
        }

        internal void Put(UsageKey key, AssetUsage.References data)
        {
            // Large binary inputs can produce many more names than we can retain.
            // Skip serialization when even the unescaped strings would exceed the budget.
            long available = _remaining;
            if (available < 64) return;
            foreach (var pair in data.Literals)
                if ((available -= pair.Key.Length + pair.Value.Length + 20L) < 0) return;
            foreach (var lookup in data.Lookups)
                if ((available -= lookup.Value.Length + 30L) < 0) return;
            var bytes = JsonSerializer.SerializeToUtf8Bytes(data);
            if (bytes.Length > _remaining) return;
            _next[key] = new(bytes, PayloadCrc32.Append(0, bytes));
            _remaining -= bytes.Length;
        }

        internal void Commit() => owner._entries = _next;
    }
}
