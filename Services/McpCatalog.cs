using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using SkiaSharp;

namespace JediEdit.Services;

internal sealed class McpCatalog
{
    internal sealed record Item(AssetMember Member, GameFile? File)
    {
        internal bool Winner { get; set; }
        internal int Id { get; set; }
        internal List<Item>? Copies { get; set; }

        /// <summary>Why this text member was not loaded (AUD-07), or null.</summary>
        internal string? UnavailableReason
        {
            get
            {
                string? reason = File?.UnavailableReason;
                if (reason == null) return null;
                // Size limits are generated locally. Never forward arbitrary I/O exception text.
                if (reason.StartsWith("exceeds the ", StringComparison.Ordinal) ||
                    reason.StartsWith("the archive text budget ", StringComparison.Ordinal)) return reason;
                string prefix = $"cannot be read: Entry '{Member.Name}' ";
                if (reason.StartsWith(prefix, StringComparison.Ordinal))
                {
                    string detail = reason[prefix.Length..];
                    if (detail == "has an incorrect declared length or checksum.")
                        return "cannot be read: incorrect declared length or checksum";
                    if (detail.StartsWith("is shorter than its declared ", StringComparison.Ordinal))
                        return $"cannot be read: shorter than the declared {Member.Size} bytes";
                    if (detail.StartsWith("is longer than its declared ", StringComparison.Ordinal))
                        return $"cannot be read: longer than the declared {Member.Size} bytes";
                }
                return "cannot be read";
            }
        }

        internal void VerifyPayload(byte[] bytes)
        {
            if (bytes.Length != Member.Size || Member.Archived && PayloadCrc32.Append(0, bytes) != Member.Crc)
                throw new InvalidDataException("Asset size or archive checksum mismatch.");
        }

        internal byte[] Thumbnail()
        {
            var member = Member;
            bool model = AssetIndex.IsPreviewModel(member.Name);
            if (!model && !GameImageDecoder.IsSupportedExtension(Path.GetExtension(member.Name)))
                throw new InvalidDataException("No preview available for this file type.");
            if (member.Size > GameImageDecoder.MaxTextureBytes)
                throw new InvalidDataException("Asset exceeds 64 MiB.");
            byte[] bytes;
            if (member.Index is int index)
            {
                using var archive = ZipFile.OpenRead(member.Source);
                SaveService.CheckMember(member, archive);
                bytes = FileService.ReadEntryBytes(archive.Entries[index], GameImageDecoder.MaxTextureBytes);
            }
            else
            {
                using var input = System.IO.File.OpenRead(member.Source);
                bytes = new byte[member.Size];
                input.ReadExactly(bytes);
            }

            VerifyPayload(bytes);
            if (model) return ModelThumbnail.Render(bytes, member.Name.EndsWith(".glm", StringComparison.OrdinalIgnoreCase));
            if (!GameImageDecoder.DecodeImage(bytes, Path.GetExtension(member.Name), out int w, out int h, out var rgba, allowBmp: true))
                throw new InvalidDataException("Expected a supported TGA, PNG, BMP or JPEG image.");
            using var bitmap = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul));
            System.Runtime.InteropServices.Marshal.Copy(rgba, 0, bitmap.GetPixels(), rgba.Length);
            float scale = Math.Min(1f, 768f / Math.Max(w, h));
            using var surface = SKSurface.Create(new SKImageInfo(Math.Max(1, (int)(w * scale)), Math.Max(1, (int)(h * scale))));
            using var image = SKImage.FromBitmap(bitmap);
            surface.Canvas.Scale(scale);
            surface.Canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear));
            using var snapshot = surface.Snapshot();
            using var png = snapshot.Encode(SKEncodedImageFormat.Png, 100);
            return png.ToArray();
        }
    }

    internal List<Item> Items { get; } = [];
    private readonly Dictionary<string, AssetStamp> _stamps = new(ProfileSettings.PathComparer);
    internal T ReadModel<T>(AssetMember member, Func<AssetResolver, T> read)
    {
        var inputs = new Dictionary<string, AssetStamp>(ProfileSettings.PathComparer);
        void Track(string path)
        {
            if (inputs.ContainsKey(path)) return;
            var stamp = _stamps.TryGetValue(path, out var known) ? known : AssetStamp.Read(path);
            inputs.Add(path, stamp);
            stamp.Verify(path);
        }
        Track(member.Source);
        var result = read(new AssetResolver(Profile) { TrackSource = Track });
        // A resource loader may have downgraded a failed read to a warning.
        foreach (var (path, stamp) in inputs) stamp.Verify(path);
        return result;
    }
    private readonly Dictionary<int, Item> _ids = [];
    internal Item Resolve(int id) => _ids.GetValueOrDefault(id)
        ?? throw new ModelContextProtocol.McpException("Unknown asset ID. Search again in this session.");
    internal List<string> Failures { get; }
    internal GameProfile Profile { get; }

    internal McpCatalog(ProfileSettings settings, FileSizeLimits? limits)
    {
        Profile = new GameProfile(settings);
        Failures = new ProfileLoader(limits).LoadSavedPaths(Profile);
        // Binary members can share a name with a text file but have no GameFile.
        var files = Profile.Files.ToDictionary(f => (f.SourcePk3Path ?? f.LoosePath!, f.ArchiveIndex));
        var winners = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
        var loose = new List<AssetMember>();
        foreach (var (path, order) in Profile.LooseSources)
        {
            try { loose.Add(AssetMember.Loose(path, order)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Failures.Add($"{Path.GetFileName(path)}: {ex.Message}");
            }
        }
        foreach (var member in Profile.ArchiveMembers.Concat(loose))
        {
            if (member.IsArchiveRoot || member.IsDirectory) continue;
            files.TryGetValue((member.Source, member.Index), out var file);
            var item = new Item(member, file);
            do item.Id = Random.Shared.Next(1, int.MaxValue);
            while (!_ids.TryAdd(item.Id, item));
            _stamps.TryAdd(member.Source, member.Stamp);
            Items.Add(item);
            if (!winners.TryGetValue(member.GamePath, out var previous))
                winners[member.GamePath] = item;
            else
            {
                item.Copies = previous.Copies ??= [previous];
                if (member.PriorityAgainst(previous.Member) > 0)
                {
                    winners[member.GamePath] = item;
                    item.Copies.Insert(0, item);
                }
                else item.Copies.Add(item);
            }
        }
        foreach (var item in winners.Values) item.Winner = true;
    }
}
