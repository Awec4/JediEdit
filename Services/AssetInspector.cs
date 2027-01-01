using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services.Audio;
using JediEdit.Services.Preview;

namespace JediEdit.Services;

internal sealed record InspectorImage(int Width, int Height, byte[] Pixels, bool Transparent);

/// <summary>One copy of a sound that the inspector can play, with its role and source.</summary>
internal sealed record SoundCopy(string Label, string Source, Func<CancellationToken, byte[]> Read, bool Discardable = false);

public sealed class AssetInspector : IDisposable
{
    public const int PageSize = 4096;
    private readonly int _textLimitMiB;
    private AssetEdit _asset;
    private AssetEdit? _openingChange;
    private string? _openingText;
    private readonly AssetMember _member;
    private readonly GameKind? _game;
    private readonly bool _editable;
    private readonly Action<AssetEdit?> _stage;
    private ZipArchive? _archive;
    private Stream? _input;
    private long _position;
    private readonly Dictionary<long, byte[]> _pages = [];
    private readonly Queue<long> _pageOrder = [];
    internal int StreamsOpened { get; private set; }
    internal int CachedPages => _pages.Count;
    internal Action<long>? PageInflatedForTests { get; set; }
    private DetectedEncoding? _encoding;

    internal AssetInspector(AssetMember member, AssetEdit? change, GameKind? kind, bool canReplace,
        FileSizeLimits limits, Action<AssetEdit?> stage)
    {
        _openingChange = change;
        _asset = change ?? new AssetEdit(member, member.GamePath);
        _member = member;
        _game = kind;
        _editable = canReplace;
        _stage = stage;
        _textLimitMiB = Path.EndsWith(".map", StringComparison.OrdinalIgnoreCase) ? limits.MapMiB : limits.TextMiB;
    }

    internal string[] MapBuildInputs { get; init; } = [];
    internal string? MapBuildTool { get; init; }
    internal GameProfile? Profile { get; init; }
    public string Path => _asset.Destination!;
    private int TextLimit => _textLimitMiB * FileSizeLimits.MiB;
    public long Length => _asset.Payload?.Length ?? _member.Size;
    public long LastPage => Math.Max(0, Length - 1) / PageSize;
    public bool CanEdit { get; private set; }
    public string Hint { get; private set; } = "";
    public string? OriginalText { get; private set; }

    private void Verify()
    {
        _member.Stamp.Verify(_member.Source);
        if (_asset.Payload is FileReplacement file) file.Stamp.Verify(file.Path);
    }

    private Stream Open()
    {
        StreamsOpened++;
        if (_asset.Payload is MemoryReplacement memory) return new MemoryStream(memory.Bytes, false);
        if (_asset.Payload is FileReplacement file) return File.OpenRead(file.Path);
        if (_member.Index is not int index) return File.OpenRead(_member.Source);
        _archive ??= ZipFile.OpenRead(_member.Source);
        SaveService.CheckMember(_member, _archive);
        return _archive.Entries[index].Open();
    }

    // Keep whole, aligned pages even when we only needed to skip past them.
    private byte[] InflatePage(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        long start = _position;
        int size = (int)Math.Min(PageSize, Length - start);
        byte[] data;
        if (_pageOrder.Count == 64 && _pages.Remove(_pageOrder.Dequeue(), out var oldest) && oldest.Length == size)
            data = oldest;
        else data = new byte[size];
        _input!.ReadExactly(data);
        _position += data.Length;
        if (_position == Length && _input.ReadByte() != -1)
            throw new InvalidDataException("Asset exceeds its declared size.");
        token.ThrowIfCancellationRequested();
        if (_pageOrder.Count == 64) _pages.Remove(_pageOrder.Dequeue());
        _pages.Add(start, data);
        _pageOrder.Enqueue(start);
        PageInflatedForTests?.Invoke(start);
        return data;
    }

    private byte[] Read(long offset, int count, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            Verify();
            if (_pages.TryGetValue(offset, out var cached) && cached.Length == count) return cached;
            _input ??= Open();
            if (!_input.CanSeek)
            {
                if (_position > offset)
                {
                    _input.Dispose();
                    _input = Open();
                    _position = 0;
                    _pages.Clear();
                    _pageOrder.Clear();
                }
                while (_position < offset) InflatePage(token);
                byte[] result;
                if (count <= PageSize) result = InflatePage(token);
                else
                {
                    result = new byte[count];
                    while (_position < offset + count)
                    {
                        int at = (int)(_position - offset);
                        InflatePage(token).CopyTo(result, at);
                    }
                }
                token.ThrowIfCancellationRequested();
                Verify();
                return result;
            }
            _position = _input.Seek(offset, SeekOrigin.Begin);
            var bytes = new byte[count];
            for (int i = 0; i < count;)
            {
                token.ThrowIfCancellationRequested();
                int size = Math.Min(count - i, 16384);
                _input.ReadExactly(bytes.AsSpan(i, size));
                _position += size;
                i += size;
            }
            if (_position == Length && _input.ReadByte() != -1)
                throw new InvalidDataException("Asset exceeds its declared size.");
            Verify();
            return bytes;
        }
        catch
        {
            CloseInput();
            throw;
        }
    }

    public string Page(long page, CancellationToken token)
    {
        if (page < 0 || page > LastPage) throw new ArgumentOutOfRangeException(nameof(page));
        long offset = page * PageSize;
        byte[] data = Read(offset, (int)Math.Min(PageSize, Length - offset), token);
        if (page == 0 && Hint.Length == 0) Probe(data);
        if (data.Length == 0) return "(Empty asset)";
        var lines = new StringBuilder();
        if (page == 0 && Path.EndsWith(".rof", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var motion = RoffPath.Read(Length <= RoffPath.Limit ? ReadAll(token) : []);
                lines.AppendLine($"ROFF v2 / {motion.Steps.Length} steps / {motion.Duration} ms");
            }
            catch (InvalidDataException ex) { lines.AppendLine(ex.Message); }
        }
        if (page == 0 && Path.EndsWith(".map", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrEmpty(MapBuildTool) && Length <= TextLimit)
        {
            try
            {
                var recipe = MapBuildRecipe.Create(MapBuildTool, Path, ReadAll(token));
                lines.AppendLine(recipe.WithInputs(MapBuildInputs, Profile, token).Preview);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                lines.AppendLine($"Cannot preview map recipe. {ex.Message}");
            }
        }
        if (page == 0 && Path.EndsWith(".fontdat", StringComparison.OrdinalIgnoreCase))
            lines.AppendLine(FontAtlas.Inspect(Length == FontAtlas.Size ? ReadAll(token) : [], Path, Profile, token));
        if (page == 0 && Path.EndsWith(".ibi", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                lines.AppendLine(Length > IbiReader.Limit ? "IBI exceeds inspection limit." : IbiReader.Inspect(ReadAll(token)));
            }
            catch (InvalidDataException ex) { lines.AppendLine(ex.Message); }
        }
        for (int i = 0; i < data.Length; i += 16)
        {
            if (i > 0) lines.AppendLine();
            lines.Append($"{offset + i:X8}  ");
            var row = data.AsSpan(i, Math.Min(16, data.Length - i));
            foreach (byte value in row) lines.Append($"{value:X2} ");
            lines.Append(' ', 3 * (16 - row.Length) + 1);
            foreach (byte value in row) lines.Append(value is >= 32 and <= 126 ? (char)value : '.');
        }
        return lines.ToString();
    }

    // An edit can remove the last non-ASCII character from a BOM-less UTF-8 file.
    private DetectedEncoding Detect(byte[] bytes) =>
        _asset.Payload is TextReplacement text ? text.Encoding : EncodingDetector.Detect(bytes);

    private void Probe(byte[] sample)
    {
        var detected = Detect(sample);
        string format = KnownFormats.IsTextFormat(Path) && KnownFormats.AllowsRawEditing(Path)
            ? $"{_game?.DisplayName() ?? "Known"} text format" : "Unrecognized format";
        Hint = !_editable ? "Read only. Resolve duplicate names or pending editor changes first."
            : Length > TextLimit ? $"Above the {_textLimitMiB} MiB text limit."
            : !KnownFormats.AllowsRawEditing(Path) ? "Read-only DAT file."
            : !EncodingDetector.IsTextContent(detected.Encoding, detected.BomLength, sample)
                ? "Binary content." : "";
        CanEdit = Hint.Length == 0;
        if (CanEdit) Hint = $"{format} · Possible text. The full file will be checked before editing.";
    }

    public bool SupportsImage => GameImageDecoder.IsSupportedExtension(System.IO.Path.GetExtension(Path));

    internal bool CanEditPng => _editable && Path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);

    internal static InspectorImage Transform(InspectorImage image, int x, int y, int w, int h,
        int width, int height, int opacity)
    {
        const int max = GameImageDecoder.MaxTextureDimension;
        if (w <= 0 || h <= 0 || x < 0 || y < 0 || x > image.Width - w || y > image.Height - h ||
            width is <= 0 or > max || height is <= 0 or > max || opacity is < 0 or > 100)
            throw new InvalidDataException("Check crop bounds, output size (1 to 4096) and opacity (0 to 100).");
        byte[] rgba = new byte[width * height * 4];
        bool transparent = false;
        for (int row = 0; row < height; row++)
        for (int col = 0; col < width; col++)
        {
            int src = ((y + row * h / height) * image.Width + x + col * w / width) * 4;
            int dst = (row * width + col) * 4;
            image.Pixels.AsSpan(src, 3).CopyTo(rgba.AsSpan(dst));
            rgba[dst + 3] = (byte)((image.Pixels[src + 3] * opacity + 50) / 100);
            transparent |= rgba[dst + 3] < 255;
        }
        return new(width, height, rgba, transparent);
    }

    internal void StagePng(InspectorImage preview)
    {
        if (!CanEditPng) throw new InvalidOperationException("Cannot replace this PNG.");
        Verify();
        var bytes = GameImageDecoder.EncodePng(preview.Width, preview.Height, preview.Pixels);
        if (bytes.Length > GameImageDecoder.MaxTextureBytes) throw new InvalidDataException("Encoded PNG exceeds 64 MiB.");
        var change = _asset with { Payload = new PngReplacement(bytes) };
        _stage(change);
        CloseInput();
        _asset = change;
    }

    internal InspectorImage ReadImage(CancellationToken token)
    {
        if (Length > GameImageDecoder.MaxTextureBytes)
            throw new InvalidDataException("Image exceeds the 64 MiB decoder limit.");
        byte[] bytes = ReadAll(token);
        token.ThrowIfCancellationRequested();
        string extension = System.IO.Path.GetExtension(Path);
        if (!GameImageDecoder.DecodeImage(bytes, extension, out int width, out int height, out var pixels, true, out string reason))
            throw new InvalidDataException(reason);
        token.ThrowIfCancellationRequested();
        for (int i = 3; i < pixels.Length; i += 4)
            if (pixels[i] != 255) return new(width, height, pixels, true);
        return new(width, height, pixels, false);
    }

    public bool SupportsSound => System.IO.Path.GetExtension(Path).ToLowerInvariant() is ".wav" or ".mp3";
    internal SoundOptions Sounds { get; init; } = new();

    /// <summary>The copies to choose from, with the inspected one first.</summary>
    internal IReadOnlyList<SoundCopy> SoundCopies { get; init; } = [];

    /// <summary>Drops the staged bytes and keeps a staged rename. The inspector then shows the original.</summary>
    internal void DiscardReplacement()
    {
        if (_asset.Payload == null || !_editable) throw new InvalidOperationException("There is no staged replacement.");
        string destination = Path;
        if (_asset.Payload is SoundReplacement)
        {
            // Keep independent renames, but the original bytes need their original format.
            string extension = System.IO.Path.GetExtension(_member.GamePath);
            if (!extension.Equals(System.IO.Path.GetExtension(Path), StringComparison.OrdinalIgnoreCase))
                destination = System.IO.Path.ChangeExtension(Path, extension);
        }
        AssetEdit? change = _asset with { Payload = null, Destination = destination };
        if (!change.IsNew && change.Destination == _member.GamePath) change = null;
        _stage(change);
        CloseInput();
        _openingChange = change;
        _openingText = null;
        _asset = change ?? new AssetEdit(_member, _member.GamePath);
        Hint = "";
    }

    internal byte[] MapSource(CancellationToken token) => Length <= TextLimit
        ? ReadAll(token) : throw new InvalidDataException("Map exceeds the configured text limit.");

    private byte[] ReadAll(CancellationToken token)
    {
        byte[] bytes = Read(0, checked((int)Length), token);
        if (_asset.Payload != null && Convert.ToHexString(SHA256.HashData(bytes)) != _asset.Payload.Sha256)
        {
            CloseInput();
            throw new IOException("Replacement changed. Select it again.");
        }
        if (_asset.Payload == null && _member.Archived && PayloadCrc32.Append(0, bytes) != _member.Crc)
        {
            CloseInput();
            throw new InvalidDataException("Archive checksum mismatch.");
        }
        return bytes;
    }

    public string ReadText(CancellationToken token)
    {
        if (!CanEdit) throw new InvalidOperationException("Text editing is unavailable.");
        byte[] bytes = ReadAll(token);
        var (encoding, bom) = Detect(bytes);
        string text = encoding.GetString(bytes, bom, bytes.Length - bom);
        if (!EncodingDetector.IsTextContent(text) ||
            !bytes.AsSpan(bom).SequenceEqual(encoding.GetBytes(text)))
        {
            CanEdit = false;
            Hint = "Binary or malformed text. Use the hex view.";
            throw new InvalidDataException(Hint);
        }
        var strict = (Encoding)encoding.Clone();
        strict.EncoderFallback = EncoderFallback.ExceptionFallback;
        _encoding = new(strict, bom);
        Hint = $"{encoding.WebName}{(bom == 0 ? "" : " with BOM")} · Stage changes, then save a copy in Assets.";
        _openingText ??= text;
        OriginalText = text;
        return text;
    }

    public bool StageText(string text)
    {
        var (encoding, bom) = _encoding ?? throw new InvalidOperationException("Open text first.");
        if (text == OriginalText) return false;
        Verify();
        if (!EncodingDetector.IsTextContent(text))
            throw new InvalidDataException("Remove binary control characters before staging text.");
        var change = _openingChange;
        if (text != _openingText)
        {
            int count = encoding.GetByteCount(text);
            if (count > TextLimit - bom)
                throw new InvalidDataException($"Edited text exceeds the {_textLimitMiB} MiB limit.");
            var bytes = new byte[bom + count];
            if (bom > 0) encoding.GetBytes("\uFEFF", bytes);
            encoding.GetBytes(text, bytes.AsSpan(bom));
            change = _asset with { Payload = new TextReplacement(bytes, _encoding) };
        }
        else if (change?.Payload is FileReplacement file) file.Stamp.Verify(file.Path);

        _stage(change);
        CloseInput();
        _asset = change ?? new AssetEdit(_member, _member.GamePath);
        OriginalText = text;
        return true;
    }

    public void Dispose() => CloseInput();

    private void CloseInput()
    {
        _pages.Clear();
        _pageOrder.Clear();
        _input?.Dispose();
        _archive?.Dispose();
        _input = null;
        _archive = null;
        _position = 0;
    }
}
