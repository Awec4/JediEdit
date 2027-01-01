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
    public async Task FailedRebuildKeepsLastVerifiedScript()
    {
        var token = TestContext.Current.CancellationToken;
        string input = Path.Combine(_dir, "scripts.pk3"), output = Path.Combine(_dir, "saved.pk3");
        using (var zip = ZipFile.Open(input, ZipArchiveMode.Create))
        using (var stream = zip.CreateEntry("scripts/task.icarus").Open()) stream.Write("print ( 1 );"u8);
        var browser = new AssetBrowserViewModel(null)
        {
            ScriptSettings = new AppSettings
            {
                IcarusCompiler = Path.GetFullPath("compiler"), IcarusArguments = ["{input}", "{output}"]
            }
        };
        await browser.BrowseAsync(input, true, token);
        var source = browser.Selected = browser.Rows.Single();
        var bytes = new byte[17];
        "IBI\0"u8.CopyTo(bytes);
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(4), 1.57f);
        int exit = 0;
        Task<(int, string)> Run(System.Diagnostics.ProcessStartInfo start, CancellationToken ct)
        {
            Assert.Equal("print ( 1 );", File.ReadAllText(start.ArgumentList[0]));
            File.WriteAllBytes(start.ArgumentList[1], exit == 0 ? bytes : [1]);
            return Task.FromResult((exit, "test"));
        }
        await browser.CompileScriptAsync(token, Run);
        var compiled = browser.Rows.Single(r => r.GamePath == "scripts/task.ibi");
        var previous = compiled.Change;
        browser.Selected = source;
        exit = 2;
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.CompileScriptAsync(token, Run));
        Assert.Same(previous, compiled.Change);
        await browser.SaveAsync(output, token);
        using var result = ZipFile.OpenRead(output);
        using var streamOut = result.GetEntry("scripts/task.ibi")!.Open();
        using var buffer = new MemoryStream();
        await streamOut.CopyToAsync(buffer, token);
        Assert.Equal(bytes, buffer.ToArray());
    }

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
