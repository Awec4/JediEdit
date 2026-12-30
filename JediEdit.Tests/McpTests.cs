using System.IO.Compression;
using System.Text;
using System.Text.Json;
using JediEdit.Models.Game;
using JediEdit.Services;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace JediEdit.Tests;

public sealed partial class McpTests : TempFolderTests
{
    private readonly ProfileSettings _profile = new() { Kind = GameKind.MB2 };
    private McpTools Tools() => new(_profile, TestApp.Templates(), _dir);
    private const string Saber = "new_saber\r\n{\r\n\tnumBlades  2\r\n}\r\n";

    [Fact]
    public void SearchesContentAndPreservesArchiveMemberIdentity()
    {
        string path = Path.Combine(_dir, "a.pk3");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (string text in new[] { "one", "two" })
            {
                using var writer = new StreamWriter(archive.CreateEntry("scripts/info.txt").Open());
                writer.Write(text);
            }
            using var stream = archive.CreateEntry("textures/red.tga").Open();
            stream.Write([0,0,2,0,0,0,0,0,0,0,0,0,1,0,1,0,24,32,0,0,255]);
        }
        _profile.Pk3Paths.Add(path);
        _profile.LoosePaths.Add(WriteText("loose.txt", "local"));
        var tools = Tools();
        JsonElement Matches(string query) =>
            JsonDocument.Parse(tools.Search(query, contents: true)).RootElement.GetProperty("Matches");
        var copies = Matches("info.txt");
        Assert.Equal(2, copies.GetArrayLength());
        Assert.False(copies[0].GetProperty("Winner").GetBoolean());
        Assert.True(copies[1].GetProperty("Winner").GetBoolean());
        Assert.Equal(copies[1].GetProperty("id").GetInt32(), copies[0].GetProperty("WinnerId").GetInt32());
        Assert.Equal(copies[0].GetProperty("id").GetInt32(), copies[1].GetProperty("Shadowed")[0].GetProperty("id").GetInt32());
        Assert.Contains("Last member", copies[1].GetProperty("WinnerReason").GetString());
        Assert.Empty(copies[0].GetProperty("Shadowed").EnumerateArray());
        Assert.Equal(0, copies[0].GetProperty("ShadowedCount").GetInt32());
        Assert.Equal(1, Matches("LOCAL").GetArrayLength());
        int id = Matches("TWO")[0].GetProperty("id").GetInt32();
        var page = Assert.IsType<TextContentBlock>(Assert.Single(tools.Preview(id).Content));
        Assert.Contains("two", page.Text);
        int texture = Matches("red.tga")[0].GetProperty("id").GetInt32();
        var image = Assert.IsType<ImageContentBlock>(Assert.Single(tools.Preview(texture).Content));
        Assert.Equal("image/png", image.MimeType);
        Assert.Throws<McpException>(() => tools.Preview(-1));
    }

    [Fact]
    public void RejectsUninspectableDocumentsAndUnnamedEntriesInNamedFormats()
    {
        var tools = Tools();
        string deep = string.Concat(Enumerable.Repeat("particle\n{\n", 260)) + new string('}', 260);
        var file = new GameFile(Encoding.UTF8.GetBytes(deep), "test.efx", null, null, 0);
        Assert.Equal(deep, file.Document.Serialize());
        using var result = JsonDocument.Parse(tools.Save("invalid.pk3",
            [new("test.efx", deep), new("a.sab", Saber + "{\n numBlades 1\n}\n")]));
        var errors = result.RootElement.GetProperty("Errors").ToString();
        Assert.Contains("nesting limit", errors);
        Assert.Contains("name for every entry", errors);
        Assert.False(File.Exists(Path.Combine(_dir, "invalid.pk3")));
        Assert.DoesNotContain("name for every entry", tools.Validate([new("a.itm", "{\n itemname example\n}\n")]));
    }

    [Fact]
    public void FlagCountWarningCannotHideAnInvalidTokenOrAllowSaving()
    {
        const string text = "particle\n{\n flags useAlpha useAlpha useAlpha useAlpha useAlpha useAlpha useAlpha BADFLAG\n}\n";
        var asset = new McpAsset("effects/test.efx", text);
        using var result = JsonDocument.Parse(Tools().Save("bad.pk3", [asset]));
        Assert.False(result.RootElement.GetProperty("Valid").GetBoolean());
        Assert.Contains("BADFLAG", result.RootElement.GetProperty("Errors").ToString());
        Assert.Contains("first 7 flags", result.RootElement.GetProperty("Warnings").ToString());
        Assert.False(File.Exists(Path.Combine(_dir, "bad.pk3")));
    }

    [Fact]
    public void DescribesStoredEnumIndexesBeforeFilteringAndPaging()
    {
        _profile.Kind = GameKind.SWGL;
        var tools = Tools();
        using var result = JsonDocument.Parse(tools.Describe("weapon.wpn", "ammotype", "AMMO_BLASTER"));
        var details = result.RootElement.GetProperty("Fields")[0].GetProperty("Details");
        Assert.Equal("2", details.GetProperty("Values")[0].GetString());
        Assert.Equal("AMMO_BLASTER", details.GetProperty("Options")[0].GetProperty("Token").GetString());
        using var page = JsonDocument.Parse(tools.Describe("weapon.wpn", "ammotype", valueOffset: 2));
        Assert.Equal("2", page.RootElement.GetProperty("Fields")[0].GetProperty("Details").GetProperty("Values")[0].GetString());
        Assert.Throws<McpException>(() => tools.Describe(valueOffset: -1));
    }

    [Fact]
    public void ResolvesDynamicKeysAndHidesChildrenOfOtherGames()
    {
        var templates = TestApp.Templates();
        templates.FindForFile("a.mbch")!.Fields.Add(new FieldTemplate
        {
            Field = "Hidden", Type = "block", Games = ["ja"], Fields = [new() { Field = "HiddenChild" }]
        });
        var tools = new McpTools(_profile, templates, _dir);
        Assert.DoesNotContain("HiddenChild", tools.Describe("a.mbch"));
        using var result = JsonDocument.Parse(tools.Describe("a.mbch", "WP_CUSTOMFlags"));
        var field = Assert.Single(result.RootElement.GetProperty("Fields").EnumerateArray());
        Assert.Equal("weapon_flags", field.GetProperty("EnumRef").GetString());
        Assert.Equal("WP_CUSTOMFlags", field.GetProperty("Field").GetString());
    }

    [Fact]
    public void TextPagingPreservesSurrogatePairsAndRejectsChangedSources()
    {
        string path = WriteText("page.txt", new string('a', 16383) + "\U0001F680end");
        _profile.LoosePaths.Add(path);
        var tools = Tools();
        JsonElement Page(int offset)
        {
            var block = Assert.IsType<TextContentBlock>(Assert.Single(tools.Preview(ResultId(tools), offset).Content));
            using var page = JsonDocument.Parse(block.Text);
            return page.RootElement.Clone();
        }
        Assert.Equal(16383, Page(0).GetProperty("End").GetInt32());
        Assert.Equal("\U0001F680end", Page(16383).GetProperty("Text").GetString());
        Assert.Throws<McpException>(() => tools.Preview(ResultId(tools), 16384));
        File.WriteAllText(path, "changed");
        Assert.Throws<McpException>(() => tools.Preview(ResultId(tools)));
    }

    [Fact]
    public void PreviewsBmpByWindowsStylePathWithoutChangingTextureFormats()
    {
        byte[] bmp = Convert.FromHexString("424D3A000000000000003600000028000000010000000100000001001800" +
            "0000000004000000000000000000000000000000000000000000FF00");
        string path = Path.Combine(_dir, "icons.pk3");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        using (var stream = archive.CreateEntry("gfx/icon.bmp").Open())
            stream.Write(bmp);
        _profile.Pk3Paths.Add(path);
        var tools = Tools();
        using var result = JsonDocument.Parse(tools.Search(@"gfx\icon"));
        Assert.Single(result.RootElement.GetProperty("Matches").EnumerateArray());
        Assert.Throws<McpException>(() => tools.Preview(ResultId(tools), 1));
        Assert.IsType<ImageContentBlock>(Assert.Single(tools.Preview(ResultId(tools)).Content));
        Assert.False(GameImageDecoder.DecodeTexture(bmp, ".bmp", out _, out _, out _));
    }

    [Fact]
    public void SkippedBinaryDatDoesNotConsumeTextFromLaterDuplicate()
    {
        string path = Path.Combine(_dir, "mixed.pk3");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            archive.CreateEntry("data/");
            using (var binary = archive.CreateEntry("data/items.dat").Open())
                binary.Write([0, 1, 2]);
            using var writer = new StreamWriter(archive.CreateEntry("data/items.dat").Open());
            writer.Write("second member");
        }
        _profile.Pk3Paths.Add(path);
        var tools = Tools();
        using var hits = JsonDocument.Parse(tools.Search("second member", contents: true));
        var match = Assert.Single(hits.RootElement.GetProperty("Matches").EnumerateArray());
        Assert.Equal(2, match.GetProperty("Index").GetInt32());
        Assert.Throws<McpException>(() => tools.Preview(ResultId(tools)));
        var page = Assert.IsType<TextContentBlock>(Assert.Single(tools.Preview(match.GetProperty("id").GetInt32()).Content));
        Assert.Contains("second member", page.Text);
    }

    [Fact]
    public void ReportsEachLoadAndRangeErrorOnceBeforeLimitingResults()
    {
        var assets = Enumerable.Range(0, 24)
            .Select(i => new McpAsset($"sabers/{i}.sab", Saber.Replace("2", "9"))).ToArray();
        using var result = JsonDocument.Parse(Tools().Validate(assets));
        var errors = result.RootElement.GetProperty("Errors").EnumerateArray().Select(e => e.GetString()!).ToList();
        Assert.Equal(48, errors.Count);
        foreach (var asset in assets)
        {
            var messages = errors.Where(e => e.StartsWith(asset.Path + " ", StringComparison.Ordinal)).ToList();
            Assert.Single(messages, e => e.Contains("must be from 1 to 8"));
            Assert.Single(messages, e => e.Contains("above maximum"));
        }
    }

    [Fact]
    public void DescribesConditionalRulesAndLimitsFromTheFieldTemplate()
    {
        var templates = TestApp.Templates();
        var field = templates.FindForFile("a.sab")!.Fields.Single(f => f.Matches("numBlades"));
        field.Regex = "^[1-8]$";
        field.Default = "1";
        field.RequiredWhen = new() { Field = "enabled", Equal = "1" };
        field.BlockNames = ["first", "second"];
        field.Unique = true;
        field.WarningLength = 3;
        using var result = JsonDocument.Parse(new McpTools(_profile, templates, _dir).Describe("a.sab", "numBlades"));
        var details = result.RootElement.GetProperty("Fields")[0].GetProperty("Details");
        Assert.Equal(field.Regex, details.GetProperty("Regex").GetString());
        Assert.Equal("1", details.GetProperty("Default").GetString());
        Assert.Equal("enabled", details.GetProperty("RequiredWhen").GetProperty("Field").GetString());
        Assert.Equal("second", details.GetProperty("BlockNames")[1].GetString());
        Assert.True(details.GetProperty("Unique").GetBoolean());
        Assert.Equal(3, details.GetProperty("WarningLength").GetInt32());
    }

    [Fact]
    public void RejectsUnpairedSurrogatesWithAnExplicitEncodingError()
    {
        var error = Assert.Throws<McpException>(() => Tools().Save("bad.pk3", [new("a.sab", Saber + "\uD800")]));
        Assert.Contains("UTF-8", error.Message);
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public void StartupRequiresLoadedEnumValues()
    {
        WriteText("formats/example.json", """{"Format":"example","Extensions":[".example"]}""");
        void CheckMissing() => Assert.Contains("Templates/enums",
            Assert.Throws<InvalidDataException>(() => McpHost.LoadTemplates(_dir, GameKind.MB2)).Message);
        CheckMissing();
        Directory.CreateDirectory(Path.Combine(_dir, "enums"));
        CheckMissing();
        WriteText("enums/example.json", """{"Id":"example","Values":[]}""");
        CheckMissing();
        WriteText("enums/example.json", """{"Id":"example","Values":[{"Value":"x","Label":"Example"}]}""");
        Assert.Single(McpHost.LoadTemplates(_dir, GameKind.MB2).Templates);
    }

    [Fact]
    public void RendersVisibleGlmGeometryWithoutAnOpenGlContext()
    {
        var mesh = ModelFixtures.Mesh("body", System.Numerics.Vector3.Zero);
        byte[] png = Rendering.ModelThumbnail.Render(ModelFixtures.Glm("test", mesh), true);
        using var bitmap = SkiaSharp.SKBitmap.Decode(png);
        Assert.True(bitmap.Pixels.Count(p => p != bitmap.GetPixel(0, 0)) > 1000);
    }

    [Fact]
    public void RechecksEveryFileBeforeWritingAndPreservesSubmittedBytes()
    {
        var tools = Tools();
        Assert.Contains("numBlades", tools.Describe("file.sab", "numBlades"), StringComparison.OrdinalIgnoreCase);
        var first = new McpAsset("ext_data/sabers/a.sab", Saber);
        var second = new McpAsset("ext_data/sabers/b.sab", Saber.Replace("new_saber", "another"));
        const string name = "pack.pk3";
        string target = Path.Combine(_dir, name);
        Assert.Contains("\"Valid\":true", tools.Validate([first, second]));
        Assert.False(File.Exists(target));
        Assert.Contains("\"Valid\":false", tools.Save(name, [first, second with { Text = Saber.Replace("2", "9") }]));
        Assert.False(File.Exists(target));
        Assert.Contains(name, tools.Save(name, [first, second]));
        Assert.Throws<McpException>(() => tools.Save(name, [first]));
        using var archive = ZipFile.OpenRead(target);
        Assert.Equal(2, archive.Entries.Count);
        using var stream = archive.GetEntry(first.Path)!.Open();
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        Assert.Equal(Encoding.UTF8.GetBytes(Saber), bytes.ToArray());
    }

    [Fact]
    public void RejectsEscapesUnsupportedFormatsAndConflictingDestinations()
    {
        var tools = Tools();
        var asset = new McpAsset("test.sab", Saber);
        foreach (string name in new[] { "../bad.pk3", @"..\bad.pk3", "C:bad.pk3", "bad.zip", "CON.pk3" })
            Assert.Throws<McpException>(() => tools.Save(name, [asset]));
        foreach (string path in new[] { "../bad.sab", "/bad.sab", "bad.exe", "TEST.SAB", "test.sab/x.sab" })
            Assert.Throws<McpException>(() => tools.Save("p.pk3", [asset, asset with { Path = path }]));
        Assert.Empty(Directory.GetFiles(_dir));
    }
}
