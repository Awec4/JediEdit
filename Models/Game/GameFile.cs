using System;
using System.Collections.Generic;
using System.Text;
using JediEdit.Models.Fa;

namespace JediEdit.Models.Game;

/// <summary>The text has a character that the file's encoding cannot store.</summary>
public sealed class UnsupportedCharacterException(string message) : InvalidOperationException(message);

/// <summary>
/// One editable text file, either extracted from a pk3 or loaded loose. Holds the
/// original bytes plus a lazily parsed <see cref="FaDocument"/>; unchanged files
/// re-serialize byte-identically (the round-trip guarantee).
/// </summary>
public sealed partial class GameFile
{
    // Serialize live form construction with token edits and document replacement.
    internal System.Threading.Lock DocumentLock { get; } = new();

    private FaDocument? _document;
    private byte[]? _editedBytes;
    private int? _contentHash;
    private bool _editedSinceLoad;
    private bool? _isTextContent;
    private bool? _decodesLosslessly;

    public GameFile(
        byte[] rawBytes,
        string entryPath,
        string? sourcePk3Path,
        string? loosePath,
        int addOrder)
    {
        RawBytes = rawBytes;
        DeclaredSize = rawBytes.Length;
        EntryPath = entryPath;
        SourcePk3Path = sourcePk3Path;
        LoosePath = loosePath;
        AddOrder = addOrder;

        var detected = EncodingDetector.Detect(rawBytes);
        Encoding = detected.Encoding;
        BomLength = detected.BomLength;
    }

    /// <summary>The content as loaded or last written to <see cref="LoosePath"/>.</summary>
    public byte[] RawBytes { get; private set; }
    public string EntryPath { get; }
    public string? SourcePk3Path { get; }
    internal int? ArchiveIndex { get; init; }

    /// <summary>Stamp (length and write time) of <see cref="SourcePk3Path"/> when this file
    /// was loaded from it, or null for loose files and files built by hand. Save compares it
    /// with the source on disk to spot external changes; it is only a hint (an edit that keeps
    /// length and write time slips past), so edited members are also compared byte for byte.</summary>
    internal AssetStamp? SourceStamp { get; init; }
    public string? LoosePath { get; }
    public int AddOrder { get; private set; }

    /// <summary>Why this text was not loaded (AUD-07), or null when <see cref="RawBytes"/>
    /// holds the file. An unavailable file is a placeholder with no bytes: it keeps its
    /// place in duplicate resolution (the game would use this copy) but is never edited
    /// or indexed, and saving copies the source member unchanged.</summary>
    public string? UnavailableReason { get; internal set; }
    public bool IsUnavailable => UnavailableReason != null;

    /// <summary>True for a browsable binary entry (.bsp) whose bytes were deliberately
    /// not loaded: it appears in the file list so compiled maps can be browsed among
    /// the loaded files, but it is never parsed, indexed as text, or edited, and it is
    /// not an error (unlike <see cref="IsUnavailable"/>). <see cref="RawBytes"/> is empty;
    /// <see cref="DeclaredSize"/> holds the source size, and saving copies the source
    /// member or loose file unchanged.</summary>
    public bool IsUnloadedBinary { get; internal set; }

    /// <summary>Size of the source member or loose file. Equals the loaded length except
    /// for unavailable placeholders, whose <see cref="RawBytes"/> are empty.</summary>
    public long DeclaredSize { get; internal set; }
    public Encoding Encoding { get; }
    public int BomLength { get; }
    public bool HasPendingEdits { get; private set; }

    // Skip per-file revision checks while a picker enumerates suggestions between edits.
    private static long _editVersion;
    internal static long EditVersion => System.Threading.Interlocked.Read(ref _editVersion);

    /// <summary>Changes with every edit or revert, so results computed from an older
    /// state of the file can be recognized.</summary>
    internal int Revision { get; private set; }

    internal event Action? DocumentReplaced;

    /// <summary>Lazy text sanity check; false for binary/non-text payloads.</summary>
    public bool IsTextContent =>
        _isTextContent ??= !IsUnloadedBinary && EncodingDetector.IsTextContent(Encoding, BomLength, RawBytes);

    /// <summary>Load sequence within the profile, assigned by GameProfile.AddFile.
    /// Breaks duplicate ties within a rank (loose files: later-loaded wins).</summary>
    internal void SetAddOrder(int order) => AddOrder = order;

    public string NormalizedPath => EntryPath.ToLowerInvariant().Replace('\\', '/');

    private string? _extension, _fileName;
    public string Extension => _extension ??= System.IO.Path.GetExtension(FileName).ToLowerInvariant();

    /// <summary>True for files of named materials: .shader and its Rend2 replacement .mtr.</summary>
    internal bool TreatAsIcarus { get; set; }
    public bool IsMaterialFile => Extension is ".shader" or ".mtr";

    public string FileName => _fileName ??= EntryPaths.FileName(EntryPath);

    public string SourceLocation => SourcePk3Path != null
        ? $"{SourcePk3Path} → {EntryPath}"
        : LoosePath ?? EntryPath;

    public string OriginDescription => SourcePk3Path != null
        ? $"pk3: {System.IO.Path.GetFileName(SourcePk3Path)}"
        : $"loose: {EntryPaths.FileName(LoosePath ?? EntryPath)}";

    /// <summary>Parsed on first use. Workers can ask for it at the same time as the UI thread, and all
    /// of them must get the same instance, or edits would go to a document that is never saved.</summary>
    public FaDocument Document
    {
        get
        {
            if (_document is { } document) return document;
            var parsed = ParseText(DecodedText);
            return System.Threading.Interlocked.CompareExchange(ref _document, parsed, null) ?? parsed;
        }
    }

    public FaDocument ParseText(string text)
    {
        var document = FaParser.Parse(text, anonymousNestedBlocks: IsMaterialFile,
            CommentsEndWords(Extension), ValuesOnNextLine(Extension), namedBlocks: Extension == ".wpn",
            bracketLists: Extension == ".efx");
        document.DocumentLock = DocumentLock;
        document.Encoding = Encoding;
        document.BomLength = BomLength;
        return document;
    }

    /// <summary>Formats read by BG_SiegeGetPairedValue, which skips line breaks before a value.</summary>
    private static bool ValuesOnNextLine(string extension) =>
        extension is ".mbch" or ".mbtc" or ".scl" or ".team" or ".siege";

    /// <summary>Formats whose loader looks for <c>//</c> inside words (BG_SiegeGetPairedValue), or
    /// removes comments before it reads words (COM_Compress). Effect values run to the end of the line or a comment.</summary>
    private static bool CommentsEndWords(string extension) => extension is
        ".mbch" or ".mbtc" or ".scl" or ".team" or ".siege" or ".sab" or ".npc" or ".shader" or ".mtr" or ".efx";

    /// <summary>Swaps in a newly parsed document (used by raw-text editing).</summary>
    public void ReplaceDocument(FaDocument document)
    {
        using var documentLock = DocumentLock.EnterScope();
        _document?.InvalidateOffsets();
        document.DocumentLock = DocumentLock;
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

    // A detached file keeps encoding and source priority without registering a live edit.
    internal GameFile Snapshot(bool namedAttacks = false)
    {
        string? text;
        byte[] bytes;
        lock (DocumentLock)
        {
            bytes = RawBytes;
            text = namedAttacks ? CurrentText : EditedText;
        }
        var copy = new GameFile(bytes, EntryPath, SourcePk3Path, LoosePath, AddOrder) { ArchiveIndex = ArchiveIndex };
        if (namedAttacks)
            copy._document = FaParser.Parse(text!, anonymousNestedBlocks: false, namedBlocks: true);
        else if (text != null)
            copy._document = copy.ParseText(text);
        return copy;
    }

    public void MarkEdited()
    {
        _document?.InvalidateOffsets();
        Revision++;
        System.Threading.Interlocked.Increment(ref _editVersion);
        _editedSinceLoad = HasPendingEdits = true;
        _editedBytes = null;
        _contentHash = null;
        // Every edit path ends here, after mutating the document, so the
        // undo history (AUD-18) is recorded from the text change itself.
        RecordUndoPoint();
    }

    // Refreshed on every edit, so it must not fail on text that cannot be saved. Characters
    // the encoding cannot store are spelled out so that different ones stay different.
    internal byte[] ComparisonBytes => _editedSinceLoad
        ? _editedBytes ??= WithBom(Encoding.GetBytes(SpellOutUnsupported(Document.Serialize())))
        : RawBytes;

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

    /// <summary>Makes bytes that were just written over the original file the new baseline
    /// for comparing and reverting.</summary>
    public void MarkSaved(byte[] bytes)
    {
        RawBytes = bytes;
        _editedSinceLoad = false;
        _editedBytes = null;
        _contentHash = null;
        _decodesLosslessly = null;
        HasPendingEdits = false;
        EndUndoCoalescing();
    }

    /// <summary>
    /// Discards all edits: drops the parsed document (the next access reparses
    /// the untouched original bytes) and clears the dirty flag.
    /// </summary>
    public void RevertToOriginal()
    {
        using var documentLock = DocumentLock.EnterScope();
        _document?.InvalidateOffsets();
        Revision++;
        System.Threading.Interlocked.Increment(ref _editVersion);
        _document = null;
        _editedSinceLoad = false;
        _editedBytes = null;
        _contentHash = null;
        HasPendingEdits = false;
        RecordRevert();
        DocumentReplaced?.Invoke();
    }

    /// <summary>Current text (edited document if any edits were made, else raw).</summary>
    public string CurrentText => HasPendingEdits || _document != null ? Document.Serialize() : DecodedText;

    /// <summary>Safe text for the raw editor: binary payloads are never decoded
    /// into the editor (and never parsed).</summary>
    internal bool IsRichText => CurrentText.AsSpan().TrimStart().StartsWith(@"{\rtf", StringComparison.OrdinalIgnoreCase);

    public string RawDisplayText => IsTextContent ? CurrentText : string.Empty;

    /// <summary>Encodes the current document back to bytes (BOM restored when present).
    /// A document with no edits since it was loaded (or last saved) returns the original
    /// bytes untouched, so even malformed bytes survive a save exactly. Edits to a file
    /// whose original bytes do not decode losslessly are refused: re-encoding the decoded
    /// text would silently change bytes the user never touched.</summary>
    /// <exception cref="UnsupportedCharacterException">The encoding cannot store the text,
    /// or the original bytes were not valid in it.</exception>
    public byte[] ToBytes()
    {
        if (IsUnavailable)
        {
            throw new InvalidOperationException(
                $"Text was not loaded: {UnavailableReason}. Repair or reload the source before saving this file.");
        }

        if (IsUnloadedBinary)
        {
            throw new InvalidOperationException(
                "Compiled map bytes are not loaded, so this file cannot be written from the editor. " +
                "Export the original from Assets, or save the source archive, which copies it unchanged.");
        }

        if (!_editedSinceLoad)
        {
            return (byte[])RawBytes.Clone();
        }

        string text = Document.Serialize();
        if (string.Equals(text, DecodedText, StringComparison.Ordinal))
        {
            return (byte[])RawBytes.Clone();
        }

        if (!DecodesLosslessly)
        {
            throw new UnsupportedCharacterException(DescribeLossyOriginal());
        }

        try
        {
            return WithBom(StrictEncoding().GetBytes(text));
        }
        catch (EncoderFallbackException)
        {
            throw new UnsupportedCharacterException(DescribeUnsupportedCharacter(text));
        }
    }

    /// <summary>Explains which character keeps the file from being saved, or null.</summary>
    internal string? UnsupportedCharacter()
    {
        if (!_editedSinceLoad)
        {
            return null;
        }

        string text = Document.Serialize();
        if (!string.Equals(text, DecodedText, StringComparison.Ordinal) && !DecodesLosslessly)
        {
            return DescribeLossyOriginal();
        }

        try
        {
            StrictEncoding().GetByteCount(text);
            return null;
        }
        catch (EncoderFallbackException)
        {
            return DescribeUnsupportedCharacter(text);
        }
    }

    /// <summary>Whether decoding <see cref="RawBytes"/> and re-encoding the result gives
    /// back the same bytes, as the asset inspector requires before text can be edited.
    /// A real U+FFFD round-trips; an invalid byte that decoded to U+FFFD does not.</summary>
    private bool DecodesLosslessly => _decodesLosslessly ??= Encoding.GetBytes(DecodedText)
        .AsSpan().SequenceEqual(RawBytes.AsSpan(BomLength));

    private string DescribeLossyOriginal()
    {
        byte[] roundTripped = Encoding.GetBytes(DecodedText);
        int offset = BomLength;
        while (offset < RawBytes.Length && offset - BomLength < roundTripped.Length &&
               RawBytes[offset] == roundTripped[offset - BomLength])
        {
            offset++;
        }

        return $"The original bytes are not valid {Encoding.WebName} text (first invalid byte at offset {offset}), " +
            "so saving edits would change untouched bytes. Export the original file instead, " +
            $"or replace its contents with valid {Encoding.WebName} text.";
    }

    // The default fallback silently writes "?" or a similar-looking letter.
    private Encoding StrictEncoding()
    {
        var strict = (Encoding)Encoding.Clone();
        strict.EncoderFallback = EncoderFallback.ExceptionFallback;
        return strict;
    }

    private string DescribeUnsupportedCharacter(string text)
    {
        foreach (var (index, length) in UnsupportedCharacters(text))
        {
            var before = text.AsSpan(0, index);
            int line = 1 + before.Count('\n') + before.Count('\r') - before.Count("\r\n");
            return $"Line {line} contains '{text.Substring(index, length)}' ({CodePoint(text, index, length)}), which " +
                $"this file's encoding ({Encoding.WebName}) cannot store. Replace or remove it.";
        }

        return $"The text contains a character that {Encoding.WebName} cannot store.";
    }

    private string SpellOutUnsupported(string text)
    {
        StringBuilder? result = null;
        int copied = 0;
        foreach (var (index, length) in UnsupportedCharacters(text))
        {
            result ??= new StringBuilder(text.Length + 16);
            result.Append(text, copied, index - copied).Append('<').Append(CodePoint(text, index, length)).Append('>');
            copied = index + length;
        }

        return result == null ? text : result.Append(text, copied, text.Length - copied).ToString();
    }

    private static string CodePoint(string text, int index, int length) =>
        $"U+{(length == 2 ? char.ConvertToUtf32(text, index) : text[index]):X4}";

    private IEnumerable<(int Index, int Length)> UnsupportedCharacters(string text)
    {
        // Encodes what it cannot store as nothing.
        var probe = (Encoding)Encoding.Clone();
        probe.EncoderFallback = new EncoderReplacementFallback(string.Empty);
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsAscii(text[i])) continue;

            int length = char.IsSurrogatePair(text, i) ? 2 : 1;
            if (probe.GetByteCount(text.AsSpan(i, length)) == 0) yield return (i, length);
            i += length - 1;
        }
    }

    private byte[] WithBom(byte[] body)
    {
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
