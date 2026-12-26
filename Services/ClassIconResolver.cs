using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;

namespace JediEdit.Services;

public sealed record ResolvedClassIcon(string IconPath, string? ResolvedPath, byte[]? DisplayBytes)
{
    public bool HasIcon => DisplayBytes is { Length: > 0 };

    public static readonly ResolvedClassIcon None = new(string.Empty, null, null);
}

/// <summary>
/// Resolves .mbch/.scl class names to their UI icon: reads uishader from the loaded
/// class file, finds the matching image in a loaded pk3 (or loose game folder),
/// and converts TGA images to displayable PNG bytes.
/// </summary>
public sealed class ClassIconResolver
{
    private const int MaxImageBytes = 16 * 1024 * 1024;
    private static readonly string[] ImageExtensions = [".tga", ".jpg", ".jpeg", ".png", ".pcx", ".bmp"];

    private readonly GameProfile? _profile;
    private readonly object _mapGate = new();
    private readonly Dictionary<string, string> _classToShader = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ResolvedClassIcon> _cache = new(StringComparer.OrdinalIgnoreCase);
    private bool _mapBuilt;

    public ClassIconResolver(GameProfile? profile)
    {
        _profile = profile;
    }

    public ResolvedClassIcon Resolve(string? className)
    {
        string key = className?.Trim() ?? string.Empty;
        if (key.Length == 0 || _profile == null)
        {
            return ResolvedClassIcon.None;
        }

        return _cache.GetOrAdd(key, ResolveCore);
    }

    private ResolvedClassIcon ResolveCore(string className)
    {
        if (!TryGetShader(className, out string shader) || shader.Length == 0)
        {
            return ResolvedClassIcon.None;
        }

        if (!TryLoadImage(shader, out byte[] raw, out string extension, out string? resolvedPath))
        {
            return new ResolvedClassIcon(shader, null, null);
        }

        byte[]? display = GameImageDecoder.ToDisplayBytes(raw, extension);
        return new ResolvedClassIcon(shader, resolvedPath, display);
    }

    private bool TryGetShader(string className, out string shader)
    {
        EnsureClassMap();
        lock (_mapGate)
        {
            return _classToShader.TryGetValue(className, out shader!);
        }
    }

    private void EnsureClassMap()
    {
        if (_mapBuilt)
        {
            return;
        }

        lock (_mapGate)
        {
            if (_mapBuilt)
            {
                return;
            }

            if (_profile != null)
            {
                foreach (var file in _profile.Files)
                {
                    if (!file.Extension.Equals(".mbch", StringComparison.OrdinalIgnoreCase) &&
                        !file.Extension.Equals(".scl", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    try
                    {
                        var block = file.Document.FindBlock("ClassInfo");
                        string? className = block?.Children
                            .OfType<FaKeyValueToken>()
                            .FirstOrDefault(t => t.Key.Equals("name", StringComparison.OrdinalIgnoreCase))
                            ?.Value;
                        string? shader = FindShader(block);
                        if (string.IsNullOrWhiteSpace(shader))
                        {
                            continue;
                        }

                        string stem = Path.GetFileNameWithoutExtension(file.EntryPath);
                        if (!string.IsNullOrWhiteSpace(className))
                        {
                            _classToShader[className.Trim()] = shader.Trim();
                        }

                        if (!_classToShader.ContainsKey(stem))
                        {
                            _classToShader[stem] = shader.Trim();
                        }
                    }
                    catch (Exception)
                    {
                        // A malformed class file must not break the team preview.
                    }
                }
            }

            _mapBuilt = true;
        }
    }

    private static string? FindShader(FaBlockToken? block)
    {
        if (block == null)
        {
            return null;
        }

        var fields = block.Children.OfType<FaKeyValueToken>().ToList();
        string? main = fields.FirstOrDefault(t => t.Key.Equals("uishader", StringComparison.OrdinalIgnoreCase))?.Value;
        if (!string.IsNullOrWhiteSpace(main))
        {
            return main;
        }

        string? best = null;
        int bestIndex = int.MaxValue;
        foreach (var field in fields)
        {
            if (!field.Key.StartsWith("uishader_", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!int.TryParse(field.Key["uishader_".Length..], NumberStyles.None,
                    CultureInfo.InvariantCulture, out int index) ||
                index <= 0 || string.IsNullOrWhiteSpace(field.Value))
            {
                continue;
            }

            if (index < bestIndex)
            {
                bestIndex = index;
                best = field.Value;
            }
        }

        return best;
    }

    private bool TryLoadImage(string imagePath, out byte[] raw, out string extension, out string? resolvedPath)
    {
        raw = [];
        extension = string.Empty;
        resolvedPath = null;

        if (_profile == null)
        {
            return false;
        }

        string? pk3 = _profile.Assets.TryGetImageSource(imagePath, out var source) ? source.ArchivePath : null;
        if (TryLoadLoose(_profile, imagePath, pk3, out raw, out extension, out resolvedPath))
        {
            return true;
        }

        if (pk3 != null && TryReadArchiveEntry(pk3, source.EntryName, out raw))
        {
            extension = Path.GetExtension(source.EntryName);
            resolvedPath = source.EntryName;
            return true;
        }

        // The pk3 copy could not be read, so any loose copy is better than none.
        return pk3 != null && TryLoadLoose(_profile, imagePath, null, out raw, out extension, out resolvedPath);
    }

    /// <summary>Loads the best loose copy. With <paramref name="overPk3"/>, only one the game
    /// prefers over that pk3.</summary>
    private static bool TryLoadLoose(GameProfile profile, string imagePath, string? overPk3,
        out byte[] raw, out string extension, out string? resolvedPath)
    {
        raw = [];
        extension = string.Empty;
        resolvedPath = null;
        if (AssetIndex.GamePath(imagePath.Trim()) is not { } path)
        {
            return false;
        }

        string requested = Path.GetExtension(path);
        bool isImage = ImageExtensions.Contains(requested, StringComparer.OrdinalIgnoreCase);
        string stem = isImage ? path[..^requested.Length] : path;
        var paths = ImageExtensions.Select(ext => stem + ext)
            .OrderByDescending(candidate => candidate.Equals(path, StringComparison.OrdinalIgnoreCase)).ToArray();
        try
        {
            foreach (var copy in AssetResolver.ForScan(profile).LooseCopies(paths, overPk3))
            {
                if (TryReadLooseFile(copy.LoosePath!, out raw))
                {
                    extension = Path.GetExtension(copy.LoosePath!);
                    resolvedPath = copy.LoosePath;
                    return true;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return false;
    }

    private static bool TryReadArchiveEntry(string archivePath, string entryName, out byte[] bytes)
    {
        bytes = [];
        try
        {
            using var archive = ZipFile.OpenRead(archivePath);
            var entry = archive.GetEntry(entryName)
                        ?? archive.Entries.FirstOrDefault(e =>
                            e.FullName.Equals(entryName, StringComparison.OrdinalIgnoreCase));
            if (entry == null || entry.Length > MaxImageBytes)
            {
                return false;
            }

            using var stream = entry.Open();
            using var buffer = new MemoryStream();
            byte[] chunk = new byte[81920];
            int total = 0;
            int read;
            while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
            {
                total += read;
                if (total > MaxImageBytes)
                {
                    return false;
                }

                buffer.Write(chunk, 0, read);
            }

            bytes = buffer.ToArray();
            return bytes.Length > 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool TryReadLooseFile(string path, out byte[] bytes)
    {
        bytes = [];
        try
        {
            if (!File.Exists(path))
            {
                return false;
            }

            var info = new FileInfo(path);
            if (info.Length <= 0 || info.Length > MaxImageBytes)
            {
                return false;
            }

            bytes = File.ReadAllBytes(path);
            return bytes.Length > 0;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
