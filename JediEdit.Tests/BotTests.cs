using System.Linq;
using System.Text;
using JediEdit.Models.Game;
using Xunit;

namespace JediEdit.Tests;

public sealed class BotTests
{
    [Theory]
    [InlineData("scripts/team.bot")]
    [InlineData("botfiles/bots.txt")]
    public async System.Threading.Tasks.Task BrowseAnonymousBotsWithoutChanges(string path)
    {
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings());
        vm.SetActiveProfile(profile);
        const string source = "{\nname ^1hero\nunknown a // keep\n}\n{\nname ^1hero\npersonality /missing.jkb\n}";
        var file = new GameFile(Encoding.UTF8.GetBytes(source), path, "test.pk3", null, 0);
        profile.AddFile(file);
        vm.RebuildRows();
        Assert.Equal(2, vm.Rows.Count);
        await vm.TrySelectRowAsync(vm.Rows.Last());
        Assert.NotNull(vm.Form);
        Assert.Equal(source, file.CurrentText);
        Assert.False(KnownFormats.HasForm("other/bots.txt"));
        Assert.False(profile.BotField("personality", "/missing.jkb"));
    }
}
