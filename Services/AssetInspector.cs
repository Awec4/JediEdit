using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services;

public sealed class AssetInspector : IDisposable
{
    public const int PageSize = 4096;
    private readonly int _textLimitMiB;
    private AssetEdit _asset;
    private readonly AssetEdit? _openingChange;
    private string? _openingText;
    private readonly AssetMember _member;
    private readonly GameKind? _game;
    private readonly bool _editable;
    private readonly Action<AssetEdit?> _stage;
    private ZipArchive? _archive;
    private Stream? _input;
    private long _position;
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
        if (_asset.Payload is MemoryReplacement memory) return new MemoryStream(memory.Bytes, false);
        if (_asset.Payload is FileReplacement file) return File.OpenRead(file.Path);
        if (_member.Index is not int index) return File.OpenRead(_member.Source);
        _archive ??= ZipFile.OpenRead(_member.Source);
        SaveService.CheckMember(_member, _archive);
        return _archive.Entries[index].Open();
    }

    // Keep the inflater for forward paging. A backwards jump restarts only this entry.
    private byte[] Read(long offset, int count, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            Verify();
            _input ??= Open();
            if (_input.CanSeek) _position = _input.Seek(offset, SeekOrigin.Begin);
            else if (_position > offset)
            {
                _input.Dispose();
                _input = Open();
                _position = 0;
            }
            Span<byte> skip = stackalloc byte[16384];
            while (_position < offset)
            {
                token.ThrowIfCancellationRequested();
                int size = (int)Math.Min(skip.Length, offset - _position);
                _input.ReadExactly(skip[..size]);
                _position += size;
            }
            var bytes = new byte[count];
            for (int i = 0; i < count;)
            {
                token.ThrowIfCancellationRequested();
                int size = Math.Min(count - i, skip.Length);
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

    public string ReadText(CancellationToken token)
    {
        if (!CanEdit) throw new InvalidOperationException("Text editing is unavailable.");
        byte[] bytes = Read(0, checked((int)Length), token);
        if (_asset.Payload != null && Convert.ToHexString(SHA256.HashData(bytes)) != _asset.Payload.Sha256)
            throw new IOException("Replacement changed. Select it again.");
        if (_asset.Payload == null && _member.Archived && PayloadCrc32.Append(0, bytes) != _member.Crc)
            throw new InvalidDataException("Archive checksum mismatch.");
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
        _input?.Dispose();
        _archive?.Dispose();
        _input = null;
        _archive = null;
        _position = 0;
    }
}
