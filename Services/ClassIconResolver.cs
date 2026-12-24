using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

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

        if (_profile.Assets.TryGetImageSource(imagePath, out var source))
        {
            if (!string.IsNullOrEmpty(source.ArchivePath) &&
                TryReadArchiveEntry(source.ArchivePath, source.EntryName, out raw))
            {
                extension = Path.GetExtension(source.EntryName);
                resolvedPath = source.EntryName;
                return true;
            }

            if (!string.IsNullOrEmpty(source.LoosePath) && TryReadLooseFile(source.LoosePath, out raw))
            {
                extension = Path.GetExtension(source.LoosePath);
                resolvedPath = source.LoosePath;
                return true;
            }
        }

        foreach (string root in EnumerateLooseRoots(_profile))
        {
            if (TryResolveRelative(root, imagePath, out string loosePath) &&
                TryReadLooseFile(loosePath, out raw))
            {
                extension = Path.GetExtension(loosePath);
                resolvedPath = loosePath;
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<string> EnumerateLooseRoots(GameProfile profile)
    {
        var roots = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string? directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                return;
            }

            string full = Path.GetFullPath(directory);
            if (seen.Add(full))
            {
                roots.Add(full);
            }
        }

        if (!string.IsNullOrWhiteSpace(profile.Settings.GameDirectory))
        {
            Add(profile.Settings.GameDirectory);
        }

        foreach (string loosePath in profile.Settings.LoosePaths)
        {
            Add(Directory.Exists(loosePath) ? loosePath : Path.GetDirectoryName(loosePath));
        }

        foreach (var file in profile.Files)
        {
            if (file.LoosePath != null)
            {
                Add(Path.GetDirectoryName(file.LoosePath));
            }
        }

        return roots;
    }

    private static bool TryResolveRelative(string root, string imagePath, out string resolved)
    {
        resolved = string.Empty;
        if (IsUnsafeImagePath(imagePath))
        {
            return false;
        }

        string relative = imagePath.Replace('\\', '/').Trim().TrimStart('/');
        if (relative.Length == 0 || relative.Split('/').Any(part => part is "" or "." or ".."))
        {
            return false;
        }

        string rootFull;
        try
        {
            rootFull = Path.GetFullPath(root);
        }
        catch (Exception)
        {
            return false;
        }

        string? matched = null;
        bool TryCandidate(string candidate)
        {
            try
            {
                string full = Path.GetFullPath(candidate);
                if (!IsWithinRoot(full, rootFull) || !File.Exists(full))
                {
                    return false;
                }

                matched = full;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        string requestedExt = Path.GetExtension(relative);
        if (ImageExtensions.Contains(requestedExt, StringComparer.OrdinalIgnoreCase) &&
            TryCandidate(Path.Combine(rootFull, relative.Replace('/', Path.DirectorySeparatorChar))))
        {
            resolved = matched!;
            return true;
        }

        foreach (string ext in ImageExtensions)
        {
            if (TryCandidate(Path.Combine(rootFull, (relative + ext).Replace('/', Path.DirectorySeparatorChar))))
            {
                resolved = matched!;
                return true;
            }
        }

        return false;
    }

    private static bool IsUnsafeImagePath(string imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath) || Path.IsPathRooted(imagePath))
        {
            return true;
        }

        string normalized = imagePath.Replace('\\', '/');
        if (normalized.StartsWith("//", StringComparison.Ordinal))
        {
            return true;
        }

        return normalized.Length >= 2 && normalized[1] == ':';
    }

    private static bool IsWithinRoot(string candidate, string root)
    {
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        string rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;
        return candidate.StartsWith(rootWithSeparator, comparison);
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
