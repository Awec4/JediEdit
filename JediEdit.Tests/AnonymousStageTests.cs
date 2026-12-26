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

    private static readonly EnumDataService Enums = new(Path.Combine(TestPaths.RepoRoot, "Templates", "enums"));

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
    public void DefaultGrammarKeepsNestedNamedAndValuedHeaders()
    {
        const string text = "outer\n{\ninner\n{\n}\nattackDefinition main\n{\n}\n}";
        var document = FaParser.Parse(text);
        Assert.Equal("main", document.FindBlock("attackDefinition")?.HeaderValue);
        Assert.NotNull(document.FindBlock("inner"));
        Assert.Equal(text, document.Serialize());
    }

    [CorpusFact]
    public void MaterialCorpusRoundTripsThroughGameFile()
    {
        void Check(byte[] original, string name)
        {
            var file = new GameFile(original, name, null, null, 0);
            Assert.True(original.AsSpan().SequenceEqual(file.ToBytes()), name);
            Assert.Equal(file.CurrentText, file.ParseText(file.CurrentText).Serialize());
        }

        foreach (string path in Directory.EnumerateFiles(TestPaths.ExampleFiles, "*", SearchOption.AllDirectories))
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension is ".shader" or ".mtr") Check(File.ReadAllBytes(path), path);
        }

        foreach (string path in CorpusArchives.All)
        {
            using var archive = ZipFile.OpenRead(path);
            foreach (var entry in archive.Entries)
            {
                if (Path.GetExtension(entry.Name).ToLowerInvariant() is not (".shader" or ".mtr")) continue;
                using var input = entry.Open();
                using var bytes = new MemoryStream();
                input.CopyTo(bytes);
                Check(bytes.ToArray(), entry.FullName);
            }
        }
    }
}
