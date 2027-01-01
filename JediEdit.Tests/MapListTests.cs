using System.Text;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public sealed class MapListTests : TempFolderTests
{
    [Fact]
    public void FolderAndCommandLineRecognizeOnlyTheGameMapList()
    {
        string list = Path.GetFullPath(WriteText(KnownFormats.MapList, "one"));
        WriteText("ext_data/mb2/team.info", "other");
        WriteText("other/maps.info", "other");
        Assert.Equal(list, Assert.Single(FolderScan.Read(_dir, TestContext.Current.CancellationToken).All));
        Assert.Equal(list, Assert.Single(FileService.EnumerateLooseTextFiles(Path.GetDirectoryName(list)!)));
        using var output = new StringWriter();
        Assert.Equal(0, CommandLine.Run(["--check", list, "--game", "mb2"], output));
    }

    [Fact]
    public async Task OpenWinningTargetsAndPreserveOtherLines()
    {
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Kind = GameKind.MB2 });
        vm.SetActiveProfile(profile);
        var list = new GameFile("one\r\n\nONE\r\nlast"u8.ToArray(), KnownFormats.MapList, "a.pk3", null, 0);
        profile.AddFile(list);
        profile.AddFile(new GameFile([], "maps/one.bsp", "a.pk3", null, 0) { IsUnloadedBinary = true });
        profile.AddFile(new GameFile(Encoding.UTF8.GetBytes("{\nmap one\n}"), "scripts/maps.arena", "a.pk3", null, 0));
        vm.RebuildRows();
        await vm.OpenFileInFormAsync(list);
        Assert.True(vm.HasMapTarget && vm.HasArenaTarget);
        Assert.Contains(vm.DiagnosticIssues, d => d.SourceOffset == 6);
        vm.ApplyEditorText("added\r\none\r\n\nONE\r\nlast");
        vm.ApplyEditorText("one\r\n\nadded\r\nONE\r\nlast");
        vm.ApplyEditorText("one\r\n\nadded\r\nlast");
        Assert.Equal("one\r\n\nadded\r\nlast", list.CurrentText);
        await vm.OpenArenaTarget();
        Assert.Equal(".arena", vm.SelectedRow?.Extension);
        await vm.OpenFileInFormAsync(list);
        await vm.OpenMapTarget();
        Assert.Equal(".bsp", vm.SelectedRow?.Extension);
    }
}
