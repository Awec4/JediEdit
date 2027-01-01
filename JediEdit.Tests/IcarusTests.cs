using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

public sealed class IcarusTests : TempFolderTests
{
    [Fact]
    public async Task TextRequiresExplicitOptInAndJumpsToSource()
    {
        string path = Path.Combine(_dir, "plain.txt");
        const string text = "// ( ignored\r\n  ]";
        File.WriteAllText(path, text);
        var vm = TestApp.CreateViewModel();
        var file = vm.Open(path).Files.Single();
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Assert.Empty(vm.DiagnosticIssues);
        vm.TreatAsIcarus = true;
        var issue = Assert.Single(vm.DiagnosticIssues);
        Assert.Equal("Line 2, column 3", issue.Location);
        Assert.Equal(DiagnosticJumpKind.RawText, vm.NavigateToDiagnostic(issue));
        Assert.Equal(text.Length - 1, vm.SelectedRawOffset);
        vm.TreatAsIcarus = false;
        Assert.Empty(vm.DiagnosticIssues);
        Assert.False(file.HasPendingEdits);
    }

    [Fact]
    public async Task RawScriptPreservesUnknownCommandsThroughNewArchive()
    {
        string path = Path.Combine(_dir, "scripts.pk3");
        string copy = Path.Combine(_dir, "copy.pk3");
        const string text = "{\r\n  future ( \"a\\\"} ]\" , 123 ); /* [ */\r\n}\n";
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        using (var writer = new StreamWriter(zip.CreateEntry("scripts/a.icarus").Open()))
            writer.Write(text);
        var vm = TestApp.CreateViewModel();
        var profile = vm.Open();
        var files = new FileService();
        files.LoadPk3(profile, path);
        vm.RebuildRows();
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Assert.False(vm.ShowFormTab);
        Assert.Empty(vm.DiagnosticIssues);
        vm.ApplyEditorText(text[..^2]);
        Assert.Equal(0, Assert.Single(vm.DiagnosticIssues).SourceOffset);
        string edited = text.Replace("123", "456");
        vm.ApplyEditorText(edited);
        Assert.Empty(vm.DiagnosticIssues);
        new SaveService().SaveToNewPk3(path, copy, [profile.Files.Single()]);
        var reopened = new GameProfile(new ProfileSettings());
        files.LoadPk3(reopened, copy);
        Assert.Equal(edited, reopened.Files.Single().CurrentText);
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    [InlineData("\r")]
    public void MissingQuoteRecoversBeforeNextStatement(string newline)
    {
        string source = "\"broken" + newline + "say(\"}\")" + newline + " ]";
        var issues = IcarusDiagnostics.Scan(source);
        Assert.Equal(2, issues.Count);
        Assert.Equal(0, issues[0].SourceOffset);
        Assert.Equal("Line 3, column 2", issues[1].Location);
        Assert.Equal(source.Length - 1, issues[1].SourceOffset);
        Assert.Empty(IcarusDiagnostics.Scan("\"continued\\" + newline + "]\""));
    }
}
