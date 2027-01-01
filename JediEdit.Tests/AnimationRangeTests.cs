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
        Assert.Contains("unchecked", vm.RangeError);
        File.WriteAllText(path, file.CurrentText);
        var reopened = TestApp.LoadLoose(path).Files.Single();
        Assert.Equal(new AnimationClip("WALK", 1, 4, 2, -12.5),
            AnimationClip.Parse(reopened.CurrentText, 8).Single(c => c.Name == "WALK"));
    }

    [Fact]
    public async Task DuplicateClipFollowsRawInsertionAndHistory()
    {
        string path = Path.Combine(_dir, "animation.cfg");
        const string source = "RUN 0 2 0 10\nRUN 4 2 0 10\n";
        File.WriteAllText(path, source);
        var vm = TestApp.CreateViewModel();
        vm.Open(path);
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Assert.NotEqual(vm.AnimationRanges[0].ToString(), vm.AnimationRanges[1].ToString());
        vm.SelectedRange = vm.AnimationRanges[1];
        vm.ApplyEditorText("WALK 0 1 0 20\n" + source);
        Assert.Equal("4 2 0 10", vm.RangeOperands);
        Assert.True(vm.Undo());
        Assert.Equal(source, vm.SelectedRange?.Source);
        Assert.True(vm.Redo());
        Assert.Equal(vm.Editor.Text, vm.SelectedRange?.Source);
        Assert.Equal("4 2 0 10", vm.RangeOperands);
        await vm.ApplyComparisonRevertAsync(vm.CompareChanges(vm.Rows.Single().Entry.File));
        Assert.Equal(source, vm.SelectedRange?.Source);
        Assert.Equal("4 2 0 10", vm.RangeOperands);
    }

    [Fact]
    public async Task ArchiveSiblingBoundsRejectOverflowAndAllowLastFrame()
    {
        var vm = TestApp.CreateViewModel();
        var profile = vm.Open();
        new JediEdit.Services.FileService().LoadPk3(profile, ModelFixtures.WriteVehicles(Path.Combine(_dir, "a.pk3")));
        vm.RebuildRows();
        var row = vm.Rows.Single(r => r.Entry.File.FileName == "animation.cfg" &&
            r.Entry.File.EntryPath.Contains(ModelFixtures.TurningFighter));
        await vm.TrySelectRowAsync(row);
        vm.RangeOperands = "15 2 0 10";
        vm.ApplyRange();
        Assert.Contains("16 frames", vm.RangeError);
        Assert.False(row.Entry.File.HasPendingEdits);
        vm.RangeOperands = "15 1 0 10";
        vm.ApplyRange();
        Assert.Empty(vm.RangeError);
        Assert.Contains("15 1 0 10", vm.Editor.Text);
    }
}
