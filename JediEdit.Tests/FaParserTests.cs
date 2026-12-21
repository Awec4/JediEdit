using JediEdit.Models.Fa;
using Xunit;

namespace JediEdit.Tests;

public class FaParserTests
{
    [Fact]
    public void ParsesKeyValue_QuotedAndPlain()
    {
        var doc = FaParser.Parse("name\t\t\"kyle\"\r\nmaxhealth 115\r\n");
        var tokens = doc.Tokens;
        Assert.Equal(2, tokens.Count);

        var name = Assert.IsType<FaKeyValueToken>(tokens[0]);
        Assert.Equal("name", name.Key);
        Assert.Equal("kyle", name.Value);
        Assert.True(name.IsValueQuoted);
        Assert.Equal("\t\t", name.KeySeparator);

        var health = Assert.IsType<FaKeyValueToken>(tokens[1]);
        Assert.Equal("maxhealth", health.Key);
        Assert.Equal("115", health.Value);
        Assert.False(health.IsValueQuoted);
    }

    [Fact]
    public void ParsesNamedBlock_WithBraceOnNextLine()
    {
        var doc = FaParser.Parse("ClassInfo\r\n{\r\n\tname\t\t\"kyle\"\r\n}\r\n");
        var block = Assert.IsType<FaBlockToken>(doc.Tokens.Single());
        Assert.Equal("ClassInfo", block.Key);
        Assert.True(block.IsClosed);
        var kv = Assert.IsType<FaKeyValueToken>(block.Children.Single());
        Assert.Equal("name", kv.Key);
        Assert.Equal("kyle", kv.Value);
    }

    [Fact]
    public void ParsesNamedBlock_WithHeaderValue()
    {
        var doc = FaParser.Parse("attackDefinition main\r\n{\r\n\tdamage 32\r\n}\r\n");
        var block = Assert.IsType<FaBlockToken>(doc.Tokens.Single());
        Assert.Equal("attackDefinition", block.Key);
        Assert.Equal("main", block.HeaderValue);
    }

    [Fact]
    public void ParsesAnonymousBlock()
    {
        var doc = FaParser.Parse("{\r\n\"gridsize\" \"880 880 928\"\r\n}\r\n");
        var block = Assert.IsType<FaBlockToken>(doc.Tokens.Single());
        Assert.Equal(string.Empty, block.Key);
        var kv = Assert.IsType<FaKeyValueToken>(block.Children.Single());
        Assert.True(kv.IsKeyQuoted);
        Assert.Equal("880 880 928", kv.Value);
    }

    [Fact]
    public void ParsesInlineBrace()
    {
        var doc = FaParser.Parse("Teams {\r\n\tteam1 Republic\r\n}\r\n");
        var block = Assert.IsType<FaBlockToken>(doc.Tokens.Single());
        Assert.Equal("Teams", block.Key);
        Assert.True(block.BraceOnSameLine);
    }

    [Fact]
    public void ParsesNestedBlocks()
    {
        var doc = FaParser.Parse("alpha\r\n{\r\n\tstart\r\n\t{\r\n\t\tend\t\t0.35\r\n\t}\r\n}\r\n");
        var outer = Assert.IsType<FaBlockToken>(doc.Tokens.Single());
        Assert.Equal("alpha", outer.Key);
        var inner = Assert.IsType<FaBlockToken>(outer.Children.Single());
        Assert.Equal("start", inner.Key);
        Assert.Single(inner.Children);
    }

    [Fact]
    public void PreservesComments_AndInlineTrailingComment()
    {
        var doc = FaParser.Parse("// header\r\nspeed 0.85 // slower\r\n");
        Assert.Equal(2, doc.Tokens.Count);
        var comment = Assert.IsType<FaCommentToken>(doc.Tokens[0]);
        Assert.Equal("// header", comment.Text);
        var kv = Assert.IsType<FaKeyValueToken>(doc.Tokens[1]);
        Assert.Equal("0.85", kv.Value);
        Assert.Equal(" ", kv.TrailingWhitespace);
        Assert.Equal("// slower", kv.TrailingComment);
    }

    [Fact]
    public void PreservesBlockComments_ContainingBraces()
    {
        const string text = "/* WeaponInfo1\r\n{\r\n\tWeaponToReplace WP_WELDER\r\n}\r\n*/\r\nname\t\"x\"\r\n";
        var doc = FaParser.Parse(text);
        var comment = Assert.IsType<FaCommentToken>(doc.Tokens[0]);
        Assert.Contains("WeaponToReplace", comment.RawText);
        Assert.Equal(2, doc.Tokens.Count);
        Assert.Equal(text, doc.Serialize());
    }

    [Fact]
    public void ParsesMultilineQuotedValue()
    {
        var doc = FaParser.Parse("description\t\"line one\r\nline two\"\r\nname x\r\n");
        var desc = Assert.IsType<FaKeyValueToken>(doc.Tokens[0]);
        Assert.Contains("line two", desc.Value);
        var name = Assert.IsType<FaKeyValueToken>(doc.Tokens[1]);
        Assert.Equal("name", name.Key);
    }

    [Fact]
    public void KeepsBracketListsAsUnknown()
    {
        var doc = FaParser.Parse("shaders\r\n[\r\n\tgfx/flash\r\n]\r\n");
        Assert.Equal(2, doc.Tokens.Count);
        Assert.Equal(FaTokenKind.KeyValue, doc.Tokens[0].Kind);
        Assert.Equal(FaTokenKind.Unknown, doc.Tokens[1].Kind);
        Assert.Equal("[\r\n\tgfx/flash\r\n]\r\n", doc.Tokens[1].RawText);
    }

    [Fact]
    public void PreservesMixedLineEndings()
    {
        const string text = "a 1\r\nb 2\nc 3\r\n";
        var doc = FaParser.Parse(text);
        Assert.Equal(text, doc.Serialize());
        var b = Assert.IsType<FaKeyValueToken>(doc.Tokens[1]);
        Assert.Equal("\n", b.LineEnding);
    }

    [Fact]
    public void PreservesTrailingWhitespace_WithoutNewlineAtEof()
    {
        const string text = "a 1  ";
        var doc = FaParser.Parse(text);
        Assert.Equal(text, doc.Serialize());
    }

    [Fact]
    public void RoundTripsUnknownGarbage()
    {
        const string text = "seta r_mode \"4\"\nif (x) { y }\n};\n";
        Assert.Equal(text, FaParser.Parse(text).Serialize());
    }

    [Fact]
    public void SetValue_UpdatesExistingToken_InPlace()
    {
        var doc = FaParser.Parse("ClassInfo\r\n{\r\n\tmaxhealth\t\t115\r\n}\r\n");
        bool updated = doc.SetValue("ClassInfo", "maxhealth", "250", quoted: false);
        Assert.True(updated);
        Assert.Contains("250", doc.Serialize());
        Assert.Equal("ClassInfo\r\n{\r\n\tmaxhealth\t\t250\r\n}\r\n", doc.Serialize());
    }

    [Fact]
    public void SetValue_AppendsMissingKey_WithSiblingStyle()
    {
        var doc = FaParser.Parse("ClassInfo\r\n{\r\n\tmaxhealth\t\t115\r\n}\r\n");
        doc.SetValue("ClassInfo", "maxarmor", "50", quoted: false);
        Assert.Equal("ClassInfo\r\n{\r\n\tmaxhealth\t\t115\r\n\tmaxarmor\t\t50\r\n}\r\n", doc.Serialize());
    }

    [Fact]
    public void SetValue_MissingBlock_DoesNotWriteTopLevel()
    {
        var doc = FaParser.Parse("ClassInfo\r\n{\r\n\tmaxhealth\t\t115\r\n}\r\n");
        string before = doc.Serialize();

        bool updated = doc.SetValue("MissingBlock", "maxarmor", "50", quoted: false);

        Assert.False(updated);
        Assert.Equal(before, doc.Serialize());
        Assert.Null(doc.Tokens.OfType<FaKeyValueToken>().FirstOrDefault(t => t.Key == "maxarmor"));
    }

    [Fact]
    public void SetValue_TargetBlock_UpdatesThatInstanceOnly()
    {
        var doc = FaParser.Parse(
            "WeaponInfo0\r\n{\r\n\tclipSize\t\t5\r\n}\r\n" +
            "WeaponInfo0\r\n{\r\n\tclipSize\t\t9\r\n}\r\n");
        var blocks = doc.FindBlocksByPrefix("WeaponInfo0");
        Assert.Equal(2, blocks.Count);

        bool updated = doc.SetValue("WeaponInfo0", "clipSize", "12", quoted: false, blocks[1]);

        Assert.True(updated);
        Assert.Equal("5", blocks[0].Children.OfType<FaKeyValueToken>().Single(t => t.Key == "clipSize").Value);
        Assert.Equal("12", blocks[1].Children.OfType<FaKeyValueToken>().Single(t => t.Key == "clipSize").Value);
    }

    [Fact]
    public void FindBlock_IsCaseInsensitive()
    {
        var doc = FaParser.Parse("ClassInfo\r\n{\r\n}\r\n");
        Assert.NotNull(doc.FindBlock("classinfo"));
    }
}
