using System.Text.Json;
using JediEdit.Services;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace JediEdit.Tests;

public sealed partial class McpTests
{
    private static int ResultId(McpTools tools, string query = "") =>
        JsonDocument.Parse(tools.Search(query)).RootElement.GetProperty("Matches")[0].GetProperty("id").GetInt32();

    [Fact]
    public void ShadowedListsOnlyOtherLosingCopies()
    {
        foreach (string folder in new[] { "a", "b", "c" })
            _profile.LoosePaths.Add(WriteText($"{folder}/test.sab", Saber));
        using var result = JsonDocument.Parse(Tools().Search("test.sab"));
        var matches = result.RootElement.GetProperty("Matches").EnumerateArray().ToArray();
        Assert.Equal(3, matches.Length);
        var losers = matches.Where(m => !m.GetProperty("Winner").GetBoolean())
            .Select(m => m.GetProperty("id").GetInt32()).ToArray();
        Assert.Equal(2, losers.Length);
        foreach (var match in matches)
        {
            int id = match.GetProperty("id").GetInt32();
            var expected = losers.Where(other => other != id).Order().ToArray();
            Assert.Equal(expected.Length, match.GetProperty("ShadowedCount").GetInt32());
            Assert.Equal(expected, match.GetProperty("Shadowed").EnumerateArray().Select(m => m.GetProperty("id").GetInt32()).Order());
        }
    }

    [Fact]
    public async Task References_PageShadowedTeamsReportCoverageAndRejectForeignIds()
    {
        const string team = "name Heroes\nClasses\n{\nclass1 one\n}\n";
        _profile.LoosePaths.AddRange([WriteText("one.mbch", "ClassInfo\n{\nname One\n}\n"),
            WriteText("unused.mbch", "ClassInfo\n{\nname Unused\n}\n"),
            WriteText("a/team.mbtc", team), WriteText("b/team.mbtc", team), Path.Combine(_dir, "missing.pk3")]);
        var tools = Tools();
        var cancellation = TestContext.Current.CancellationToken;
        int id = ResultId(tools, "one.mbch");
        string search = tools.Search("team");
        Assert.DoesNotContain(_root.Name, search);
        Assert.Contains("Later loose file", search);
        using var first = JsonDocument.Parse(await tools.FindReferences(id, limit: 1, cancellation: cancellation));
        Assert.True(first.RootElement.GetProperty("More").GetBoolean());
        Assert.Contains(".mbtc", first.RootElement.GetProperty("Searched").ToString());
        Assert.Equal(1, first.RootElement.GetProperty("FailureCount").GetInt32());
        var match = first.RootElement.GetProperty("Matches")[0];
        Assert.False(match.GetProperty("Winner").GetBoolean());
        Assert.Contains("Class 1", match.GetProperty("Field").GetString(), StringComparison.OrdinalIgnoreCase);
        using var next = JsonDocument.Parse(await tools.FindReferences(id, offset: 1, cancellation: cancellation));
        Assert.True(next.RootElement.GetProperty("Matches")[0].GetProperty("Winner").GetBoolean());
        Assert.DoesNotContain(_root.Name, next.RootElement.ToString());
        using var none = JsonDocument.Parse(await tools.FindReferences(ResultId(tools, "unused"), cancellation: cancellation));
        Assert.Empty(none.RootElement.GetProperty("Matches").EnumerateArray());
        await Assert.ThrowsAsync<McpException>(() => Tools().FindReferences(id, cancellation: cancellation));
    }

    private static string ContentHash(McpTools tools, int id)
    {
        var page = Assert.IsType<TextContentBlock>(Assert.Single(tools.Preview(id).Content));
        return JsonDocument.Parse(page.Text).RootElement.GetProperty("ContentHash").GetString()!;
    }

    [Fact]
    public void EditPreview_PreservesLayoutAndIsAtomic()
    {
        const string text = "ClassInfo\r\n{\r\nname \"\" // preserve\r\nclassflags \"a | b\"\r\nhealth 1\r\nhealth 2\r\n}\r\n";
        string path = WriteText("test.mbch", text);
        _profile.LoosePaths.Add(path);
        var tools = Tools();
        int id = ResultId(tools);
        string hash = ContentHash(tools, id);
        var name = new McpEdit("ClassInfo", 0, "name", "", "Test");
        var flags = new McpEdit("classinfo", 0, "classflags", "a | b", "a | c");
        Assert.Throws<McpException>(() => tools.PreviewEdits(id, "stale", [name]));
        Assert.Throws<McpException>(() => tools.PreviewEdits(id, hash, [name, flags with { OldValue = "x" }]));
        Assert.Throws<McpException>(() => tools.PreviewEdits(id, hash, [name, new("ClassInfo", 0, "health", "1", "3")]));
        using var preview = JsonDocument.Parse(tools.PreviewEdits(id, hash, [name, flags]));
        Assert.Equal(text.Replace("\"\"", "\"Test\"").Replace("a | b", "a | c"), preview.RootElement.GetProperty("Text").GetString());
        Assert.Equal(2, preview.RootElement.GetProperty("ChangedLines").GetArrayLength());
        Assert.Contains("JE5004", preview.RootElement.GetProperty("RemovedIssues").ToString());
        Assert.Equal(text, File.ReadAllText(path));
        Assert.Equal(hash, ContentHash(tools, id));
    }

    [Fact]
    public void EditPreview_RefusesLegacyBytesAndSelectsTheSpecifiedBlock()
    {
        string path = WriteText("legacy.sab", "");
        File.WriteAllBytes(path, [.. "saber\n{\nname "u8, 0xe9, 10, 125]);
        _profile.LoosePaths.AddRange([path, WriteText("two.sab", Saber + Saber)]);
        var tools = Tools();
        int legacy = ResultId(tools, "legacy");
        var edit = new McpEdit("new_saber", 1, "numBlades", "2", "9");
        Assert.Contains("UTF-8", Assert.Throws<McpException>(() =>
            tools.PreviewEdits(legacy, ContentHash(tools, legacy), [edit])).Message);
        int id = ResultId(tools, "two");
        using var preview = JsonDocument.Parse(tools.PreviewEdits(id, ContentHash(tools, id), [edit]));
        Assert.Equal(Saber + Saber.Replace("2", "9"), preview.RootElement.GetProperty("Text").GetString());
        Assert.NotEmpty(preview.RootElement.GetProperty("NewIssues").EnumerateArray());
        Assert.NotNull(McpHost.Options(tools).ToolCollection);
    }

    [Fact]
    public void EditPreview_RejectsOversizedResultsAndChangedSourcesWithoutLeakingPaths()
    {
        string path = WriteText("small.sab", Saber);
        _profile.LoosePaths.Add(path);
        var tools = Tools();
        int id = ResultId(tools);
        string hash = ContentHash(tools, id);
        var edit = new McpEdit("new_saber", 0, "numBlades", "2", new string('2', 16384));
        Assert.Contains("limit", Assert.Throws<McpException>(() => tools.PreviewEdits(id, hash, [edit])).Message);
        File.WriteAllText(path, Saber + Saber);
        Assert.DoesNotContain(_root.Name, Assert.Throws<McpException>(() =>
            tools.PreviewEdits(id, hash, [edit with { NewValue = "3" }])).Message);
        Assert.DoesNotContain(_root.Name, Assert.Throws<McpException>(() => tools.Preview(id)).Message);
    }
}
