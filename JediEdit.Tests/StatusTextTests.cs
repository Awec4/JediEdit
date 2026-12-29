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

        // Wait for the change instead of a fixed time: expiry runs on the thread pool, which
        // the other tests can keep busy for longer than any short delay.
        bool shown = false;
        var expired = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(vm.StatusText)) return;
            string text = vm.StatusText;
            if (text == "Saved copy: C:\\out\\x.mbch") shown = true;
            else if (shown) expired.TrySetResult(text);
        };

        vm.ShowTransientStatus("Saved copy: C:\\out\\x.mbch");

        string after = await expired.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.Contains("Profile:", after);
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
