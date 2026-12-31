using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

internal sealed class GlaCache
{
    private sealed record Entry(long Length, DateTime Modified, GlaAnimation Animation);
    private ConcurrentDictionary<AssetSource, Entry>? _entries;

    // In-flight reads can only populate the old profile snapshot.
    public void Clear() => Interlocked.Exchange(ref _entries, null);

    public GlaAnimation Load(AssetResolver resolver, GlmModel mesh, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var entries = LazyInitializer.EnsureInitialized(ref _entries);
        string path = mesh.GlaPath;
        var source = resolver.Resolve(path) ?? throw new FileNotFoundException($"GLA not found: {path}", path);
        var file = new FileInfo(source.ArchivePath ?? source.LoosePath!);
        long length = file.Length;
        var modified = file.LastWriteTimeUtc;
        if (!entries.TryGetValue(source, out var entry) || entry.Length != length || entry.Modified != modified)
        {
            var bytes = AssetResolver.ReadSource(source, AssetResolver.MaxAssetBytes, token);
            var loaded = new Entry(length, modified, GlaReader.ReadOwned(bytes, token));
            entry = entries.AddOrUpdate(source, loaded, (_, current) =>
                current.Length == length && current.Modified == modified ? current : loaded);
        }
        if (entry.Animation.Bones.Length != mesh.BoneCount)
            throw ModelValidation.Invalid("GLA bone count", 84, entry.Animation.Bones.Length, $"{mesh.BoneCount} to match GLM");
        return entry.Animation;
    }
}
