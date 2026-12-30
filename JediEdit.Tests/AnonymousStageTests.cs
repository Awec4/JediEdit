using System.IO.Compression;
using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class AnonymousStageTests
{
    private static readonly FormatTemplate Template = new()
    {
        EntryType = "block",
        Header = new() { TopLevel = true },
        Fields =
        [
            new() { Field = "cull" },
            new()
            {
                Field = "Stages", Label = "Stage", Type = "anonymousBlocks",
                Fields = [new() { Field = "tcMod", Label = "Modifier", PerOccurrence = true },
                          new() { Field = "map" }]
            }
        ]
    };

    private static readonly EnumDataService Enums = TestApp.Enums();

    [Theory]
    [InlineData("cull disable")]
    [InlineData("q3map_nolightmap")]
    [InlineData("surfaceparm\ttrans  // keep")]
    [InlineData("qer_editorimage \"textures/test\"")]
    public void DirectivesBeforeStagesStaySeparate(string directive)
    {
        string text = "textures/t  // material\r\n{\n\t" + directive +
            "\r\n // gap\n\n { map textures/a }\r\n\t{glow}\n}";
        var file = new GameFile(Encoding.UTF8.GetBytes(text), "M.SHADER", null, null, 0);
        var material = Assert.Single(file.Document.Tokens.OfType<FaBlockToken>());
        Assert.Equal("textures/t", material.Key);
        Assert.Equal(directive, Assert.Single(material.Children.OfType<FaKeyValueToken>()).RawText.Trim());
        var stages = material.Children.OfType<FaBlockToken>().ToArray();
        Assert.Equal(2, stages.Length);
        Assert.All(stages, stage => Assert.True(stage.IsAnonymous && stage.IsClosed));
        Assert.Equal("textures/a", Assert.IsType<FaKeyValueToken>(Assert.Single(stages[0].Children)).Value);
        Assert.Equal("glow", Assert.IsType<FaKeyValueToken>(Assert.Single(stages[1].Children)).Key);
        Assert.Equal(text, file.CurrentText);
        Assert.Equal(text, file.ParseText(text).Serialize());
    }

    [Theory]
    [InlineData(".shader")]
    [InlineData(".mtr")]
    public void EditingOneOccurrenceLeavesOtherMaterialsAndTriviaUntouched(string extension)
    {
        const string stage = "\t{\r\n  tcmod   scroll 1  2 // first\r\n\tmap gfx/test\n" +
            "\t// preserve\n  TcMoD\trotate   30 \t// second\r\n\t}\n";
        string text = "gfx/a\n{\n" + stage + "}\ngfx/b\n{\n cull none\n" + stage + stage + "}\n";
        byte[] bytes = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)];
        var file = new GameFile(bytes, "test" + extension, null, null, 0);
        int commits = 0;
        var form = new EntryFormViewModel(file, Template, Enums, new AssetIndex(), () => commits++, blockIndex: 1);
        Assert.Equal(new[] { "Stage 1", "Stage 2" }, form.Blocks.Select(b => b.Title));
        var field = form.Blocks[1].Fields[1];
        Assert.Equal("Modifier 2", field.Label);
        Assert.Equal("rotate   30", field.Value);
        Assert.Empty(FileDiagnosticsService.Scan(file.Document, Template, Enums));
        form.Commit();
        field.Value = "rotate 99";
        field.Value = "rotate   30";
        form.Commit();
        Assert.False(file.HasPendingEdits);
        Assert.Equal(bytes, file.ToBytes());

        field.Value = "scale 2  3";
        form.Commit();
        form.Commit();
        Assert.Equal(1, commits);
        Assert.True(file.HasPendingEdits);
        int offset = text.LastIndexOf("rotate   30", StringComparison.Ordinal);
        string expected = text[..offset] + "scale 2  3" + text[(offset + "rotate   30".Length)..];
        Assert.Equal(Encoding.UTF8.GetBytes("\uFEFF" + expected), file.ToBytes());
        Assert.Equal(expected, file.ParseText(file.CurrentText).Serialize());
    }

    [Fact]
    public void RawReparseRebindsQuotedOccurrencesAndIgnoresOldEditor()
    {
        const string text = "test { {\n tcMod \"scroll 1 2\"\n tcMod \"rotate 10\" // original\n} }";
        var file = new GameFile(Encoding.UTF8.GetBytes(text), "test.shader", null, null, 0);
        int commits = 0;
        EntryFormViewModel Build() => new(file, Template, Enums, new AssetIndex(), () => commits++);
        var old = Build();
        old.Blocks[0].Fields[1].Value = "rotate 11";
        file.ReplaceDocument(file.ParseText(text.Replace("rotate 10", "rotate 12")));
        old.Commit();
        Assert.Equal(0, commits);
        var current = Build();
        Assert.Equal("rotate 12", current.Blocks[0].Fields[1].Value);
        current.Blocks[0].Fields[1].Value = "rotate 13";
        current.Commit();
        Assert.Equal(text.Replace("rotate 10", "rotate 13"), file.CurrentText);
        Assert.Equal(1, commits);
    }

    [Fact]
    public void OrdinaryDuplicateFixTargetsOnlyTheSelectedStage()
    {
        const string stage = "{\nmap a\nmap b\n}\n";
        var doc = FaParser.Parse("test {\n" + stage + stage + "}", anonymousNestedBlocks: true);
        var issues = FileDiagnosticsService.Scan(doc, Template, Enums);
        Assert.Equal(2, issues.Count);
        Assert.True(FileDiagnosticsService.ApplyFix(doc, issues[1], null));
        Assert.Equal("test {\n" + stage + "{\nmap b\n}\n}", doc.Serialize());
    }

    [Fact]
    public void AddStageToEmptiedOneLineMaterial_ReparsesDeepEqual()
    {
        // Appending a stage to a material with no children left puts the
        // stage on the brace line; its indent belongs to the parent's
        // BraceTrailing, as the parser segments it, not to the stage.
        var file = new GameFile(Encoding.UTF8.GetBytes("textures/t { }\n"), "m.shader", null, null, 0);
        var form = new EntryFormViewModel(file, Template, Enums, new AssetIndex(), () => { });

        form.AddStage();

        var reparsed = file.ParseText(file.CurrentText);
        foreach (var (before, after) in file.Document.Descendants().Zip(reparsed.Descendants()))
        {
            Assert.True(FaDocument.DeepEquals(before, after),
                $"differs after reparse:\n{before.RawText}\n---\n{after.RawText}");
        }
    }

    [Fact]
    public void RemoveStageAfterPairInEmptiedMaterial_ReparsesDeepEqual()
    {
        // Inverse of the insert fold: removing the folded first child folds
        // the new first child's indent into BraceTrailing in turn.
        var file = new GameFile(Encoding.UTF8.GetBytes("textures/t { }\n"), "m.shader", null, null, 0);
        var form = new EntryFormViewModel(file, Template, Enums, new AssetIndex(), () => { });
        form.AddStage();
        var material = file.Document.Tokens.OfType<FaBlockToken>().First();
        var stage = material.Children.OfType<FaBlockToken>().First();
        file.Document.AddValue("textures/t", "map", "textures/b", quoted: false, material);
        file.Document.RemoveBlock(stage, material);

        var reparsed = file.ParseText(file.CurrentText);
        foreach (var (before, after) in file.Document.Descendants().Zip(reparsed.Descendants()))
        {
            Assert.True(FaDocument.DeepEquals(before, after),
                $"differs after reparse:\n{before.RawText}\n---\n{after.RawText}");
        }
    }

    [Theory]
    [InlineData("textures/t { }\n")]
    [InlineData("textures/t {}\n")]
    public void AddStageAndPairThenRemoveBoth_RestoresTheEmptyMaterial(string text)
    {
        // Two folded children: removing the first folds the second's indent
        // in turn, and emptying the block gives back every folded character.
        var file = new GameFile(Encoding.UTF8.GetBytes(text), "m.shader", null, null, 0);
        var form = new EntryFormViewModel(file, Template, Enums, new AssetIndex(), () => { });
        form.AddStage();
        var material = file.Document.Tokens.OfType<FaBlockToken>().First();
        var stage = material.Children.OfType<FaBlockToken>().First();
        file.Document.AddValue("textures/t", "map", "textures/b", quoted: false, material);
        file.Document.RemoveBlock(stage, material);
        file.Document.RemoveValueAll("textures/t", "map", material);

        Assert.Equal(text, file.CurrentText);
    }

    [Fact]
    public void RemoveFirstPairBeforeComment_AbsorbsCommentIntoBraceTrailing()
    {
        // A // comment promoted to first child is absorbed into BraceTrailing
        // and BraceLineEnding, as the parser absorbs a brace-line comment.
        var file = new GameFile(Encoding.UTF8.GetBytes("b { a \"1\"\n// note\nc \"2\" }"), "x.mbch", null, null, 0);
        var block = file.Document.Tokens.OfType<FaBlockToken>().First();

        file.Document.RemoveValueAll("b", "a", block);

        var reparsed = file.ParseText(file.CurrentText);
        Assert.Equal(file.Document.Descendants().Count(), reparsed.Descendants().Count());
        foreach (var (before, after) in file.Document.Descendants().Zip(reparsed.Descendants()))
        {
            Assert.True(FaDocument.DeepEquals(before, after),
                $"differs after reparse:\n{before.RawText}\n---\n{after.RawText}");
        }
    }

    [Theory]
    [InlineData("Died { one\n}\n", "Died { \t// hi\n\ttwo\n}\n", "Died { \t// hi\n\tthree\n}\n")]
    [InlineData("Died { // top\n\tone\n}\n", "Died { // top\n\t// hi\n\ttwo\n}\n", "Died { // top\n\t// hi\n\tthree\n}\n")]
    public void RawBlockCommits_ReparseDeepEqualAndDoNotRepeatTheBraceLine(string text, string first, string second)
    {
        var file = new GameFile(Encoding.UTF8.GetBytes(text), "x.mbch", null, null, 0);
        var raw = new FormRawBlockViewModel(file.Document.Tokens.OfType<FaBlockToken>().Single());
        string initial = raw.Value;

        raw.Value = "\t// hi\n\ttwo\n";
        Assert.True(raw.Commit());
        Assert.True(raw.IsEdited);
        Assert.Equal(first, file.CurrentText);
        AssertReparsesDeepEqual(file);

        // The same editor stays open after a commit.
        raw.Value = "\t// hi\n\tthree\n";
        Assert.True(raw.Commit());
        Assert.Equal(second, file.CurrentText);
        AssertReparsesDeepEqual(file);

        raw.Value = initial;
        Assert.False(raw.IsEdited);
        Assert.DoesNotContain("Edited", raw.AccessibleHelp);
        Assert.True(raw.Commit());
        Assert.Equal(text, file.CurrentText);
    }

    [Theory]
    [InlineData("b { a \"1\"\n }", "b {  }")]
    [InlineData("b { a \"1\"\n\nc \"2\" }", "b { \nc \"2\" }")]
    [InlineData("b { a \"1\"\n \t\n\n c \"2\" }", "b {  \t\n\n c \"2\" }")]
    [InlineData("b { a \"1\"\n /* note */\n c \"2\" }", "b {  /* note */\n c \"2\" }")]
    [InlineData("b { a \"1\"\n\t[ x ]\n c \"2\" }", "b { \t[ x ]\n c \"2\" }")]
    [InlineData("b { a \"1\"\n // note\n}", "b {  // note\n}")]
    public void RemoveFirstPair_PromotedTokenReparsesDeepEqual(string text, string expected)
    {
        var file = new GameFile(Encoding.UTF8.GetBytes(text), "x.mbch", null, null, 0);
        var block = file.Document.Tokens.OfType<FaBlockToken>().First();

        file.Document.RemoveValueAll("b", "a", block);

        Assert.Equal(expected, file.CurrentText);
        AssertReparsesDeepEqual(file);
    }

    [Fact]
    public void InsertDirectiveAfterInlinePair_ReparsesDeepEqualBeforeAndAfterPromotion()
    {
        var file = new GameFile(Encoding.UTF8.GetBytes("textures/t { cull none }\n"), "m.shader", null, null, 0);
        var material = file.Document.Tokens.OfType<FaBlockToken>().Single();

        material.InsertDirective("sort", "3");
        Assert.Equal("textures/t { cull none \nsort 3\n}\n", file.CurrentText);
        AssertReparsesDeepEqual(file);

        file.Document.RemoveValueAll("textures/t", "cull", material);
        AssertReparsesDeepEqual(file);
    }

    [Fact]
    public void InsertDirectiveAfterUnterminatedBraceComment_StaysOutOfTheComment()
    {
        var file = new GameFile(Encoding.UTF8.GetBytes("textures/t { // note"), "m.shader", null, null, 0);
        var material = file.Document.Tokens.OfType<FaBlockToken>().Single();

        material.InsertDirective("sort", "3");

        Assert.Equal("textures/t { // note\n\tsort 3\n", file.CurrentText);
        AssertReparsesDeepEqual(file);
    }

    [Fact]
    public void InsertDirectiveBeforeInlineStage_ReparsesDeepEqual()
    {
        var file = new GameFile(Encoding.UTF8.GetBytes("textures/t { { map a }\n\tcull none\n}\n"),
            "m.shader", null, null, 0);

        file.Document.Tokens.OfType<FaBlockToken>().Single().InsertDirective("sort", "3");

        AssertReparsesDeepEqual(file);
    }

    private static void AssertReparsesDeepEqual(GameFile file)
    {
        var reparsed = file.ParseText(file.CurrentText);
        Assert.Equal(file.Document.Tokens.Count, reparsed.Tokens.Count);
        foreach (var (before, after) in file.Document.Tokens.Zip(reparsed.Tokens))
        {
            Assert.True(FaDocument.DeepEquals(before, after),
                $"differs after reparse:\n{before.RawText}\n---\n{after.RawText}");
        }
    }

    [Fact]
    public void DefaultGrammarKeepsNestedNamedAndValuedHeaders()
    {
        const string text = "outer\n{\ninner\n{\n}\nattackDefinition main\n{\n}\n}";
        var document = FaParser.Parse(text);
        Assert.Equal("main", document.FindBlock("attackDefinition")?.HeaderValue);
        Assert.NotNull(document.FindBlock("inner"));
        Assert.Equal(text, document.Serialize());
    }

    [Theory]
    [InlineData("textures/t { }\n")]
    [InlineData("textures/t {}\n")]
    public void AddThenRemoveStage_RestoresAnEmptyOneLineMaterial(string text)
    {
        var file = new GameFile(Encoding.UTF8.GetBytes(text), "m.shader", null, null, 0);
        var material = file.Document.Tokens.OfType<FaBlockToken>().Single();
        var form = new EntryFormViewModel(file, Template, Enums, new AssetIndex(), () => { }, targetBlock: material);
        for (int i = 0; i < 2; i++)
        {
            form.AddStage();
            Assert.Single(material.Children);
            Assert.DoesNotContain("{{", file.CurrentText);
            form.SelectedTab = form.Blocks.Single();
            form.RemoveStage();
            Assert.Equal(text, file.CurrentText);
        }
    }
}
