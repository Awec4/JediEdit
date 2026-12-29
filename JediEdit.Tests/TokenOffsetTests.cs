using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Tests;

public sealed class TokenOffsetTests
{
    [Theory]
    [InlineData("a.efx", "  Particle\r\n{\r\n shaders\r\n [\r\n   gfx/a\r\n   gfx/b\r\n ]\r\n}\r\n // end\r\n")]
    [InlineData("a.shader", " \"gfx/a\" { { map x } }\nsecond\n{\n// unfinished\n")]
    [InlineData("a.mbch", "ClassInfo\r\n{\r\n\tname \"test\"\r\n\thealth 100\r\n}\r\n")]
    public void EveryOffsetAgreesWithSerializedPrefix(string path, string text)
    {
        var file = new GameFile([0xef, 0xbb, 0xbf, .. System.Text.Encoding.UTF8.GetBytes(text)], path, null, null, 0);
        var doc = file.Document;
        void Check(List<FaToken> tokens, int start)
        {
            foreach (var token in tokens)
            {
                int indent = token switch
                {
                    FaBlockToken b => b.LeadingWhitespace.Length,
                    FaKeyValueToken kv => kv.LeadingWhitespace.Length,
                    FaListToken l => l.LeadingWhitespace.Length,
                    FaListItemToken item => item.LeadingWhitespace.Length,
                    _ => 0
                };
                Assert.Equal(start + indent, doc.OffsetOf(token));
                if (token is FaBlockToken block)
                    Assert.Equal(tokens == doc.Tokens ? start + indent : -1, doc.OffsetOf(block));
                var children = token switch { FaBlockToken b => b.Children, FaListToken l => l.Children, _ => null };
                if (children is { Count: > 0 })
                    Check(children, start + token.RawText.IndexOf(FaSerializer.Serialize(children), StringComparison.Ordinal));
                start += token.RawText.Length;
            }
        }
        Check(doc.Tokens, 0);
        Assert.Equal(file.RawBytes, file.ToBytes());
    }

    [Fact]
    public void InsertReplacementAndRevertInvalidatePositions()
    {
        var file = new GameFile([0xef, 0xbb, 0xbf, .. "a\r\n{\r\n}\r\nb\r\n{\r\n}\r\n"u8], "x.sab", null, null, 0);
        var doc = file.Document;
        var target = doc.FindBlock("b")!;
        int original = doc.OffsetOf(target);
        doc.AddValue("a", "name", "new", false);
        Assert.True(doc.OffsetOf(target) > original);
        file.ReplaceDocument(file.ParseText("// moved\r\n" + doc.Serialize()));
        Assert.Equal(-1, file.Document.OffsetOf(target));
        Assert.Equal(doc.OffsetOf(target) + 10, file.Document.OffsetOf(file.Document.FindBlock("b")!));
        file.RevertToOriginal();
        Assert.Equal(original, file.Document.OffsetOf(file.Document.FindBlock("b")!));
    }

    [Fact]
    public void DirectEditsInvalidateCachedPositionsBeforeTheFileIsMarkedEdited()
    {
        var file = new GameFile("Particle\n{\n life 1\n shaders\n [\n gfx/a\n ]\n}\nTail\n{\n}\n"u8.ToArray(),
            "test.efx", null, null, 0);
        var doc = file.Document;
        var first = doc.FindBlock("Particle")!;
        var last = doc.FindBlock("Tail")!;
        void Check() => Assert.Equal(doc.Serialize().IndexOf("Tail", StringComparison.Ordinal), doc.OffsetOf(last));

        Check();
        var pair = first.Children.OfType<FaKeyValueToken>().Single();
        pair.SetValue("1234", quoted: true);
        Check();
        first.Children.OfType<FaListToken>().Single().Items.Single().SetValue("gfx/different");
        Check();
        first.InsertDirective("delay", "200");
        Check();
        FaDocument.RemoveLine(first.Children, first.Children.IndexOf(pair));
        Check();
        Assert.Equal(-1, doc.OffsetOf(pair));
    }

    [Fact]
    public void AllBlockPositionsAllocateLinearly()
    {
        foreach (int count in new[] { 500, 1000, 2000 })
        {
            const string block = "block\n{\n key value\n}\n";
            var doc = FaParser.Parse(string.Concat(Enumerable.Repeat(block, count)));
            long start = GC.GetAllocatedBytesForCurrentThread();
            int position = 0;
            foreach (var token in doc.Tokens)
            {
                if (doc.OffsetOf(token) != position) Assert.Fail("Unexpected position");
                position += block.Length;
            }
            Assert.True(GC.GetAllocatedBytesForCurrentThread() - start < count * 600L);
        }
    }

    [Fact]
    public void RawBlockCommitInvalidatesPositionsBeforeTheParentCommit()
    {
        var doc = FaParser.Parse("first\r\n{\r\n key old\r\n}\r\nsecond\r\n{\r\n}\r\n");
        var first = doc.FindBlock("first")!;
        var second = doc.FindBlock("second")!;
        var removed = Assert.Single(first.Children);
        var edit = new ViewModels.FormRawBlockViewModel(first) { Value = " key much-longer\n" };
        Assert.True(doc.OffsetOf(second) > 0);

        Assert.True(edit.Commit());
        Assert.Equal(-1, doc.OffsetOf(removed));
        Assert.Equal(doc.Serialize().IndexOf("second", StringComparison.Ordinal), doc.OffsetOf(second));
    }

    [Fact]
    public void SharedTokensKeepTheirFirstMatchingPosition()
    {
        var doc = FaParser.Parse("parent\n{\n child\n {\n }\n}\n");
        var child = doc.FindBlock("child")!;
        doc.Tokens.Add(child);
        doc.Tokens.Add(child);
        string text = doc.Serialize();
        int first = text.IndexOf("child", StringComparison.Ordinal);
        Assert.Equal(first, doc.OffsetOf((FaToken)child));
        Assert.Equal(text.IndexOf("child", first + 1, StringComparison.Ordinal), doc.OffsetOf(child));
    }
}
