using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public sealed class ArenaTests : TempFolderTests
{
    [Fact]
    public void MapNameCannotResolveAnEmbeddedPath()
    {
        var profile = TestApp.CreateViewModel().Open();
        profile.AddFile(new JediEdit.Models.Game.GameFile([], "maps/sub/a.bsp", "test.pk3", null, 0));
        Assert.Null(profile.ArenaMap("sub/a"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SecondMapEditPreservesFirstAndReportsBrokenLinks(bool archive)
    {
        const string source = "{\r\nmap a\r\nfuture 5\r\nbots \"one two\"\r\nlongname \"One\" // keep\r\n}\r\n{\nmap b\nlongname \"Two\"\n}\n{\nmap A\n}\n";
        string path = Path.Combine(_dir, "maps.arena");
        string bsp = Path.Combine(_dir, "a.bsp");
        File.WriteAllText(path, source);
        File.WriteAllText(bsp, "");
        var vm = TestApp.CreateViewModel();
        var profile = vm.Open(archive ? [] : [path, bsp]);
        if (archive)
        {
            string pk3 = Path.Combine(_dir, "a.pk3");
            using (var zip = ZipFile.Open(pk3, ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(path, "scripts/maps.arena");
                zip.CreateEntryFromFile(bsp, "maps/a.bsp");
            }
            new FileService().LoadPk3(profile, pk3);
            vm.RebuildRows();
        }
        var rows = vm.Rows.Where(r => r.Extension == ".arena").OrderBy(r => r.Entry.BlockIndex).ToArray();
        Assert.Equal(3, rows.Length);
        Assert.Contains(vm.FileTypeTabs, t => t.Id == ".arena");
        await vm.TrySelectRowAsync(rows[0]);
        Assert.Single(vm.Form!.Sections.Single().RelatedFiles);
        Assert.Equal("Map file", vm.Form.Sections.Single().RelatedHeading);
        Assert.DoesNotContain(vm.DiagnosticIssues, i => i.Code == DiagnosticCodes.UnknownKey);
        foreach (string key in new[] { "fraglimit", "timelimit" })
        {
            var field = vm.Form.Field(key);
            field.Value = "invalid";
            vm.Form.Commit();
            Assert.NotEmpty(field.Error);
            field.Value = "";
            vm.Form.Commit();
            Assert.Equal(source, vm.Editor.Text);
        }
        Assert.Contains(vm.DiagnosticIssues, i => i.Code == "arena-duplicate");
        await vm.TrySelectRowAsync(rows[1]);
        Assert.Contains(vm.DiagnosticIssues, i => i.Code == "arena-missing");
        vm.Form!.Field("longname").Value = "New";
        vm.Form.Commit();
        Assert.Equal(source.Replace("Two", "New"), vm.Editor.Text);
    }
}
