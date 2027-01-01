using System.Linq;
using System.Text;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using Xunit;

namespace JediEdit.Tests;

public sealed class SourceFieldTests
{
    [Fact]
    public async Task SaberFieldsOnlyChangeSelectedOccurrences()
    {
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Kind = GameKind.MB2 });
        vm.SetActiveProfile(profile);
        const string source = "all_sabers\r\nnone\n0\nlost\n1\nnone\n  20";
        var file = new GameFile(Encoding.UTF8.GetBytes(source), "saberauth.cfg", "a.pk3", null, 0);
        profile.AddFile(file);
        vm.RebuildRows();
        await vm.TrySelectRowAsync(vm.Rows.Single());
        vm.ApplyRange();
        Assert.False(file.HasPendingEdits);
        vm.SelectedRange = vm.AnimationRanges.Last();
        vm.RangeOperands = "-23";
        vm.ApplyRange();
        vm.SelectedRange = vm.AnimationRanges[2];
        vm.RangeOperands = "blade";
        vm.ApplyRange();
        Assert.Equal(source.Replace("20", "-23").Replace("lost", "blade"), file.CurrentText);
    }
}
