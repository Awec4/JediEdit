using JediEdit.Models.Fa;

namespace JediEdit.Tests;

/// <summary>New lines must not merge with, or be swallowed by, the text before them.</summary>
public sealed class InsertionTests
{
    private static string Edit(string text, Action<FaDocument> edit)
    {
        var document = FaParser.Parse(text);
        edit(document);
        string result = document.Serialize();
        // What was written must also be what a reload finds.
        var reloaded = FaParser.Parse(result).Tokens;
        Assert.Equal(document.Tokens.Count, reloaded.Count);
        Assert.All(reloaded.Zip(document.Tokens), pair => Assert.True(FaDocument.DeepEquals(pair.First, pair.Second), result));
        return result;
    }

    [Theory]
    [InlineData("FriendlyShader x", "FriendlyShader x\r\nfoo 1\r\n")]
    [InlineData("a 1\nb 2", "a 1\nb 2\nfoo 1\n")]
    [InlineData("a 1\n// note", "a 1\n// note\nfoo 1\n")]
    [InlineData("a 1 // note", "a 1 // note\r\nfoo 1\r\n")]
    [InlineData("a\n{\n}", "a\n{\n}\nfoo 1\n")]
    public void NewKey_StartsItsOwnLine(string text, string expected) =>
        Assert.Equal(expected, Edit(text, d => d.SetValue(null, "foo", "1", quoted: false)).Replace("\tfoo", "foo"));

    [Theory]
    [InlineData("a 1\n// note", "a 1\n// note\nb\n{\n}\n")]
    [InlineData("a {\n\tx 1\n}", "a {\n\tx 1\n}\nb\n{\n}\n")]
    [InlineData("// note\r\na 1", "// note\r\na 1\r\nb\r\n{\r\n}\r\n")]
    [InlineData("", "b\r\n{\r\n}\r\n")]
    public void NewBlock_StartsItsOwnLineWithTheFilesLineEnding(string text, string expected) =>
        Assert.Equal(expected, Edit(text, d => d.AddBlock("b")));

    // A reload puts the new block inside the unclosed one, so only the text is compared.
    [Theory]
    [InlineData("a\n{\n\tname x", "a\n{\n\tname x\nb\n{\n}\n")]
    [InlineData("a\n{\n\tname x // note", "a\n{\n\tname x // note\nb\n{\n}\n")]
    [InlineData("a\n{\n\tc\n\t{\n\t\tname x", "a\n{\n\tc\n\t{\n\t\tname x\nb\n{\n}\n")]
    [InlineData("a\n{", "a\n{\nb\n{\n}\n")]
    [InlineData("a\n{\n\tname x\n", "a\n{\n\tname x\nb\n{\n}\n")]
    public void NewBlockAfterAnUnclosedBlock_StartsItsOwnLine(string text, string expected)
    {
        var document = FaParser.Parse(text);
        document.AddBlock("b");
        Assert.Equal(expected, document.Serialize());
    }

    [Fact]
    public void NewKeyAfterAnUnclosedBlock_StartsItsOwnLine()
    {
        var document = FaParser.Parse("a\n{\n\tname x");
        document.SetValue(null, "foo", "1", quoted: false);
        Assert.Matches("name x\n\\s*foo 1\n$", document.Serialize());
    }

    [Theory]
    [InlineData("a { x \"1\" }\n")]
    [InlineData("a { }\n")]
    [InlineData("a {}\n")]
    public void NewKeyInAnInlineBlock_StaysInsideIt(string text) =>
        Assert.Equal("1", Assert.IsType<FaKeyValueToken>(FaParser.Parse(
            Edit(text, d => d.SetValue("a", "foo", "1", quoted: false))).FindBlock("a")!.Children[^1]).Value);

    [Fact]
    public void RepeatedKey_IsInsertedAfterAnUnterminatedLine() =>
        Assert.Equal("a 1\na 2\n", Edit("a 1", d => d.AddValue(null, "a", "2", quoted: false)).Replace("\r\n", "\n"));

    [Fact]
    public void CompleteFiles_OnlyGainTheNewLine() =>
        Assert.Equal("a\n{\n\tx 1\n\tfoo 1\n}\n\n", Edit("a\n{\n\tx 1\n}\n\n", d => d.SetValue("a", "foo", "1", quoted: false)));
}
