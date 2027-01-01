using System.Linq;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using Xunit;

namespace JediEdit.Tests;

public sealed class SoundLineTests
{
    [Theory]
    [InlineData(GameKind.JA, "sounds.cfg", true)]
    [InlineData(GameKind.JA, "sounds_default.cfg", false)]
    [InlineData(GameKind.MB2, "sounds_default.cfg", true)]
    [InlineData(GameKind.SWGL, "sounds_blue.cfg", true)]
    public async Task ChangeEachLineIndependently(GameKind kind, string path, bool editable)
    {
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Kind = kind });
        vm.SetActiveProfile(profile);
        var file = new GameFile("hero\r\n\nm"u8.ToArray(), path, "a.pk3", null, 0);
        profile.AddFile(file);
        vm.RebuildRows();
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Assert.Equal(editable, vm.HasAnimationRanges);
        if (!editable) return;
        vm.RangeOperands = "other";
        vm.ApplyRange();
        Assert.Equal("other\r\n\nm", file.CurrentText);
        vm.SelectedRange = vm.AnimationRanges.Last();
        vm.RangeOperands = "f";
        vm.ApplyRange();
        Assert.Equal("other\r\n\nf", file.CurrentText);
    }
}
