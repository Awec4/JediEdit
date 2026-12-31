using System;
using System.Collections.Generic;
using System.IO;
using JediEdit.Models.Game;

namespace JediEdit.Services.Preview;

public enum TextureUsage
{
    SrgbColor,
    LinearData
}

public sealed record TextureImage(int Width, int Height, ReadOnlyMemory<byte> Rgba);

public sealed record LoadedTexture(TextureImage Image, TextureUsage Usage, AssetSource? Source, string? Diagnostic)
{
    public bool IsFallback => Diagnostic != null;
}

/// <summary>Profile-scoped CPU pixels. Call from a worker before submitting a frame.</summary>
public sealed class TextureLoader
{
    private static readonly string[] Extensions = [".tga", ".jpg", ".jpeg", ".png"];
    internal static readonly TextureImage Missing = new(2, 2, new byte[]
    {
        255, 0, 255, 255, 0, 0, 0, 255,
        0, 0, 0, 255, 255, 0, 255, 255
    });

    private readonly record struct Revision(long Length, DateTime LastWriteUtc);
    private sealed record Entry(Revision Revision, TextureImage Image, LinkedListNode<AssetSource> Node);

    private readonly GameProfile _profile;
    private readonly AssetResolver _resolver;
    private readonly int _budget;
    private readonly object _gate = new();
    private readonly Dictionary<AssetSource, Entry> _cache = new();
    private readonly LinkedList<AssetSource> _recent = new();
    private long _bytes;

    public TextureLoader(GameProfile profile, int byteBudget = 128 * 1024 * 1024)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(byteBudget);
        _profile = profile;
        _resolver = new AssetResolver(profile);
        _budget = byteBudget;
    }

    internal void Invalidate(HashSet<TextureImage> images)
    {
        lock (_gate)
        {
            var node = _recent.First;
            while (node != null)
            {
                var entry = _cache[node.Value];
                node = node.Next;
                if (images.Contains(entry.Image)) Remove(entry);
            }
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _cache.Clear();
            _recent.Clear();
            _bytes = 0;
        }
    }

    public LoadedTexture Load(string gamePath, TextureUsage usage = TextureUsage.SrgbColor)
    {
        AssetSource? source = null;
        try
        {
            lock (_gate)
            {
                source = Resolve(gamePath);
                if (source == null) return new(Missing, usage, null, $"Texture not found: {gamePath}");
                return new(GetImage(source), usage, source, null);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return new(Missing, usage, source, $"{gamePath}: {ex.Message}");
        }
    }

    /// <summary>Probe the same candidates as Load without reading or decoding image bytes.</summary>
    public AssetSource? Resolve(string path) => Resolve(_resolver, path);

    /// <summary>Resolve for many images at once. Use the result for a single scan:
    /// it remembers directory listings and does not notice later file changes.</summary>
    internal Func<string, AssetSource?> CreateScanProbe()
    {
        var resolver = AssetResolver.ForScan(_profile);
        return path => Resolve(resolver, path);
    }

    internal static AssetSource? Resolve(AssetResolver resolver, string path)
    {
        path = AssetIndex.GamePath(path)
            ?? throw new ArgumentException("Expected a relative game path.", nameof(path));
        string ext = Path.GetExtension(path);
        if (ext.Length != 0)
        {
            if (!Array.Exists(Extensions, e => e.Equals(ext, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Unsupported texture format.");
            if (resolver.Resolve(path) is { } exact) return exact;
            path = path[..^ext.Length];
        }

        foreach (string candidate in Extensions)
        {
            if (!candidate.Equals(ext, StringComparison.OrdinalIgnoreCase) &&
                resolver.Resolve(path + candidate) is { } source) return source;
        }

        return null;
    }

    private static Revision GetRevision(AssetSource source)
    {
        var file = new FileInfo(source.ArchivePath ?? source.LoosePath!);
        return new(file.Length, file.LastWriteTimeUtc);
    }

    private TextureImage GetImage(AssetSource source)
    {
        var revision = GetRevision(source);
        if (_cache.TryGetValue(source, out var entry))
        {
            if (entry.Revision == revision)
            {
                _recent.Remove(entry.Node);
                _recent.AddFirst(entry.Node);
                return entry.Image;
            }

            Remove(entry);
        }

        byte[] raw = AssetResolver.ReadSource(source, GameImageDecoder.MaxTextureBytes);
        if (!GameImageDecoder.DecodeTexture(raw, Path.GetExtension(source.EntryName),
                out int width, out int height, out byte[] rgba))
        {
            throw new InvalidDataException($"Invalid or oversized texture '{source.EntryName}'.");
        }

        var image = new TextureImage(width, height, rgba);
        if (rgba.Length > _budget || revision != GetRevision(source)) return image;
        while (_bytes + rgba.Length > _budget || _cache.Count >= 1024)
        {
            Remove(_cache[_recent.Last!.Value]);
        }

        _cache.Add(source, new Entry(revision, image, _recent.AddFirst(source)));
        _bytes += rgba.Length;
        return image;
    }

    private void Remove(Entry entry)
    {
        _recent.Remove(entry.Node);
        _cache.Remove(entry.Node.Value);
        _bytes -= entry.Image.Rgba.Length;
    }
}
