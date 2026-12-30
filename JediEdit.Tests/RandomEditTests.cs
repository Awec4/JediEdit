using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// AUD-20: random edit sequences over generated documents. Each step applies
/// one document operation (set, clear, add or remove a key or block, add a
/// shader stage, or revert), then checks that the text round-trips through
/// the parser, that the reparsed values match, and that every token outside
/// the edited part kept its raw text (ignoring a line ending or indent the
/// edit itself lends a neighbour). A failure reports the seed and the steps
/// that led to it, so it can be replayed as a fixed case.
/// The default run is a few hundred steps and finishes well under five
/// seconds; set JEDIEDIT_RANDOM_EDIT_SEEDS and JEDIEDIT_RANDOM_EDIT_STEPS
/// to run a longer one.
/// </summary>
public class RandomEditTests
{
    private const int DefaultSeeds = 25;
    private const int DefaultSteps = 40;

    [Fact]
    public void RandomEditSequences_PreserveUntouchedBytes()
    {
        int seeds = EnvInt("JEDIEDIT_RANDOM_EDIT_SEEDS", DefaultSeeds);
        int steps = EnvInt("JEDIEDIT_RANDOM_EDIT_STEPS", DefaultSteps);
        var failures = new List<string>();

        for (int seed = 0; seed < seeds; seed++)
        {
            try
            {
                RunSequence(seed, steps);
            }
            catch (Exception ex)
            {
                failures.Add(ex.Message);
                if (failures.Count >= 3)
                {
                    break;
                }
            }
        }

        Assert.True(failures.Count == 0,
            "Random edit sequence failures (first 3):\n" + string.Join("\n\n", failures) +
            "\nSeed and step log per failure above; replay a seed with " +
            "JEDIEDIT_RANDOM_EDIT_SEEDS=<seed+1> (seeds run from 0).");
    }

    private static int EnvInt(string name, int fallback) =>
        int.TryParse(Environment.GetEnvironmentVariable(name), out int value) && value > 0 ? value : fallback;

    private static void RunSequence(int seed, int steps)
    {
        var rng = new Random(seed);
        var generated = Generate(rng, seed);
        var file = new GameFile(generated.Bytes, generated.EntryPath, null, null, 0);
        string originalText = file.CurrentText;
        Assert.Equal(generated.Text, originalText);

        var log = new List<string>();
        try
        {
            // The generated document itself must round-trip untouched.
            Assert.Equal(generated.Text, file.ParseText(file.CurrentText).Serialize());

            for (int step = 0; step < steps; step++)
            {
                ApplyRandomStep(rng, file, log);
            }

            file.RevertToOriginal();
            log.Add("final revert");
            Assert.Equal(originalText, file.CurrentText);
            Assert.Equal(generated.Bytes, file.ToBytes());
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"seed={seed} entry={generated.EntryPath} steps [{string.Join(", ", log)}]: {ex.Message}\n" +
                $"original text:\n{generated.Text}", ex);
        }
    }

    // ---- one random edit, with the untouched-bytes check around it ----

    private static void ApplyRandomStep(Random rng, GameFile file, List<string> log)
    {
        var document = file.Document;
        var snapshot = document.Descendants().ToDictionary(t => t, t => t.RawText);
        var parents = ParentMap(document);
        var pairs = PairsInScopes(document, parents);
        var blocks = document.Descendants().OfType<FaBlockToken>().ToList();
        bool isShader = file.Extension == ".shader";
        int choice = rng.Next(0, 10);

        var changed = new HashSet<FaToken>();
        var removed = new HashSet<FaToken>();
        // Tokens whose indent or line ending the edit itself may lend: only
        // these neighbours may differ from their snapshot, and only so.
        var lentAllowed = new HashSet<FaToken>();
        string description;

        void Allow(FaToken? token)
        {
            for (FaToken? current = token; current != null; current = parents.GetValueOrDefault(current))
            {
                changed.Add(current);
            }
        }

        List<FaToken> SiblingsOf(FaToken token) =>
            parents.GetValueOrDefault(token) switch
            {
                FaBlockToken block => block.Children,
                FaListToken list => list.Children,
                _ => document.Tokens
            };

        void AllowLentNeighbours(FaToken token)
        {
            var siblings = SiblingsOf(token);
            int index = siblings.IndexOf(token);
            if (index > 0)
            {
                lentAllowed.Add(siblings[index - 1]);
            }

            if (index >= 0 && index + 1 < siblings.Count)
            {
                lentAllowed.Add(siblings[index + 1]);
            }
        }

        void AllowLentLast(FaBlockToken? scope)
        {
            var last = ScopeTokens(document, scope).LastOrDefault();
            if (last != null)
            {
                lentAllowed.Add(last);
            }
        }

        switch (choice)
        {
            case 0 when pairs.Count > 0:
            {
                var (scope, pair) = pairs[rng.Next(pairs.Count)];
                string value = RandomValue(rng, out bool quoted);
                // A pair that shares its line reads the rest of the line as its
                // value, so an unquoted set there would swallow the next pair.
                var scopeTokens0 = ScopeTokens(document, scope);
                int pairIndex = scopeTokens0.IndexOf(pair);
                if (pair.LineEnding.Length == 0 && pairIndex >= 0 && pairIndex + 1 < scopeTokens0.Count)
                {
                    quoted = true;
                }
                description = $"set {scope?.Key ?? "<root>"}/{pair.Key}={value}";
                document.SetValue(scope?.Key, pair.Key, value, quoted, scope);
                // SetValue updates the first occurrence; the scope list only holds those.
                Allow(pair);
                AllowLentNeighbours(pair);
                break;
            }
            case 1 when pairs.Count > 0:
            {
                var (scope, pair) = pairs[rng.Next(pairs.Count)];
                description = $"clear {scope?.Key ?? "<root>"}/{pair.Key}";
                var scopeTokens = ScopeTokens(document, scope);
                foreach (var token in scopeTokens.OfType<FaKeyValueToken>()
                             .Where(t => t.Key.Equals(pair.Key, StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    removed.Add(token);
                    Allow(scope);
                    AllowLentNeighbours(token);
                }

                document.RemoveValueAll(scope != null ? scope.Key : null, pair.Key, scope);
                break;
            }
            case 2:
            {
                var scope = RandomScope(rng, blocks);
                string key = pairs.Count > 0 && rng.Next(2) == 0
                    ? pairs[rng.Next(pairs.Count)].Pair.Key
                    : $"new{rng.Next(1000)}";
                string value = RandomValue(rng, out bool quoted);
                description = $"add {scope?.Key ?? "<root>"}/{key}={value}";
                // AddValue inserts after the last same-key pair, else at the end;
                // that preceding pair is the one lent a line ending.
                var lastSameKey = ScopeTokens(document, scope).OfType<FaKeyValueToken>()
                    .LastOrDefault(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
                if (lastSameKey != null)
                {
                    lentAllowed.Add(lastSameKey);
                }
                else
                {
                    AllowLentLast(scope);
                }

                document.AddValue(scope?.Key, key, value, quoted, scope);
                Allow(scope);
                break;
            }
            case 3 when blocks.Count > 0:
            {
                var block = blocks[rng.Next(blocks.Count)];
                var parent = parents.GetValueOrDefault(block) as FaBlockToken;
                description = $"remove block {block.Key}";
                foreach (var token in FaDocument.DescendantsOf(block))
                {
                    removed.Add(token);
                }

                removed.Add(block);
                Allow(parent);
                AllowLentNeighbours(block);
                document.RemoveBlock(block, parent);
                break;
            }
            case 4:
            {
                // A material cannot hold a named block (it reparses as a directive
                // plus a stage), so shader files only gain blocks at the root.
                var named = blocks.Where(b => !b.IsAnonymous).ToList();
                var parent = !isShader && named.Count > 0 && rng.Next(4) > 0 ? named[rng.Next(named.Count)] : null;
                string key = $"added{rng.Next(100000)}";
                description = $"add block {parent?.Key ?? "<root>"}/{key}";
                AllowLentLast(parent);
                var block = document.AddBlock(key, parent);
                string value = RandomValue(rng, out bool quoted);
                document.SetValue(key, "inner", value, quoted, block);
                Allow(parent);
                changed.Add(block);
                break;
            }
            case 5 when isShader && blocks.Any(b => !b.IsAnonymous):
            {
                var parent = blocks.Where(b => !b.IsAnonymous).ToList()[rng.Next(blocks.Count(b => !b.IsAnonymous))];
                description = $"add stage to {parent.Key}";
                var stage = new FaBlockToken
                {
                    BraceOnSameLine = true,
                    LeadingWhitespace = parent.ChildIndent,
                    BraceLineEnding = parent.PreferredLineEnding,
                    CloseLeadingWhitespace = parent.ChildIndent,
                    CloseLineEnding = parent.PreferredLineEnding
                };
                stage.InsertDirective("map", $"gfx/stage{rng.Next(1000)}");
                AllowLentLast(parent);
                parent.InsertChild(parent.Children.Count, stage);
                Allow(parent);
                changed.Add(stage);
                break;
            }
            case 6:
            {
                log.Add("revert");
                file.RevertToOriginal();
                return;
            }
            case 7 when isShader && blocks.Count > 0:
            {
                var block = blocks[rng.Next(blocks.Count)];
                description = $"insert directive in {block.Key}";
                var added = block.InsertDirective($"dir{rng.Next(1000)}", "on");
                int index = block.Children.IndexOf(added);
                if (index > 0) lentAllowed.Add(block.Children[index - 1]);
                Allow(block);
                break;
            }
            case 8 when !isShader && blocks.Count > 0:
            {
                // The raw block editor replaces everything between the braces.
                var block = blocks[rng.Next(blocks.Count)];
                description = $"replace content of {block.Key}";
                foreach (var token in FaDocument.DescendantsOf(block))
                {
                    removed.Add(token);
                }

                string content = string.Concat(Enumerable.Range(0, rng.Next(0, 4)).Select(i => rng.Next(4) switch
                {
                    0 => "\t// raw note\n",
                    1 => " \n",
                    2 => "\t/* raw */\n",
                    _ => $"\traw{i} \"x\"\n"
                }));
                block.ReplaceChildren(FaParser.ParseFragment(content), block.BraceTrailing, block.BraceLineEnding);
                Allow(block);
                break;
            }
            default:
            {
                // No applicable edit (for example an empty document): set at the root.
                string value = RandomValue(rng, out bool quoted);
                string rootKey = $"rootkey{rng.Next(1000)}";
                description = $"set <root>/{rootKey}={value}";
                var existingRoot = FaDocument.FindEffective(document.Tokens, rootKey, lastWins: false);
                if (existingRoot != null)
                {
                    Allow(existingRoot);
                    AllowLentNeighbours(existingRoot);
                }
                else
                {
                    AllowLentLast(null);
                }

                document.SetValue(null, rootKey, value, quoted);
                break;
            }
        }

        log.Add(description);
        file.MarkEdited();
        AssertUntouched(document, file, snapshot, changed, removed, lentAllowed, description);
    }

    /// <summary>Pairs that SetValue would update (the effective occurrence of their key per scope).</summary>
    private static List<(FaBlockToken? Scope, FaKeyValueToken Pair)> PairsInScopes(
        FaDocument document, Dictionary<FaToken, FaToken?> parents)
    {
        var result = new List<(FaBlockToken?, FaKeyValueToken)>();
        foreach (var group in document.Descendants().OfType<FaKeyValueToken>()
                     .GroupBy(t => parents.GetValueOrDefault(t) as FaBlockToken))
        {
            var scope = group.Key;
            var tokens = ScopeTokens(document, scope);
            foreach (var pair in group)
            {
                if (ReferenceEquals(FaDocument.FindEffective(tokens, pair.Key, lastWins: false), pair))
                {
                    result.Add((scope, pair));
                }
            }
        }

        return result;
    }

    private static List<FaToken> ScopeTokens(FaDocument document, FaBlockToken? scope) =>
        scope?.Children ?? document.Tokens;

    private static FaBlockToken? RandomScope(Random rng, List<FaBlockToken> blocks) =>
        blocks.Count > 0 && rng.Next(4) > 0 ? blocks[rng.Next(blocks.Count)] : null;

    private static Dictionary<FaToken, FaToken?> ParentMap(FaDocument document)
    {
        var parents = new Dictionary<FaToken, FaToken?>();

        void Walk(List<FaToken> tokens, FaToken? parent)
        {
            foreach (var token in tokens)
            {
                parents[token] = parent;
                switch (token)
                {
                    case FaBlockToken block:
                        Walk(block.Children, block);
                        break;
                    case FaListToken list:
                        Walk(list.Children, list);
                        break;
                }
            }
        }

        Walk(document.Tokens, null);
        return parents;
    }

    private static void AssertUntouched(FaDocument document, GameFile file,
        Dictionary<FaToken, string> before, HashSet<FaToken> changed, HashSet<FaToken> removed,
        HashSet<FaToken> lentAllowed, string description)
    {
        string text = document.Serialize();
        var reparsed = file.ParseText(text);
        Assert.True(text == reparsed.Serialize(),
            $"{description}: reparsing changed the text.\nAfter: {text}\nReparsed: {reparsed.Serialize()}");

        var current = document.Descendants().ToList();
        var reparsedTokens = reparsed.Descendants().ToList();
        Assert.True(current.Count == reparsedTokens.Count,
            $"{description}: token count changed on reparse ({current.Count} -> {reparsedTokens.Count}).\n" +
            $"Current: {DumpTokens(current)}\nReparsed: {DumpTokens(reparsedTokens)}\n{text}");
        for (int i = 0; i < current.Count; i++)
        {
            Assert.True(FaDocument.DeepEquals(current[i], reparsedTokens[i]),
                $"{description}: token {i} ({current[i].Kind}) differs after reparse.\nBefore: {current[i].RawText}\nAfter: {reparsedTokens[i].RawText}\n{text}");
        }

        var currentSet = current.ToHashSet();
        foreach (var (token, raw) in before)
        {
            if (changed.Contains(token))
            {
                continue;
            }

            if (!currentSet.Contains(token))
            {
                // A comment or blank line that became first joins the brace line.
                bool absorbed = lentAllowed.Contains(token) && token is (FaCommentToken or FaBlankToken) &&
                                text.Contains(raw, StringComparison.Ordinal);
                Assert.True(removed.Contains(token) || absorbed,
                    $"{description}: token vanished outside the edit: {raw}\n{text}");
                continue;
            }

            if (lentAllowed.Contains(token))
            {
                Assert.True(NormalizedEqual(raw, token.RawText),
                    $"{description}: neighbour token changed beyond a lent line ending or indent.\nBefore: {raw}\nAfter: {token.RawText}\n{text}");
            }
            else
            {
                Assert.Equal(raw, token.RawText);
            }
        }
    }

    private static string DumpTokens(IEnumerable<FaToken> tokens) =>
        string.Join(" | ", tokens.Select(t => $"{t.Kind}({t.RawText.Replace("\r", "\\r").Replace("\n", "\\n")})"));

    /// <summary>Equal up to the line ending and indent the edit mechanism may lend a neighbour.</summary>
    private static bool NormalizedEqual(string before, string after)
    {
        static string Trim(string text) => text.Trim(' ', '\t', '\r', '\n');
        // Only leading indent and the trailing line break may differ; interior
        // spacing and comments must match exactly.
        return string.Equals(Trim(before), Trim(after), StringComparison.Ordinal)
               && (before == after
                   || before.TrimEnd('\r', '\n') == after.TrimEnd('\r', '\n')
                   || before.TrimStart(' ', '\t') == after.TrimStart(' ', '\t'));
    }

    // ---- document generation ----

    private sealed record Generated(string Text, byte[] Bytes, string EntryPath);

    private static string RandomValue(Random rng, out bool quoted)
    {
        quoted = rng.Next(3) == 0;
        string value = rng.Next(6) switch
        {
            0 => rng.Next(10000).ToString(),
            1 => $"value{rng.Next(1000)}",
            2 => "",
            3 => $"flag{rng.Next(10)}|flag{rng.Next(10)} lower{rng.Next(10)}",
            4 => (rng.Next(100) / 10f).ToString(System.Globalization.CultureInfo.InvariantCulture),
            _ => $"some words {rng.Next(100)}"
        };
        // An empty value or one with spaces only reads back as one value quoted.
        if (value.Length == 0 || value.Contains(' '))
        {
            quoted = true;
        }

        return value;
    }

    private static Generated Generate(Random rng, int seed)
    {
        bool isShader = seed % 2 == 1;
        string entryPath = isShader ? "rand.shader" : "rand.mbch";
        bool mixedEndings = seed % 3 != 0;
        string NextEol() => mixedEndings && rng.Next(5) < 2 ? "\n" : "\r\n";
        var text = new StringBuilder();

        void Line(string content) => text.Append(content).Append(NextEol());
        string Indent() => rng.Next(2) == 0 ? "\t" : " ";

        string Pair(bool forceQuotedEmpty = false, bool allowComment = true, bool forceQuote = false)
        {
            string key = $"key{rng.Next(0, 9)}";
            if (forceQuotedEmpty)
            {
                return $"{Indent()}{key} \"\"";
            }

            string value = RandomValue(rng, out bool quoted);
            if (forceQuote)
            {
                quoted = true;
            }

            string rendered = quoted ? $"\"{value}\"" : value;
            string token = value.Length == 0 && !quoted ? $"{Indent()}{key}" : $"{Indent()}{key} {rendered}";
            if (allowComment && rng.Next(4) == 0)
            {
                token += $" // note{rng.Next(100)}";
            }

            return token;
        }

        void Block(int index, bool forceNested)
        {
            string key = isShader ? $"gfx/mat{seed}_{index}" : index == 0 ? "ClassInfo" : $"WeaponInfo{index}";
            int style = rng.Next(4);
            int pairs = rng.Next(2, 6);
            if (style == 2)
            {
                // One-line block.
                // One-line pairs need quoted values to stay separate pairs.
                string inner = string.Join(" ", Enumerable.Range(0, pairs).Select(_ => Pair(allowComment: false, forceQuote: true).Trim()));
                Line($"{key} {{ {inner} }}");
                return;
            }

            // Style 3 starts its content on the brace line and continues below.
            Line(style switch
            {
                0 => key,
                3 => $"{key} {{ {Pair(allowComment: false, forceQuote: true).Trim()}",
                _ => $"{key} {{"
            });
            if (style == 0)
            {
                Line("{");
            }

            for (int i = 0; i < pairs; i++)
            {
                if (i == 1 && forceNested && !isShader)
                {
                    Line($"{Indent()}Nested{index}");
                    Line($"{Indent()}{{");
                    for (int j = 0; j < rng.Next(1, 4); j++)
                    {
                        Line(Pair());
                    }

                    Line($"{Indent()}}}");
                    continue;
                }

                switch (rng.Next(12))
                {
                    case 0 or 1: Line($"{Indent()}// comment {rng.Next(100)}"); break;
                    case 2: Line($"{Indent()}/* comment {rng.Next(100)} */"); break;
                    case 3: Line(rng.Next(2) == 0 ? string.Empty : Indent()); break;
                }

                Line(Pair(forceQuotedEmpty: index == 0 && i == 0));
            }

            if (isShader)
            {
                for (int s = 0; s < (index == 0 ? 2 : rng.Next(0, 3)); s++)
                {
                    if (s == 0 && index == 0)
                    {
                        Line($"{{ map \"gfx/stage {s}\" }}");
                    }
                    else
                    {
                        Line("{");
                        Line(Pair());
                        Line(Pair());
                        Line("}");
                    }
                }
            }

            Line(style == 3 ? $"{Indent()}}}" : "}");
        }

        Line($"// seed {seed}");
        int blocks = rng.Next(1, 4);
        for (int i = 0; i < blocks; i++)
        {
            Block(i, forceNested: i == 0);
            if (rng.Next(3) == 0)
            {
                Line(string.Empty);
            }
        }

        string body = text.ToString();
        if (seed % 4 == 0)
        {
            body = body.TrimEnd('\r', '\n');
        }

        if (seed % 5 == 4)
        {
            body = body.Replace("key0", "café", StringComparison.Ordinal);
        }

        // The UTF-16 forms are preamble-free, as the detector assumes: the BOM
        // bytes are added by hand below.
        Encoding encoding = EncodingDetector.Utf8NoBom;
        byte[] bom = [];
        if (seed % 5 == 1)
        {
            bom = EncodingDetector.Utf8NoBom.GetPreamble();
        }
        else if (seed % 5 == 2)
        {
            encoding = new UnicodeEncoding(bigEndian: false, byteOrderMark: false);
            bom = Encoding.Unicode.GetPreamble();
        }
        else if (seed % 5 == 3)
        {
            encoding = new UnicodeEncoding(bigEndian: true, byteOrderMark: false);
            bom = Encoding.BigEndianUnicode.GetPreamble();
        }
        else if (seed % 5 == 4)
        {
            encoding = EncodingDetector.Windows1252;
        }

        byte[] bytes = [.. bom, .. encoding.GetBytes(body)];
        return new Generated(body, bytes, entryPath);
    }
}
