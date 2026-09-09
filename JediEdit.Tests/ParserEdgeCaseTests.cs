using System.Linq;
using JediEdit.Models.Fa;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// Locks down the parser shapes investigated in the 2026-09-07 audit (plan
/// items B14/B15): multi-line quoted values are a real format construct
/// (description in shipped .mbch files) and must keep parsing across lines, and
/// inline-brace blocks with trailing comments must build a correct tree while
/// round-tripping byte-identically.
/// </summary>
public class ParserEdgeCaseTests
{
    private static void AssertRoundTrips(string text)
    {
        Assert.Equal(text, FaParser.Parse(text).Serialize());
    }

    [Fact]
    public void MultiLineQuotedValue_ParsesAcrossLinesAndRoundTrips()
    {
        // Arena_anakin.mbch ships real multi-line quoted descriptions; the
        // close-quote search intentionally spans line endings.
        const string text = "description\t\"first line\r\n\r\nsecond line\"\r\nname\t\"x\"\r\n";
        AssertRoundTrips(text);

        var doc = FaParser.Parse(text);
        var description = doc.Tokens.OfType<FaKeyValueToken>().First(t => t.Key == "description");
        Assert.Contains("second line", description.Value);
        Assert.DoesNotContain("x", description.Value);
    }

    [Fact]
    public void InlineClose_WithTrailingComment_RoundTripsAndCloses()
    {
        const string text = "block { } // note\r\nnext 1\r\n";
        AssertRoundTrips(text);

        var block = FaParser.Parse(text).Tokens.OfType<FaBlockToken>().Single();
        Assert.True(block.IsClosed);
    }

    [Fact]
    public void InlineOpen_WithSameLineComment_ParsesChildren()
    {
        // Inline brace directly after the key (the "key { }" grammar shape),
        // with a trailing comment on the brace line.
        const string text = "key { // trailing\r\n\tchild 1\r\n}\r\n";
        AssertRoundTrips(text);

        var block = FaParser.Parse(text).Tokens.OfType<FaBlockToken>().Single();
        Assert.True(block.IsClosed);
        var child = block.Children.OfType<FaKeyValueToken>().Single();
        Assert.Equal("child", child.Key);
        Assert.Equal("1", child.Value);
    }

    [Fact]
    public void BlockCommentContainingBrace_DoesNotCloseTheBlock()
    {
        const string text = "block { /* } not a close */\r\n\tchild 1\r\n}\r\nafter 2\r\n";
        AssertRoundTrips(text);

        var doc = FaParser.Parse(text);
        var block = doc.Tokens.OfType<FaBlockToken>().Single();
        Assert.True(block.IsClosed);
        Assert.Single(block.Children.OfType<FaKeyValueToken>(), t => t.Key == "child");

        // The "after" key must stay a top-level sibling, not be swallowed.
        Assert.Equal("2", doc.Tokens.OfType<FaKeyValueToken>().Single(t => t.Key == "after").Value);
    }

    [Fact]
    public void UnterminatedQuote_AtEndOfInput_RoundTrips()
    {
        // Missing closing quote with no later quote anywhere: the value keeps
        // the rest of the input. Broken-file detection (M9 diagnostics) flags
        // the unterminated quote; the parser itself stays byte-stable.
        const string text = "name \"oops\r\n";
        AssertRoundTrips(text);
    }
}
