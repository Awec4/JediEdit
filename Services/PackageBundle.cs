using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;

namespace JediEdit.Services;

internal sealed record BundleMember(string Path, int Bytes, string Source, string? ReferencedBy)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Description => ReferencedBy == null ? $"{Bytes:N0} bytes · Selected file"
        : $"{Bytes:N0} bytes · {Source} · Referenced by {ReferencedBy}";
}

/// <summary>One immutable set of output bytes after planning. The desktop writes exactly what it reviewed.</summary>
internal sealed class PackageBundle
{
    private const long MaxBytes = 512L * 1024 * 1024;
    private readonly Dictionary<string, byte[]> _payload = new(StringComparer.OrdinalIgnoreCase);
    private readonly ArchivePaths _paths = new();
    private readonly Queue<(string Path, GameFile File)> _queue = new();
    private readonly GameProfile _profile;
    private readonly CancellationToken _cancellation;
    private readonly TemplateService _templates;
    private readonly AssetResolver _resolver;
    private readonly Func<string, AssetSource?> _images;
    private readonly List<GameFile> _roots;
    private readonly Dictionary<string, List<GameEntry>> _entries = new();
    private readonly Lazy<ShaderResolver> _shaders;
    private readonly Lazy<WeaponItems> _items;
    private readonly Dictionary<string, GameFile> _active;
    private readonly Dictionary<(string Archive, string Name), AssetMember> _members = new();
    private readonly Dictionary<string, ZipArchive> _archives = new(ProfileSettings.PathComparer);
    internal List<BundleMember> Members { get; } = [];
    internal string RootHash => Convert.ToHexString(SHA256.HashData(_payload[Members[0].Path]));
    internal List<string> Missing { get; } = [];
    private void MissingReference(string message)
    {
        Missing.Add(message);
        Warnings.Add(message);
    }

    internal List<string> Warnings { get; } = [];
    internal List<GameFile> TextFiles { get; } = [];
    internal long TotalBytes { get; private set; }

    /// <summary>Identifies the reviewed bytes and the PK3 name, which ranks the shaders in it.</summary>
    internal string ContentId(string filename)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        // Neither the game nor Windows distinguishes case in the name.
        hash.AppendData(Encoding.UTF8.GetBytes(filename.ToUpperInvariant() + "\0"));
        foreach (var (path, bytes) in _payload.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(path + "\0"));
            hash.AppendData(SHA256.HashData(bytes));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    internal static string GamePath(GameFile file, ProfileSettings? settings = null)
    {
        if (file.LoosePath is not { } path) return file.EntryPath.Replace('\\', '/');
        if (DefaultFolder(file) is not { } folder) return LooseGamePath(path, settings);
        string top = folder[..(folder.IndexOf('/') + 1)];
        return Pk3Ordering.GameFolders(path).Select(root => Below(root, path))
            .LastOrDefault(p => p.StartsWith(top, StringComparison.OrdinalIgnoreCase)) ?? folder + file.FileName;
    }

    /// <summary>The path below the game folder. Folders above and below it can have asset names too, e.g.
    /// C:/models/MBII/scripts/ui/a.cfg, so a folder known to hold the game comes first.</summary>
    private static string LooseGamePath(string path, ProfileSettings? settings)
    {
        var roots = Pk3Ordering.GameFolders(path).ToList();
        var known = (settings?.Pk3Paths ?? []).Select(Path.GetDirectoryName).Append(settings?.GameDirectory)
            .Where(folder => !string.IsNullOrWhiteSpace(folder))
            .Select(folder => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder!)))
            .ToHashSet(ProfileSettings.PathComparer);
        string? game = roots.LastOrDefault(root => Pk3Ordering.IsGameFolderName(root) || known.Contains(root))
            // An asset folder such as scripts in scripts/ui is not a game folder itself.
            ?? roots.LastOrDefault(root => !Pk3Ordering.IsAssetFolderName(root)) ?? roots.LastOrDefault();
        return game == null ? Path.GetFileName(path) : Below(game, path);
    }

    private static string Below(string root, string path) => path[(root.Length + 1)..].Replace('\\', '/');

    /// <summary>Where the game looks for this format, or null when the file alone does not show it.</summary>
    private static string? DefaultFolder(GameFile file) => file.Extension switch
    {
        ".efx" => "effects/",
        ".shader" or ".mtr" => "shaders/",
        ".sab" => "ext_data/sabers/",
        ".npc" => "ext_data/npcs/",
        ".veh" => "ext_data/vehicles/",
        ".vwp" => "ext_data/vehicles/weapons/",
        ".mbch" => "ext_data/mb2/character/",
        ".mbtc" => "ext_data/mb2/teamconfig/",
        ".scl" => "ext_data/siege/classes/",
        ".team" => "ext_data/siege/teams/",
        ".siege" or ".ent" => "maps/",
        ".jkb" => "botfiles/",
        ".itm" or ".wpn" => "ext_data/",
        ".dat" when KnownFormats.HasStructuredDatForm(file.FileName) => "ext_data/",
        _ => null
    };

    private PackageBundle(GameProfile profile, TemplateService templates, List<GameFile> roots, bool includeDependencies,
        CancellationToken cancellation, AssetSource? model = null)
    {
        cancellation.ThrowIfCancellationRequested();
        _cancellation = cancellation;
        _profile = profile;
        _templates = templates;
        _resolver = AssetResolver.ForScan(profile);
        _images = profile.Textures.CreateScanProbe();
        _roots = roots;
        _active = new(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            string path = ArchivePaths.Destination(GamePath(root));
            _active.Add(path, root);
            AddText(root, path, null);
        }

        _shaders = new(() => ShaderResolver.Snapshot(_active.Values.Where(f => f.IsMaterialFile)));
        _items = new(() => new WeaponItems(_active.Values.Where(WeaponItems.IsSource), templates.Enums.ForGame(profile.Kind)));
        cancellation.ThrowIfCancellationRequested();
        if (!includeDependencies) return;
        foreach (var copies in profile.Files.GroupBy(f => GamePath(f, profile.Settings), StringComparer.OrdinalIgnoreCase))
            _active.TryAdd(copies.Key, DuplicateResolver.Winner(copies)!);
        foreach (var member in profile.ArchiveMembers)
            if (!member.IsDirectory && !member.IsArchiveRoot) _members[(member.Source, member.Name)] = member;

        // Reserve all explicit paths first. Visiting each destination once terminates cycles.
        try
        {
            if (model != null) IncludeSource("Selected model", model);
            while (_queue.TryDequeue(out var next)) Follow(next.Path, next.File);
            cancellation.ThrowIfCancellationRequested();
        }
        finally
        {
            foreach (var archive in _archives.Values) archive.Dispose();
            _archives.Clear();
        }
    }

    internal static PackageBundle PlanModel(GameProfile profile, TemplateService templates, AssetSource model) =>
        new(profile, templates, [], true, default, model);

    internal static PackageBundle Plan(GameProfile profile, TemplateService templates,
        IEnumerable<GameFile> roots, bool includeDependencies, CancellationToken cancellation = default) =>
        new(profile, templates, roots.ToList(), includeDependencies, cancellation);

    internal void Save(string target, CancellationToken token = default, IProgress<ArchiveProgress>? progress = null) =>
        SaveService.SaveNewPackage(target, _payload, token, progress);

    internal void SaveMerged(PackageMerge merge, string target, CancellationToken token = default,
        IProgress<ArchiveProgress>? progress = null) =>
        SaveService.SaveMergedPackage(merge, target, _payload, token, progress);

    private static string FolderTarget(string folder, string path)
    {
        // Never follow an existing link out of the chosen folder.
        string current = folder;
        foreach (string part in ArchivePaths.Destination(path).Split('/'))
        {
            current = Path.Combine(current, part);
            if (new DirectoryInfo(current).LinkTarget != null || File.Exists(current))
                throw new IOException($"Choose another folder. A file or link already exists at {current}.");
        }
        if (Directory.Exists(current)) throw new IOException($"A directory already exists at {current}.");
        return current;
    }

    internal List<string> FolderConflicts(string folder, CancellationToken token)
    {
        var conflicts = new List<string>();
        foreach (string path in _payload.Keys)
        {
            token.ThrowIfCancellationRequested();
            try { FolderTarget(folder, path); }
            catch (IOException) { conflicts.Add(path); }
        }
        return conflicts;
    }

    internal void SaveFolder(string folder)
    {
        foreach (string path in _payload.Keys) FolderTarget(folder, path);
        int written = 0;
        try
        {
            foreach (var (path, bytes) in _payload)
            {
                string target = FolderTarget(folder, path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                SaveService.WriteAtomically(target, false, temp => File.WriteAllBytes(temp, bytes));
                written++;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"Wrote {written} of {_payload.Count} files. {ex.Message}", ex);
        }
    }

    private void Add(string path, byte[] bytes, string source, string? parent)
    {
        _paths.Register(path);
        TotalBytes += bytes.Length;
        if (TotalBytes > MaxBytes) throw new InvalidDataException("The package exceeds the 512 MiB preview limit.");
        _payload.Add(path, bytes);
        Members.Add(new(path, bytes.Length, source, parent));
    }

    private void AddText(GameFile file, string path, string? parent)
    {
        if (_payload.ContainsKey(path)) return;
        ArchivePaths.Destination(path);
        if (parent != null && file.SourcePk3Path is { } archive && file.ArchiveIndex != null)
        {
            if (!_members.TryGetValue((archive, file.EntryPath), out var member) || member.Index != file.ArchiveIndex)
                throw new InvalidDataException($"Ambiguous archive source for {path}.");
            member.Stamp.Verify(archive);
            if (member.Size != file.RawBytes.Length || PayloadCrc32.Append(0, file.RawBytes) != member.Crc)
                throw new InvalidDataException($"Invalid size or checksum for {path}.");
        }
        // Edits are exported as they are. Anything else must match the file it is said to come from.
        else if (parent != null && file.LoosePath is { } loose && !file.HasPendingEdits
            && !IsUnchanged(loose, file.RawBytes))
            throw new IOException($"File changed. Reload before continuing: {loose}");
        Add(path, file.ToBytes(), file.OriginDescription, parent);
        TextFiles.Add(file);
        _queue.Enqueue((path, file));
    }

    private static bool IsUnchanged(string path, byte[] loaded)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length != loaded.Length) return false;
        var current = new byte[loaded.Length];
        return stream.ReadAtLeast(current, current.Length, throwOnEndOfStream: false) == loaded.Length
            && current.AsSpan().SequenceEqual(loaded);
    }

    private void Follow(string path, GameFile file)
    {
        _cancellation.ThrowIfCancellationRequested();
        var template = _templates.FindForFile(path, _profile.Kind);
        if (file.IsMaterialFile)
        {
            string other = Path.ChangeExtension(path, file.Extension == ".mtr" ? ".shader" : ".mtr");
            if (_active.TryGetValue(other, out var companion)) AddText(companion, other, path);
            foreach (var block in GameEntry.TopLevelBlocks(file.Document))
            {
                foreach (var image in ShaderDiagnostics.Images(block))
                    if (image.Path != null) Resolve(path, new("image", image.Path.Trim()));
                foreach (var sky in block.Children.OfType<FaKeyValueToken>().Where(t =>
                             t.Key.Equals("skyparms", StringComparison.OrdinalIgnoreCase)))
                foreach (var box in AssetReferences.Words(sky.Value).Where((v, i) => i is 0 or 2 && v is not ("" or "-")))
                foreach (var side in new[] { "rt", "lf", "up", "dn", "ft", "bk" })
                    Resolve(path, new("image", $"{box}_{side}"));
            }
            return;
        }
        if (file.Extension == ".wpn" && _profile.Kind == GameKind.SWGL)
        {
            foreach (var block in GameEntry.TopLevelBlocks(file.Document))
                if (AssetReferences.WeaponClass(block) is { } name)
                    foreach (var source in _items.Value.SourcesFor(name)) AddText(source, GamePath(source, _profile.Settings), path);
        }

        var references = file.Extension == ".efx" && template != null
            ? EffectDependencies.Assets(file.Document, template)
            : ReferenceIndex.ScanAll(file.Extension, template, file.Document, _profile.Kind.TemplateId()).Select(r => r.Reference);
        foreach (var reference in references.Distinct()) Resolve(path, reference);
    }

    private GameFile? FindEntry(AssetReference reference)
    {
        if (reference.Kind == "shader") return _shaders.Value.ResolveReference(reference.Name)?.File;
        if (!AssetReferences.PointsAtEntry(reference.Kind)) return null;
        if (!_entries.TryGetValue(reference.Kind, out var entries))
        {
            _entries[reference.Kind] = entries = [];
            foreach (var file in _active.Values.Where(f => AssetReferences.TargetKind(f) == reference.Kind))
            {
                var template = _templates.FindForFile(file.EntryPath, _profile.Kind);
                if (template?.IsBlockEntries == true)
                    entries.AddRange(GameEntry.ForBlocks(file, false, template.HasAnonymousEntries));
                else entries.Add(new GameEntry(file));
            }
        }
        return AssetReferences.FindEntry(entries.Where(e => _roots.Contains(e.File)), reference)?.File
            ?? AssetReferences.FindEntry(entries, reference)?.File;
    }

    private void Resolve(string parent, AssetReference reference)
    {
        _cancellation.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(reference.Name) || reference.Name[0] is '*' or '$') return;
        if (reference.Kind == "sound" && !reference.Name.Contains('/') && !reference.Name.Contains('\\')
            && !Path.HasExtension(reference.Name))
        {
            string prefix = $"sound/chars/{reference.Name}/";
            var matches = _profile.Assets.GetNames(AssetKind.Sound)
                .Concat(_profile.LooseSources.Select(p => p.Key.Replace('\\', '/'))
                    .Where(p => p.Contains("/" + prefix, StringComparison.OrdinalIgnoreCase))
                    .Select(p => p[(p.LastIndexOf("/" + prefix, StringComparison.OrdinalIgnoreCase) + 1)..]))
                .Where(p => p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                    && Path.GetExtension(p).ToLowerInvariant() is ".wav" or ".mp3");
            bool found = false;
            foreach (string name in matches)
            {
                if (ResolvePath(name) is not { } sound) continue;
                IncludeSource(parent, sound);
                found = true;
            }
            if (found) return;
        }
        if (FindEntry(reference) is { } file)
        {
            AddText(file, GamePath(file, _profile.Settings), parent);
            return;
        }
        var source = reference.Kind == "effect"
            ? ResolvePath($"effects/{AssetReferences.KeyOf(reference).Name}.efx")
            : AssetReferences.FindSource(_profile, reference, _resolver, _images);
        if (source == null)
        {
            MissingReference($"{parent}: unresolved {reference.Kind} '{reference.Name}'.");
            return;
        }
        IncludeSource(parent, source);
    }

    private AssetSource? ResolvePath(string name) =>
        AssetIndex.GamePath(name) is { } path ? _resolver.Resolve(path) : null;

    private void IncludeSource(string parent, AssetSource source, bool clips = false)
    {
        _cancellation.ThrowIfCancellationRequested();
        string path = source.EntryName.Replace('\\', '/');
        // A reference without a folder can match a loose file in any folder.
        if (source.LoosePath is { } loose && !path.Contains('/')) path = LooseGamePath(loose, _profile.Settings);
        path = ArchivePaths.Destination(path);
        if (_payload.ContainsKey(path)) return;
        string ext = Path.GetExtension(path).ToLowerInvariant();
        // A reference in game data must never allow arbitrary local files into an export.
        if (ext is not (".efx" or ".skin" or ".md3" or ".glm" or ".gla" or ".mp3" or ".wav" or ".ogg")
            && !clips && !GameImageDecoder.IsSupportedExtension(ext))
        {
            Warnings.Add($"{parent}: unsupported dependency '{path}'.");
            return;
        }

        byte[] bytes;
        if (source.ArchivePath is { } archivePath)
        {
            if (!_members.TryGetValue((archivePath, source.EntryName), out var member))
                throw new InvalidDataException($"Cannot verify archive member {path}.");
            member.Stamp.Verify(archivePath);
            if (!_archives.TryGetValue(archivePath, out var archive))
                _archives[archivePath] = archive = ZipFile.OpenRead(archivePath);
            SaveService.CheckMember(member, archive);
            bytes = FileService.ReadEntryBytes(archive.Entries[member.Index!.Value], AssetResolver.MaxAssetBytes);
            if (bytes.Length != member.Size || PayloadCrc32.Append(0, bytes) != member.Crc)
                throw new InvalidDataException($"Invalid size or checksum for {path}.");
        }
        else bytes = AssetResolver.ReadSource(source, AssetResolver.MaxAssetBytes);
        Add(path, bytes, source.ArchivePath == null ? "loose" : Path.GetFileName(source.ArchivePath), parent);

        if (ext == ".efx")
        {
            var effect = new GameFile(bytes, path, source.ArchivePath, source.LoosePath, 0);
            TextFiles.Add(effect);
            _queue.Enqueue((path, effect));
        }
        else if (ext == ".skin")
        {
            var skin = new GameFile(bytes, path, null, null, 0);
            foreach (var token in skin.Document.Tokens)
            {
                if (token is FaCommentToken or FaBlankToken) continue;
                string line = token.RawText.Split("//", 2)[0];
                int comma = line.IndexOf(',');
                if (comma > 0 && !line.TrimStart().StartsWith("tag_", StringComparison.OrdinalIgnoreCase))
                    Resolve(path, new("shader", line[(comma + 1)..].Trim().Trim('"')));
            }
        }
        else if (ext is ".glm" or ".md3") FollowModel(path, bytes, ext);
    }

    private void FollowModel(string path, byte[] bytes, string extension)
    {
        string stem = Path.ChangeExtension(path, null);
        if ((ResolvePath(stem + "_default.skin") ?? ResolvePath(stem + ".skin")) is { } skin)
            IncludeSource(path, skin);
        string? skeleton = null;
        IEnumerable<string> shaders;
        try
        {
            if (extension == ".glm")
            {
                var model = GlmReader.Read(bytes);
                skeleton = model.GlaPath;
                shaders = model.Surfaces.Select(s => s.Shader);
            }
            else shaders = Md3Reader.Read(bytes).Surfaces.SelectMany(s => s.Shaders.Select(m => m.Name));
        }
        catch (InvalidDataException ex)
        {
            Warnings.Add($"{path}: cannot inspect model dependencies. {ex.Message}");
            return;
        }
        if (!string.IsNullOrEmpty(skeleton))
        {
            skeleton = skeleton.Replace('\\', '/').TrimStart('/');
            if (ResolvePath(skeleton) is { } source)
            {
                IncludeSource(path, source);
                string clips = skeleton[..(skeleton.LastIndexOf('/') + 1)] + "animation.cfg";
                if (_active.TryGetValue(clips, out var animation))
                    AddText(animation, GamePath(animation, _profile.Settings), skeleton);
                else if (ResolvePath(clips) is { } unloaded)
                    IncludeSource(skeleton, unloaded, clips: true);
            }
            else MissingReference($"{path}: missing skeleton '{skeleton}'.");
        }
        foreach (string shader in shaders.Distinct()) Resolve(path, new("shader", shader));
    }
}
