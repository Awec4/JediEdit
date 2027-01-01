using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

internal sealed class RenameProposal(LiteralOccurrence hit, string replacement, string? reason) : ViewModelBase
{
    public LiteralOccurrence Hit { get; } = hit;
    public string Replacement { get; } = replacement;
    public string? Reason { get; } = reason;
    private bool _accepted;
    public bool Accepted
    {
        get => _accepted;
        set => this.RaiseAndSetIfChanged(ref _accepted, value);
    }
    public bool Editable => Reason == null;
    public string Description => (Hit.Skin == null ? "Document" : "Stage skin") +
        $" · {Hit.Source.Source} · {Hit.File.EntryPath} · offset {Hit.Start}\n" +
        $"{Hit.Spelling} → {Replacement}" + (Editable ? "" : $" · Review only · {Reason}");
}

internal sealed class RenameReview : ViewModelBase
{
    internal RenameReview(AssetRow row, AssetEdit change, IReadOnlyList<RenameProposal> items, int gaps)
    {
        Row = row;
        Change = change;
        Items = items;
        Gaps = gaps;
        foreach (var item in items)
            item.PropertyChanged += (_, _) => this.RaisePropertyChanged(nameof(CanApply));
    }

    public AssetRow Row { get; }
    public AssetEdit Change { get; }
    public IReadOnlyList<RenameProposal> Items { get; }
    public int Gaps { get; }
    public bool CanApply => Items.Any(item => item.Editable && item.Accepted);
    public string Summary => $"{Row.Member.GamePath} → {Change.Destination}\n{Items.Count} matching literals. " +
        $"{Gaps} unresolved or unsupported inputs or names. Checked skins are staged together. Document edits have separate undo.";
}

public sealed partial class AssetBrowserViewModel
{
    /// <param name="Updated">Names in the text of this revision that reference edits already wrote.</param>
    private sealed record UndoText(GameFile File, string? Before, int Revision, (int Start, int Length)[] Updated);
    private readonly Stack<(AssetRow Row, UndoText[] Files)> _referenceUndo = new();
    public bool CanUndoReferences => _referenceUndo.Count != 0;
    public bool CanReviewReferences => profile != null && Selected is { IsNew: false, Deleted: false, Change: not null } row
        && row.Member.GamePath != row.GamePath;

    internal string ReferenceWarning(AssetRow? row = null, string? source = null) =>
        _referenceUndo.Any(batch => (row == null || batch.Row == row) &&
            (source == null || SameSource(batch.Row, source))) ?
            "\nEdited references will remain in the text editor. Use Undo reference edits separately." : "";

    internal async Task<RenameReview> ReviewReferencesAsync(CancellationToken token)
    {
        if (!CanReviewReferences) throw new InvalidOperationException("Select a staged rename from the loaded profile.");
        var row = Selected!;
        var change = row.Change!;
        var skins = GameImageDecoder.IsSupportedExtension(Path.GetExtension(row.Member.GamePath))
            ? _all.Where(r => !r.Deleted && !r.IsRoot && r.GamePath.EndsWith(".skin", StringComparison.OrdinalIgnoreCase))
                .Select(r => new SkinInput(r.Member, r.GamePath, r.Change, r.Ambiguous)).ToArray()
            : [];
        var (scan, skinScan) = await Task.Run(() =>
        {
            var documents = new ReferenceIndex(_templates).ScanLiterals(profile!, token);
            var materials = ReferenceIndex.ScanSkinLiterals(profile!, skins,
                (fileLimits ?? FileSizeLimits.Default).TextBytes, token, row.Member);
            return (documents, materials);
        }, token);
        var proposals = new List<RenameProposal>();
        var paths = profile!.ArchiveMembers.ToLookup(m => m.GamePath, StringComparer.OrdinalIgnoreCase);
        foreach (var hit in scan.Occurrences.Concat(skinScan.Occurrences).Where(h =>
                     h.Winner == row.Member || h.Alternatives.Contains(row.Member)))
        {
            token.ThrowIfCancellationRequested();
            string replacement = SpellDestination(hit, change.Destination!);
            proposals.Add(new(hit, replacement, ReviewOnly(row, hit, replacement, paths)));
        }
        return new(row, change, proposals, scan.Gaps.Count + skinScan.Gaps.Count);
    }

    private AssetRow? SkinRow(SkinInput input) => _all.FirstOrDefault(r => r.Member == input.Member &&
        r.GamePath == input.Path && ReferenceEquals(r.Change, input.Change));

    private static string SpellDestination(LiteralOccurrence hit, string destination)
    {
        string original = hit.Spelling.Replace('\\', '/');
        if (hit.Kind == "sound" && !original.TrimStart('/').StartsWith("sound/", StringComparison.OrdinalIgnoreCase)
            && hit.GamePath.StartsWith("sound/", StringComparison.OrdinalIgnoreCase)
            && destination.StartsWith("sound/", StringComparison.OrdinalIgnoreCase))
            destination = destination[6..];
        if (!Path.HasExtension(original) && Path.HasExtension(destination))
            destination = destination[..^Path.GetExtension(destination).Length];
        if (original.StartsWith('/')) destination = "/" + destination;
        if (!hit.Spelling.Contains('\\')) return destination;
        var separators = hit.Spelling.Where(c => c is '/' or '\\').ToArray();
        var result = destination.ToCharArray();
        int next = 0;
        for (int i = 0; i < result.Length; i++)
            if (result[i] == '/') result[i] = separators[Math.Min(next++, separators.Length - 1)];
        return new string(result);
    }

    private string? ReviewOnly(AssetRow row, LiteralOccurrence hit, string replacement,
        ILookup<string, AssetMember> paths)
    {
        if (!SameSource(row, hit.Source.Source)) return "Different source";
        if (hit.Skin is { } skin)
        {
            if (SkinRow(skin) is not { Ambiguous: false, Deleted: false } current || HasTextConflict(current))
                return "Skin changed, ambiguous or has unsaved text";
            if (replacement.Contains(',') || profile!.Shaders.ResolveReference(replacement) != null)
                return "The new path is ambiguous in a skin";
        }
        else if (_staged.Any(r => !r.IsNew && SameSource(r, hit.Source.Source) && r.Member.Index == hit.Source.MemberIndex))
            return "The document has staged asset changes";
        else if (UpdatedBefore(row, hit) is { } updated) return updated;
        if (!ReferenceIndex.CanPropose(profile!, hit, paths)) return "Ambiguous or stale reference";
        if (replacement.IndexOfAny(['"', '|', '*', '$', '%', '?', '{', '}']) >= 0 ||
            replacement.Any(char.IsWhiteSpace) && (hit.Start == 0 || hit.File.CurrentText[hit.Start - 1] != '"'))
            return "The new path cannot use the original token syntax";
        if (_all.Any(r => r != row && !r.Deleted && r.GamePath.Equals(row.GamePath, StringComparison.OrdinalIgnoreCase)) ||
            AssetReferences.FindSource(profile!, new(hit.Kind, replacement)) is { } other &&
            !other.EntryName.Replace('\\', '/').Equals(row.Member.GamePath, StringComparison.OrdinalIgnoreCase) &&
            !(hit.Skin == null && TakesPlaceOf(row, other)))
            return "The new name already resolves to another asset";
        return null;
    }

    /// <summary>The profile still has the old names. A renamed file can take the exact path that another
    /// member of its PK3 gives up in the same save.</summary>
    private bool TakesPlaceOf(AssetRow row, AssetSource other)
    {
        string path = other.EntryName.Replace('\\', '/');
        return other.ArchivePath != null && SameSource(row, other.ArchivePath) &&
            path.Equals(row.GamePath, StringComparison.OrdinalIgnoreCase) &&
            _staged.Any(r => r != row && !r.IsNew && !r.Deleted && SameSource(r, other.ArchivePath) &&
                r.Member.GamePath.Equals(path, StringComparison.OrdinalIgnoreCase) &&
                !r.GamePath.Equals(path, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>When names move from file to file, an updated name equals the old name of the next file.
    /// It must not move on with that file.</summary>
    private string? UpdatedBefore(AssetRow row, LiteralOccurrence hit)
    {
        var batches = _referenceUndo.Where(b => b.Files.Any(u => u.File == hit.File)).ToArray();
        if (batches.Length == 0) return null;
        var latest = batches[0].Files.First(u => u.File == hit.File);
        if (latest.Revision == hit.File.Revision)
            return latest.Updated.Any(u => u.Start < hit.Start + hit.Length && hit.Start < u.Start + u.Length)
                ? "Already updated for another renamed asset" : null;
        // Later edits moved the text, so the updated names can no longer be told apart.
        return batches.Any(b => b.Row != row && b.Row.GamePath.Equals(row.Member.GamePath, StringComparison.OrdinalIgnoreCase))
            ? "The document changed after another reference update to this name" : null;
    }

    /// <summary>Ranges of all updated names after <paramref name="edits"/>, which are in the text before them.</summary>
    private (int Start, int Length)[] UpdatedRanges(GameFile file, IEnumerable<RenameProposal> edits)
    {
        var earlier = _referenceUndo.SelectMany(b => b.Files).FirstOrDefault(u => u.File == file);
        var old = earlier?.Revision == file.Revision ? earlier.Updated : [];
        var all = old.Select(u => (u.Start, u.Length, NewLength: u.Length))
            .Concat(edits.Select(e => (e.Hit.Start, e.Hit.Length, NewLength: e.Replacement.Length))).OrderBy(r => r.Start);
        int shift = 0;
        var result = new List<(int, int)>();
        foreach (var (start, length, newLength) in all)
        {
            result.Add((start + shift, newLength));
            shift += newLength - length;
        }
        return result.ToArray();
    }

    internal void ApplyReferences(RenameReview review) => ApplyReferences(review, clearHistory: false);

    private void ApplyReferences(RenameReview review, bool clearHistory)
    {
        var edits = review.Items.Where(item => item.Accepted).ToArray();
        if (edits.Length == 0) { Status = "No references selected."; return; }
        var paths = profile!.ArchiveMembers.ToLookup(m => m.GamePath, StringComparer.OrdinalIgnoreCase);
        if (Selected != review.Row || !ReferenceEquals(review.Row.Change, review.Change) ||
            edits.Any(item => !item.Editable || ReviewOnly(review.Row, item.Hit, item.Replacement, paths) != null))
            throw new InvalidOperationException("A reference or rename changed. Review references again.");

        // Preflight every range, round trip and encoding before touching any live document.
        var skins = new List<Step>();
        var documents = new List<(GameFile File, string? Before, Models.Fa.FaDocument Document, (int, int)[] Updated)>();
        foreach (var group in edits.GroupBy(item => item.Hit.File))
        {
            var file = group.Key;
            var text = new StringBuilder(file.CurrentText);
            int end = text.Length;
            foreach (var item in group.OrderByDescending(item => item.Hit.Start))
            {
                var hit = item.Hit;
                if (hit.Start + hit.Length > end) throw new InvalidOperationException("Overlapping reference edits.");
                text.Remove(hit.Start, hit.Length).Insert(hit.Start, item.Replacement);
                end = hit.Start;
            }
            string result = text.ToString();
            var copy = file.Snapshot();
            copy.ReplaceDocument(copy.ParseText(result));
            if (copy.CurrentText != result) throw new InvalidOperationException("The edited text did not round trip.");
            byte[] bytes = copy.ToBytes();
            if (group.First().Hit.Skin is { } skin)
            {
                if (bytes.Length > (fileLimits ?? FileSizeLimits.Default).TextBytes)
                    throw new InvalidDataException($"Edited skin exceeds the text size limit · {skin.Path}.");
                var row = SkinRow(skin)!;
                var change = skin.Change ?? new AssetEdit(skin.Member, skin.Path);
                skins.Add(new(row, row.Change, change with { Payload = new TextReplacement(bytes, new(file.Encoding, file.BomLength)) }));
            }
            else documents.Add((file, file.EditedText, file.ParseText(result), UpdatedRanges(file, group)));
        }
        if (skins.Count > 0)
        {
            string source = review.Row.Member.Source;
            if (clearHistory) _histories.Remove(source);
            else if (PayloadBytes(skins) > HistoryLimit)
                throw new AssetHistoryLimitException(source, () => ApplyReferences(review, clearHistory: true));
            else RecordGroup(source, skins.ToArray());
            foreach (var step in skins) Stage(step.Row, step.After!, recording: false);
            KeepSourceSelected(review.Row);
        }
        foreach (var edit in documents)
        {
            edit.File.LabelNextEdit("Update renamed asset references", null);
            edit.File.ReplaceDocument(edit.Document);
        }
        var undo = documents.Select(p => new UndoText(p.File, p.Before, p.File.Revision, p.Updated)).ToArray();
        if (undo.Length > 0)
        {
            _referenceUndo.Push((review.Row, undo));
            ReferencesChanged(undo);
        }
        Status = $"Updated {edits.Length} references · {undo.Length} unsaved documents · {skins.Count} staged skins. The rename stays staged.";
    }

    internal void UndoReferences()
    {
        if (!_referenceUndo.TryPeek(out var batch)) return;
        if (batch.Files.Any(u => u.Revision != u.File.Revision || !profile!.Files.Contains(u.File)))
            throw new InvalidOperationException("A document changed after the reference edits. Undo them in the text editor.");
        _referenceUndo.Pop();
        foreach (var undo in batch.Files)
        {
            if (undo.Before == null) undo.File.RevertToOriginal();
            else
            {
                undo.File.LabelNextEdit("Undo renamed asset references", null);
                undo.File.ReplaceDocument(undo.File.ParseText(undo.Before));
            }
            foreach (var older in _referenceUndo)
            {
                int i = Array.FindIndex(older.Files, u => u.File == undo.File);
                if (i < 0) continue;
                older.Files[i] = older.Files[i] with { Revision = undo.File.Revision };
                break;
            }
        }
        ReferencesChanged(batch.Files);
        Status = "Reference edits undone. Staged assets are unchanged.";
    }

    private void ReferencesChanged(UndoText[] files)
    {
        ClearUsage();
        this.RaisePropertyChanged(nameof(CanUndoReferences));
        refreshDocuments?.Invoke(files.Select(u => u.File).ToArray());
        UpdateActions();
    }
}
