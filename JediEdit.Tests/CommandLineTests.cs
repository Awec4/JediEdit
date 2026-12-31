using System.IO.Compression;
using System.Text.Json;
using JediEdit.Models.Game;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public sealed class CommandLineTests : TempFolderTests
{
    private string Store => Path.Combine(_dir, "profiles.json");

    private string Run(int expected, params string[] args)
    {
        using var writer = new StringWriter();
        int status = CommandLine.Run(args, writer, Store);
        Assert.True(status == expected, writer.ToString());
        return writer.ToString();
    }

    [Fact]
    public void CheckAndMcpRespectConfiguredProfileLimits()
    {
        var limits = new FileSizeLimits { TextMiB = 1 };
        string path = WriteText("large.txt", new string('x', limits.TextBytes + 1));
        using var writer = new StringWriter();
        Assert.Equal(2, CommandLine.Run(["--check", path, "--game", "ja"], writer, Store, limits));
        Assert.Contains("large.txt", writer.ToString());
        var settings = new ProfileSettings();
        settings.LoosePaths.Add(path);
        var tools = new McpTools(settings, TestApp.Templates(), _dir, limits);
        using var result = JsonDocument.Parse(tools.Search("large.txt"));
        Assert.Contains(result.RootElement.GetProperty("Failures").EnumerateArray(),
            failure => failure.GetString()!.Contains("large.txt"));
    }

    [Fact]
    public void Check_FolderUsesSaveChecksAndLeavesFilesAlone()
    {
        const string text = "ClassInfo\r\n{\r\nname \"\"\r\n}\r\n";
        string path = WriteText("a.mbch", text);
        string clean = WriteText("other.txt", "hello");
        Assert.Contains("Checked 1", Run(0, "--check", clean, "--game", "ja"));
        using var result = JsonDocument.Parse(Run(1, "--check", _dir, "--game", "MB2", "--json"));
        var root = result.RootElement;
        Assert.Equal(1, root.GetProperty("version").GetInt32());
        Assert.Equal(1, root.GetProperty("exitCode").GetInt32());
        Assert.Equal(2, root.GetProperty("checkedFiles").GetInt32());
        Assert.Contains(root.GetProperty("issues").EnumerateArray(), i =>
            i.GetProperty("code").GetString() == DiagnosticCodes.RequiredFieldBlankOrMissing);
        Assert.Contains(DiagnosticCodes.RequiredFieldBlankOrMissing, root.GetProperty("blockers").ToString());
        Assert.Equal(text, File.ReadAllText(path));
        Assert.Equal(2, Directory.GetFiles(_dir).Length);
    }

    [Fact]
    public void Check_ArchiveAndMissingFileKeepBothResults()
    {
        string path = Path.Combine(_dir, "test.pk3");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        using (var writer = new StreamWriter(zip.CreateEntry("a.mbch").Open()))
            writer.Write("ClassInfo\n{\nname \"\"\n}\n");
        string output = Run(2, "--check", path, Path.Combine(_dir, "missing.npc"), "--game", "mb2");
        Assert.Contains(DiagnosticCodes.RequiredFieldBlankOrMissing, output);
        Assert.Contains("missing.npc", output);
    }

    [Fact]
    public void List_MatchesGridForLooseCopiesByNameAndId()
    {
        string first = WriteText(Path.Combine("one", "a.mbch"), "ClassInfo\n{\nname one\n}\n");
        string last = WriteText(Path.Combine("two", "a.mbch"), "ClassInfo\n{\nname two\n}\n");
        var settings = new ProfileSettings { Name = "Demo", LoosePaths = [first, last] };
        string original = JsonSerializer.Serialize(new[] { settings });
        File.WriteAllText(Store, original);
        var vm = TestApp.CreateViewModel();
        vm.Open(first, last);
        using var result = JsonDocument.Parse(Run(0, "--list", "demo", "--json"));
        var entries = result.RootElement.GetProperty("entries").EnumerateArray()
            .ToDictionary(e => e.GetProperty("source").GetString()!, e => e.GetProperty("status").GetString());
        Assert.Equal(2, entries.Count);
        Assert.Equal("winner", entries[last]);
        Assert.Equal("shadowed", entries[first]);
        Assert.Equal(2, vm.Rows.Count);
        foreach (var row in vm.Rows)
            Assert.Equal(row.IsWinner ? "winner" : row.IsShadowed ? "shadowed" : "unique",
                entries[row.Entry.File.SourceLocation]);
        Assert.Contains("shadowed", Run(0, "--list", settings.Id.ToString()));
        Assert.Equal(original, File.ReadAllText(Store));
    }

    [Fact]
    public void List_BrokenStoreDoesNotWriteRecoveryFiles()
    {
        File.WriteAllText(Store, "{");
        Run(2, "--list", "demo");
        Assert.Equal("{", File.ReadAllText(Store));
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Theory]
    [InlineData("--check")]
    [InlineData("--check a.mbch --game 1")]
    [InlineData("--check a.mbch --game bogus")]
    [InlineData("--list one two")]
    [InlineData("--list --json")]
    public void WrongUse_ReturnsVersionedError(string command)
    {
        using var result = JsonDocument.Parse(Run(2, (command + " --json").Split(' ')));
        Assert.Equal(2, result.RootElement.GetProperty("exitCode").GetInt32());
        Assert.Contains("Usage", result.RootElement.GetProperty("failures").ToString());
    }
}
