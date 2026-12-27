using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Tests;

public sealed class BracketListTests
{
    private const string Effect =
        "Particle\r\n{\r\n\tshaders  // pick one\r\n\t[ // first\r\n\t\tgfx/a  // keep\r\n\r\n" +
        "\t\t/* { ] */\n\t\t\"gfx/b\" \"gfx/c d\"\r\n\t ] // end\r\n\tlife 100//ms\r\n}\r\n" +
        "Line\r\n{\r\n\tshaders\r\n\t[\r\n\t\tgfx/a\r\n\t]\r\n}";

    private static GameFile File(string text, string name = "test.EFX") =>
        new(Encoding.UTF8.GetBytes(text), name, null, null, 0);

    private static List<FaListToken> Lists(FaDocument document) =>
        document.Descendants().OfType<FaListToken>().ToList();

    [Fact]
    public void ListsExposeItemsAndKeepTheirExactText()
    {
        var file = File(Effect);
        var lists = Lists(file.Document);
        Assert.Equal(["shaders", "shaders"], lists.Select(l => l.Key));
        Assert.Equal(["gfx/a", "gfx/b", "gfx/c d"], lists[0].Items.Select(i => i.Value));
        Assert.Equal([false, true, true], lists[0].Items.Select(i => i.IsQuoted));
        Assert.Equal("100", file.Document.Descendants().OfType<FaKeyValueToken>().Single().Value);
        Assert.Equal(Effect, file.Document.Serialize());
        Assert.True(file.Document.Tokens.Zip(file.ParseText(Effect).Tokens, FaDocument.DeepEquals).All(equal => equal));
    }

    [Theory]
    [InlineData(0, "gfx/a", "gfx/new")]
    [InlineData(1, "gfx/b", "gfx/new")]
    [InlineData(2, "gfx/c d", "gfx/new one")]
    public void EditingOneItemChangesOnlyThatItem(int index, string old, string value)
    {
        var file = File(Effect);
        var original = file.ParseText(Effect);
        var item = Lists(file.Document)[0].Items.ElementAt(index);
        item.SetValue(old);
        Assert.Equal(Effect, file.Document.Serialize());

        item.SetValue(value);
        int offset = Effect.IndexOf(old, StringComparison.Ordinal);
        string expected = Effect[..offset] + value + Effect[(offset + old.Length)..];
        Assert.Equal(expected, file.Document.Serialize());
        Assert.Equal(value, Lists(file.ParseText(expected))[0].Items.ElementAt(index).Value);
        Assert.False(FaDocument.DeepEquals(original.Tokens[0], file.Document.Tokens[0]));
        Assert.True(FaDocument.DeepEquals(original.Tokens[1], file.Document.Tokens[1]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("]")]
    [InlineData("[")]
    [InlineData("}")]
    [InlineData("a {")]
    [InlineData(" a")]
    [InlineData("a//b")]
    [InlineData("a/*b")]
    public void ItemsAreQuotedWhenTheyWouldNotReadBack(string value)
    {
        var file = File(Effect);
        Lists(file.Document)[0].Items.First().SetValue(value);
        string text = file.Document.Serialize();
        Assert.Contains($"\"{value}\"  // keep", text);
        Assert.Equal([value, "gfx/b", "gfx/c d"], Lists(file.ParseText(text))[0].Items.Select(i => i.Value));
    }

    [Theory]
    [InlineData("a\"b")]
    [InlineData("a\nb")]
    public void ItemsRejectTextThatQuotesCannotHold(string value)
    {
        var item = Lists(File(Effect).Document)[0].Items.First();
        Assert.Throws<ArgumentException>(() => item.SetValue(value));
        Assert.Equal("gfx/a", item.Value);
    }

    [Theory]
    [InlineData("k\n[\n]")]
    [InlineData("k [\n\ta b \t\n]\n")]
    [InlineData("\"k\" /* x */\r\r[\ra\r]\r")]
    [InlineData("{ k\n[\n\"a\" ]\n}")]
    public void UnusualLayoutsRoundTrip(string text)
    {
        var document = File(text).Document;
        Assert.Equal("k", Assert.Single(Lists(document)).Key);
        Assert.DoesNotContain(document.Descendants(), t => t is FaUnknownToken);
        Assert.Equal(text, document.Serialize());
    }

    // The game reads the rest of the line as one value here.
    [Fact]
    public void BracketsInAValueAreNotAList()
    {
        const string text = "Particle\n{\n\tplayfx [ a ]\n\tlife 1\n}\n";
        var document = File(text).Document;
        Assert.Empty(Lists(document));
        Assert.Equal("[ a ]", document.Descendants().OfType<FaKeyValueToken>().First().Value);
        Assert.Equal(text, document.Serialize());
    }

    [Theory]
    [InlineData("\tshaders\n\t[\n\t\tgfx/a\n", "}\n")]
    [InlineData("\tshaders\n\t[\n\t\t\"gfx/a\n\t]\n", "\tlife 1\n}\n")]
    [InlineData("\tshaders\n\t[\n\t\tgfx/a // }\n", "\talpha\n\t{\n\t}\n}\n")]
    [InlineData("\tshaders\n\t[\n\t\tgfx/a\n", "\talpha {\n\t}\n}\n")]
    [InlineData("\tshaders\n\t[\n\t\tgfx/a\n\tplayfx\n\t[\n\t\tfx/a\n\t]\n", "}\n")]
    public void TruncatedListStaysRawAndLeavesTheRestEditable(string raw, string rest)
    {
        string text = "Particle\n{\n" + raw + rest + "Line\n{\n\tshaders\n\t[\n\t\tgfx/b\n\t]\n}\n";
        var file = File(text);
        var blocks = file.Document.Tokens.OfType<FaBlockToken>().ToList();
        Assert.Equal(["Particle", "Line"], blocks.Select(b => b.Key));
        Assert.Equal(raw, Assert.Single(file.Document.Descendants().OfType<FaUnknownToken>()).Raw);
        Assert.Equal(rest.Contains("alpha"), blocks[0].Children.OfType<FaBlockToken>().Any(b => b.Key == "alpha"));
        Assert.Equal(text, file.Document.Serialize());

        Assert.Single(Lists(file.Document)).Items.Single().SetValue("gfx/c");
        Assert.Equal(text.Replace("gfx/b", "gfx/c"), file.Document.Serialize());
    }

    [Theory]
    [InlineData("shaders\n[")]
    [InlineData("shaders\n[\n\tgfx/a")]
    [InlineData("shaders\n[ /* open\n\tgfx/a\n]")]
    public void ListCutOffAtTheEndOfTheFileStaysRaw(string text)
    {
        var document = File(text).Document;
        Assert.Equal(text, Assert.IsType<FaUnknownToken>(Assert.Single(document.Tokens)).Raw);
        Assert.Equal(text, document.Serialize());
    }

    [Fact]
    public void NewKeyAfterAListStartsItsOwnLine()
    {
        var document = File("k\n[\n\ta\n]").Document;
        document.SetValue(null, "life", "1", quoted: false);
        Assert.Matches("^k\n\\[\n\ta\n\\]\n\\s*life 1\n$", document.Serialize());
    }

    [Fact]
    public void EditedItemSurvivesSavingAndReopening()
    {
        byte[] bytes = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(Effect)];
        var file = new GameFile(bytes, "test.efx", null, null, 0);
        _ = file.Document;
        Assert.Equal(bytes, file.ToBytes());
        Lists(file.Document)[1].Items.Single().SetValue("gfx/z");
        file.MarkEdited();
        var reopened = new GameFile(file.ToBytes(), "test.efx", null, null, 0);
        Assert.Equal("gfx/z", Lists(reopened.Document)[1].Items.Single().Value);
        Assert.Equal(bytes.Length, reopened.RawBytes.Length);
    }

    [Fact]
    public void OtherFormatsKeepBracketsAsUnknownText()
    {
        var document = File("shaders\n[\n\tgfx/a\n]\n", "test.npc").Document;
        Assert.Empty(Lists(document));
        Assert.Single(document.Tokens.OfType<FaUnknownToken>());
    }
}
