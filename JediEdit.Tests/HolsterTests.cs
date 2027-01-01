using System.Linq;
using System.Text;
using JediEdit.Models.Game;
using Xunit;

namespace JediEdit.Tests;

public sealed class HolsterTests
{
    [Theory]
    [InlineData("holster.cfg")]
    [InlineData("holster_blue.cfg")]
    public async Task EditOnlyOneRepeatedAttachment(string path)
    {
        const string text = "{\nholsterType custom\nboneIndex HOLSTER_NONE\n}\n{\nholsterType custom\nposOffset \"1, 2, 3\" // keep\n}\n";
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Kind = GameKind.MB2 });
        vm.SetActiveProfile(profile);
        profile.AddFile(new GameFile(Encoding.UTF8.GetBytes(text), path, "test.pk3", null, 0));
        vm.RebuildRows();
        Assert.Equal(2, vm.Rows.Count);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.BlockIndex == 1));
        vm.Form!.Field("posOffset").Value = "1, -4, 3";
        vm.Form!.Commit();
        var reopened = new GameFile(Encoding.UTF8.GetBytes(vm.Editor.Text!), path, "test.pk3", null, 0);
        Assert.Equal(text.Replace(", 2,", ", -4,"), reopened.Document.Serialize());
        Assert.Null(TestApp.Templates().FindForFile(path, GameKind.JA));
    }

    [Fact]
    public async Task RichTextRemainsRaw()
    {
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Kind = GameKind.MB2 });
        vm.SetActiveProfile(profile);
        const string text = @"{\rtf1{font} body}";
        profile.AddFile(new GameFile(Encoding.UTF8.GetBytes(text), "holster.cfg", "test.pk3", null, 0));
        vm.RebuildRows();
        await vm.TrySelectRowAsync(Assert.Single(vm.Rows));
        Assert.Null(vm.Form);
        Assert.Contains(vm.DiagnosticIssues, d => d.Code == "holster-rich-text");
        Assert.Equal(text, vm.Editor.Text);
    }
}
