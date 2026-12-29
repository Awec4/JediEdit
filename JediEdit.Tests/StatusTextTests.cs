using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>What the status bar shows, and for how long.</summary>
public sealed class StatusTextTests : TempFolderTests
{
    private string WriteDrone() => WriteText(SampleClasses.DroneFile, SampleClasses.Drone);

    [Fact]
    public void TransientStatus_SurvivesUpdateStatus()
    {
        var vm = TestApp.CreateViewModel();
        vm.Open(WriteDrone());

        vm.ShowTransientStatus("Saved copy: C:\\out\\x.mbch");

        // Trigger UpdateStatus through a filter change; the transient message wins.
        vm.FilterText = "cave";

        Assert.Equal("Saved copy: C:\\out\\x.mbch", vm.StatusText);
    }

    [Fact]
    public async Task TransientStatus_ExpiresWithoutFurtherUpdateStatus()
    {
        var vm = TestApp.CreateViewModel(new AppSettings { AutoLoadLastProfile = false },
            [],
            transientStatusLifetime: TimeSpan.FromMilliseconds(30));
        vm.Open(WriteDrone());

        vm.ShowTransientStatus("Saved copy: C:\\out\\x.mbch");
        Assert.Equal("Saved copy: C:\\out\\x.mbch", vm.StatusText);

        await Task.Delay(300, TestContext.Current.CancellationToken);

        Assert.DoesNotContain("Saved copy", vm.StatusText);
        Assert.Contains("Profile:", vm.StatusText);
    }

    [Fact]
    public async Task ShadowedWarning_SurvivesUpdateStatus()
    {
        string first = WriteText("a/dupe.mbch", SampleClasses.Drone);
        string second = WriteText("b/dupe.mbch", SampleClasses.Knight);
        var vm = TestApp.CreateViewModel();
        vm.Open(first, second);

        // The later-loaded loose copy wins and the first is shadowed.
        var shadowed = vm.Rows.Single(r => r.Entry.IsShadowed);
        await vm.TrySelectRowAsync(shadowed);
        vm.ApplyEditorText(shadowed.Entry.File.CurrentText.Replace("cave_drone", "edited_shadow"));

        Assert.Contains("Warning: shadowed copy", vm.StatusText);
    }
}
