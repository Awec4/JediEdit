using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal sealed class IssueExample
{
    private readonly GameFile _file;
    private readonly FormatTemplate _template;
    private readonly EnumDataService _enums;
    private readonly DiagnosticIssue _issue;
    internal string Text { get; }
    internal string Summary { get; }

    internal static bool Local(DiagnosticIssue issue) => UnsupportedReason(issue) == null;

    internal static string? UnsupportedReason(DiagnosticIssue issue) => issue.Code switch
    {
        DiagnosticCodes.UnknownText or DiagnosticCodes.ListNotExpected or DiagnosticCodes.EmptyList =>
            "Examples cannot preserve unrecognized text or list tokens.",
        DiagnosticCodes.SizeLimitExceeded or DiagnosticCodes.SizeLimitApproaching when issue.Location == "(file)" =>
            "Reducing the file changes the size being checked.",
        DiagnosticCodes.MouseYawAmplifiesDamageRoll or DiagnosticCodes.PilotWeaponMismatch or
            DiagnosticCodes.UnsupportedPilotWeaponSlot or DiagnosticCodes.TooManyPilotWeapons =>
            "The example scanner does not run vehicle checks.",
        _ when issue.Related != null || issue.Code.StartsWith("JE4", StringComparison.Ordinal) ||
            issue.Code == DiagnosticCodes.MemberNotLoaded =>
            "Examples require a readable file and a check independent of other assets.",
        _ => null
    };

    private static string? Key(DiagnosticIssue issue) => issue.Key ??
        (issue.Location.Contains(':') ? issue.Location.Split(':')[^1] : null);

    internal IssueExample(GameFile file, DiagnosticIssue issue, FormatTemplate template, EnumDataService enums)
    {
        if (UnsupportedReason(issue) is { } reason) throw new InvalidOperationException(reason);
        (_file, _template, _enums, _issue) = (file, template, enums, issue);
        string? key = Key(issue);
        var document = file.ParseText(file.CurrentText);
        bool Matches() => Reproduces(document.Serialize());
        // Isolate the offending entry before reducing its children. Work only on a private parse.
        var roots = document.Tokens.ToArray();
        int selected = issue.TargetBlock == null ? -1 : file.Document.Tokens.IndexOf(issue.TargetBlock);
        foreach (var root in roots.OfType<FaBlockToken>().OrderByDescending(b =>
                     selected >= 0 ? ReferenceEquals(roots[selected], b) :
                     b.Key == issue.BlockKey || issue.Location.StartsWith(b.Key + ":", StringComparison.Ordinal)))
        {
            document.Tokens.Clear();
            document.Tokens.Add(root);
            if (Matches()) break;
            document.Tokens.Clear();
            document.Tokens.AddRange(roots);
        }

        void TryReplace(string original, string replacement, Action<string> set)
        {
            if (original == replacement) return;
            set(replacement);
            if (!Matches()) set(original);
        }

        void StripComment(string text, Action<string> set)
        {
            if (text.Length > 0)
                TryReplace(text, text.Split(["//", "/*"], 2, StringSplitOptions.None)[0], set);
        }

        void Reduce(List<FaToken> tokens, bool top)
        {
            // Most diagnostics need just one key. Try that first to avoid scanning a large
            // entry once per unrelated field.
            var all = tokens.ToArray();
            tokens.RemoveAll(t => t is not (FaKeyValueToken or FaBlockToken));
            tokens.RemoveAll(t => t is FaKeyValueToken v && !string.Equals(v.Key, key, StringComparison.OrdinalIgnoreCase));
            if (!Matches())
            {
                tokens.Clear();
                tokens.AddRange(all);
            }
            for (int i = tokens.Count - 1; i >= 0; --i)
            {
                var token = tokens[i];
                tokens.RemoveAt(i);
                if (Matches()) continue;
                tokens.Insert(i, token);
                if (token is FaBlockToken block)
                {
                    TryReplace(block.OpenGapRaw, "", s => block.OpenGapRaw = s);
                    StripComment(block.HeaderTrailingWhitespace, s => block.HeaderTrailingWhitespace = s);
                    StripComment(block.BraceTrailing, s => block.BraceTrailing = s);
                    StripComment(block.CloseTrailing, s => block.CloseTrailing = s);
                    if (top && template.IsBlockEntries && block.Key.Length > 0)
                        TryReplace(block.Key, "example", s => block.Key = s);
                    if (block.HeaderValue.Length > 0)
                        TryReplace(block.HeaderValue, "example", s => block.HeaderValue = s);
                    Reduce(block.Children, false);
                }
                else if (token is FaKeyValueToken value)
                {
                    TryReplace(value.TrailingComment, "", s => value.TrailingComment = s);
                    if ((!string.Equals(value.Key, key, StringComparison.OrdinalIgnoreCase) ||
                         issue.Code == DiagnosticCodes.UnknownKey) && value.HasValue)
                        TryReplace(value.Value, "example", s => value.Value = s);
                }
            }
        }

        Reduce(document.Tokens, true);
        Text = document.Serialize();
        if (!Reproduces(Text)) throw new InvalidOperationException("This issue could not be reproduced in a neutral single-file example.");
        var cause = document.Descendants().OfType<FaKeyValueToken>()
            .FirstOrDefault(v => string.Equals(v.Key, key, StringComparison.OrdinalIgnoreCase));
        Summary = $"Expected {issue.Code} · {file.Encoding.WebName} · " +
            (cause == null ? "Check the block structure" : $"Retained {cause.Key} = {cause.Value}");
    }

    private bool SameIssue(DiagnosticIssue candidate) =>
        candidate.Code == _issue.Code && string.Equals(Key(candidate), Key(_issue), StringComparison.OrdinalIgnoreCase) &&
        (_issue.Token == null || candidate.Token?.Value == _issue.Token.Value);

    private bool Reproduces(string text) =>
        FileDiagnosticsService.Scan(_file.ParseText(text), _template, _enums).Any(SameIssue);

    internal void Export(string path)
    {
        var encoding = (System.Text.Encoding)_file.Encoding.Clone();
        encoding.EncoderFallback = System.Text.EncoderFallback.ExceptionFallback;
        byte[] bytes = [.. _file.RawBytes.AsSpan(0, _file.BomLength), .. encoding.GetBytes(Text)];
        var copy = new GameFile(bytes, _file.EntryPath, null, null, 0);
        if (copy.CurrentText != Text || !FileDiagnosticsService.Scan(copy.Document, _template, _enums)
            .Any(SameIssue))
            throw new InvalidDataException("The exported bytes no longer reproduce the expected diagnostic.");
        SaveService.WriteAtomically(path, false, temp => File.WriteAllBytes(temp, bytes));
    }
}
