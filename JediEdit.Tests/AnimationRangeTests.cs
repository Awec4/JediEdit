using System.IO;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Services.Preview;
using Xunit;

namespace JediEdit.Tests;

public sealed class AnimationRangeTests : TempFolderTests
{
    [Fact]
    public async Task NamedEditPreservesOtherLayoutsAndReopensInPreview()
    {
        string path = Path.Combine(_dir, "animation.cfg");
        const string source = "0 1 2 3 4\r\n  WALK\t02  3\t-1 20// note\r\nunknown x\n";
        File.WriteAllText(path, source);
        var vm = TestApp.CreateViewModel();
        var file = vm.Open(path).Files.Single();
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Assert.Single(vm.AnimationRanges);
        vm.ApplyRange();
        Assert.False(file.HasPendingEdits);
        foreach (string bad in new[] { "2 3 0 0", "2 3 4 20", "2 -3 0 20" })
        {
            vm.RangeOperands = bad;
            vm.ApplyRange();
            Assert.NotEmpty(vm.RangeError);
            Assert.Equal(source, file.CurrentText);
        }
        vm.RangeOperands = "1 4 2 -12.5";
        vm.ApplyRange();
        Assert.Equal(source.Replace("02  3\t-1 20", "1  4\t2 -12.5"), file.CurrentText);
        File.WriteAllText(path, file.CurrentText);
        var reopened = TestApp.LoadLoose(path).Files.Single();
        Assert.Equal(new AnimationClip("WALK", 1, 4, 2, -12.5),
            AnimationClip.Parse(reopened.CurrentText, 8).Single(c => c.Name == "WALK"));
    }
}
