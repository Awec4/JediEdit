using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// Regression coverage for editor tab/column visibility, read-only .dat handling,
/// and malformed-file safety.
/// </summary>
public class UiVisibilityTests : IDisposable
{
    private readonly string _dir;

    public UiVisibilityTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "jediedit-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string WriteFile(string name, string body)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, body);
        return path;
    }

    private static MainViewModel CreateVm()
    {
        return new MainViewModel(TestPaths.RepoRoot, new AppSettings { AutoLoadLastProfile = false }, []);
    }

    private static void Load(MainViewModel vm, params string[] paths)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, paths);
        vm.RebuildRows();
    }

    [Fact]
    public async Task FormTab_HiddenForTxtAndUnstructuredDat_ShownForTemplateFormats()
    {
        string txt = WriteFile("readme.txt", "hello\r\n");
        string dat = WriteFile("dms.dat", "name\t\"item\"\r\n");
        string items = WriteFile("items.dat", "{\r\n\titemname\tITM_NONE\r\n}\r\n");
        string mbch = WriteFile("a.mbch", "ClassInfo\r\n{\r\n\tname\t\"a\"\r\n}\r\n");

        var vm = CreateVm();
        Load(vm, txt, dat, items, mbch);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "readme.txt"));
        Assert.False(vm.ShowFormTab);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "dms.dat"));
        Assert.False(vm.ShowFormTab);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "items.dat"));
        Assert.True(vm.ShowFormTab);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".mbch"));
        Assert.True(vm.ShowFormTab);
    }

    [Fact]
    public async Task DiagnosticsTab_HiddenWhenNoIssues_ShownWhenIssuesExist()
    {
        string broken = WriteFile("broken.mbch",
            "ClassInfo\r\n{\r\n\tname\t\"broken\"\r\n\tclassflagsx\tCFL_NOPICKUPS\r\n}\r\n");
        string clean = WriteFile("clean.mbch",
            "ClassInfo\r\n{\r\n\tname\t\"clean\"\r\n}\r\n");

        var vm = CreateVm();
        Load(vm, broken, clean);
        Assert.False(vm.ShowDiagnosticsTab);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.EntryPath == "broken.mbch"));
        Assert.True(vm.HasDiagnostics);
        Assert.True(vm.ShowDiagnosticsTab);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.EntryPath == "clean.mbch"));
        Assert.False(vm.HasDiagnostics);
        Assert.False(vm.ShowDiagnosticsTab);
    }

    [Fact]
    public void TypeColumn_HiddenWhenFileTypeSelected()
    {
        string txt = WriteFile("readme.txt", "hello\r\n");
        string mbch = WriteFile("a.mbch", "ClassInfo\r\n{\r\n\tname\t\"a\"\r\n}\r\n");

        var vm = CreateVm();
        Load(vm, txt, mbch);
        Assert.True(vm.ShowTypeColumn);

        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == ".mbch");
        Assert.False(vm.ShowTypeColumn);

        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == "all");
        Assert.True(vm.ShowTypeColumn);
    }

    [Fact]
    public async Task UnstructuredTextDat_RawIsReadOnlyAndEditsAreIgnored()
    {
        const string body = "name\t\"item\"\r\n";
        string dat = WriteFile("dms.dat", body);

        var vm = CreateVm();
        Load(vm, dat);
        await vm.TrySelectRowAsync(vm.Rows.Single());

        Assert.False(vm.ShowFormTab);
        Assert.False(vm.IsRawEditable);
        Assert.False(vm.Editor.IsEnabled);
        Assert.Equal(body, vm.Editor.Text);
        Assert.Contains("read-only", vm.RawEditorHelpText);

        vm.Editor.Text = "corrupted";
        vm.ApplyEditorText(vm.Editor.Text);

        Assert.False(vm.SelectedRow!.Entry.File.HasPendingEdits);
        Assert.Equal(body, vm.SelectedRow.Entry.File.CurrentText);
    }

    [Fact]
    public void BinaryDat_IsNotLoaded()
    {
        string dat = Path.Combine(_dir, "binary.dat");
        File.WriteAllBytes(dat, [0x00, 0x01, 0x02, 0x03, (byte)'a', 0x7F]);

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        var loaded = new FileService().LoadLooseFiles(profile, [dat]);

        Assert.Empty(loaded);
        Assert.Empty(profile.Files);
    }

    [Fact]
    public void BinaryDat_RawDisplayIsEmpty()
    {
        var file = new GameFile([0x00, 0x01, 0x02, (byte)'x'], "binary.dat", null, null, 0);

        Assert.False(file.IsTextContent);
        Assert.Equal(string.Empty, file.RawDisplayText);
    }

    [Fact]
    public void DeeplyNestedMalformedInput_DoesNotOverflowAndRoundTrips()
    {
        string text = new string('{', 5000) + new string('}', 5000);

        var document = FaParser.Parse(text);

        Assert.Equal(text, document.Serialize());
    }
}
