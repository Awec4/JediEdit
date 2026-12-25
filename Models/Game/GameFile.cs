using System;
using System.Text;
using JediEdit.Models.Fa;

namespace JediEdit.Models.Game;

/// <summary>
/// One editable text file, either extracted from a pk3 or loaded loose. Holds the
/// original bytes plus a lazily parsed <see cref="FaDocument"/>; unchanged files
/// re-serialize byte-identically (the round-trip guarantee).
/// </summary>
public sealed class GameFile
{
    private FaDocument? _document;
    private byte[]? _editedBytes;
    private int? _contentHash;
    private bool _editedSinceLoad;
    private bool? _isTextContent;

    public GameFile(
        byte[] rawBytes,
        string entryPath,
        string? sourcePk3Path,
        string? loosePath,
        int addOrder)
    {
        RawBytes = rawBytes;
        EntryPath = entryPath;
        SourcePk3Path = sourcePk3Path;
        LoosePath = loosePath;
        AddOrder = addOrder;

        var detected = EncodingDetector.Detect(rawBytes);
        Encoding = detected.Encoding;
        BomLength = detected.BomLength;
    }

    public byte[] RawBytes { get; }
    public string EntryPath { get; }
    public string? SourcePk3Path { get; }
    public string? LoosePath { get; }
    public int AddOrder { get; private set; }
    public Encoding Encoding { get; }
    public int BomLength { get; }
    public bool HasPendingEdits { get; private set; }

    /// <summary>Changes with every edit or revert, so results computed from an older
    /// state of the file can be recognized.</summary>
    internal int Revision { get; private set; }

    internal event Action? DocumentReplaced;

    /// <summary>Lazy text sanity check; false for binary/non-text payloads.</summary>
    public bool IsTextContent =>
        _isTextContent ??= EncodingDetector.IsTextContent(Encoding, BomLength, RawBytes);

    /// <summary>Load sequence within the profile, assigned by GameProfile.AddFile.
    /// Breaks duplicate ties within a rank (loose files: later-loaded wins).</summary>
    internal void SetAddOrder(int order) => AddOrder = order;

    public string NormalizedPath => EntryPath.ToLowerInvariant().Replace('\\', '/');

    public string Extension => System.IO.Path.GetExtension(EntryPath).ToLowerInvariant();

    public string FileName => System.IO.Path.GetFileName(EntryPath);

    public string SourceLocation => SourcePk3Path != null
        ? $"{SourcePk3Path} → {EntryPath}"
        : LoosePath ?? EntryPath;

    public string OriginDescription => SourcePk3Path != null
        ? $"pk3: {System.IO.Path.GetFileName(SourcePk3Path)}"
        : $"loose: {System.IO.Path.GetFileName(LoosePath ?? EntryPath)}";

    public FaDocument Document => _document ??= ParseText(DecodedText);

    public FaDocument ParseText(string text) =>
        FaParser.Parse(text, anonymousNestedBlocks: Extension is ".shader" or ".mtr");

    /// <summary>Swaps in a newly parsed document (used by raw-text editing).</summary>
    public void ReplaceDocument(FaDocument document)
    {
        _document = document;
        MarkEdited();
        DocumentReplaced?.Invoke();
    }

    /// <summary>The edited text, or null while the content still equals <see cref="RawBytes"/>.</summary>
    internal string? EditedText => _editedSinceLoad ? Document.Serialize() : null;

    /// <summary>Parses a separate document that a worker can read while the user edits
    /// <see cref="Document"/>. Pass the <see cref="EditedText"/> captured beforehand.</summary>
    internal FaDocument ParseCopy(string? editedText) => ParseText(editedText ?? DecodedText);

    private string DecodedText => Encoding.GetString(RawBytes, BomLength, RawBytes.Length - BomLength);

    public void MarkEdited()
    {
        Revision++;
        _editedSinceLoad = HasPendingEdits = true;
        _editedBytes = null;
        _contentHash = null;
    }

    // Saving a copy clears the dirty flag but leaves RawBytes unchanged.
    internal byte[] ComparisonBytes => _editedSinceLoad ? _editedBytes ??= ToBytes() : RawBytes;

    internal int ContentHash
    {
        get
        {
            if (_contentHash is int cached) return cached;
            var hash = new HashCode();
            hash.AddBytes(ComparisonBytes);
            int value = hash.ToHashCode();
            _contentHash = value;
            return value;
        }
    }

    public void ClearDirty() => HasPendingEdits = false;

    /// <summary>
    /// Discards all edits: drops the parsed document (the next access reparses
    /// the untouched original bytes) and clears the dirty flag.
    /// </summary>
    public void RevertToOriginal()
    {
        Revision++;
        _document = null;
        _editedSinceLoad = false;
        _editedBytes = null;
        _contentHash = null;
        HasPendingEdits = false;
        DocumentReplaced?.Invoke();
    }

    /// <summary>Current text (edited document if any edits were made, else raw).</summary>
    public string CurrentText => HasPendingEdits || _document != null ? Document.Serialize() : DecodedText;

    /// <summary>Safe text for the raw editor: binary payloads are never decoded
    /// into the editor (and never parsed).</summary>
    public string RawDisplayText => IsTextContent ? CurrentText : string.Empty;

    /// <summary>Encodes the current document back to bytes (BOM restored when present).</summary>
    public byte[] ToBytes()
    {
        byte[] body = Encoding.GetBytes(Document.Serialize());
        if (BomLength == 0)
        {
            return body;
        }

        byte[] bom = Encoding.GetBytes("\uFEFF");
        byte[] result = new byte[bom.Length + body.Length];
        bom.CopyTo(result, 0);
        body.CopyTo(result, bom.Length);
        return result;
    }
}
