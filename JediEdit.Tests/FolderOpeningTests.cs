using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using JediEdit.Views;

namespace JediEdit.Tests;

public sealed class FolderOpeningTests : TempFolderTests
{
    [Fact]
    public void UnreadableFolderDoesNotHideSiblingsOrMaps()
    {
        _root.CreateSubdirectory("blocked");
        string map = WriteText(Path.Combine("deep", "maps", "arena.bsp"), "");
        string top = WriteText("top.txt", "hello");
        WriteText("other/unrecognized.xyz", "");
        var scan = FolderScan.Read(_dir, TestContext.Current.CancellationToken, directory =>
            directory.Name == "blocked" ? throw new UnauthorizedAccessException() : directory.EnumerateFileSystemInfos());
        Assert.Equal(1, scan.Skipped);
        Assert.Equal(new[] { map, top }, scan.All);
        Assert.Equal(top, Assert.Single(scan.TopLevel));
    }

    [Fact]
    public void DirectoryLinkBackToRootIsSkipped()
    {
        string top = WriteText("top.txt", "");
        string link = Path.Combine(_root.CreateSubdirectory("child").FullName, "loop");
        if (OperatingSystem.IsWindows())
        {
            // Junctions exercise the same reparse-point check without symlink privileges.
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "cmd.exe", Arguments = "/d /c mklink /J loop ..",
                WorkingDirectory = Path.GetDirectoryName(link)!, CreateNoWindow = true, UseShellExecute = false
            })!;
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
        }
        else Directory.CreateSymbolicLink(link, _dir);
        try
        {
            var scan = FolderScan.Read(_dir, TestContext.Current.CancellationToken);
            Assert.Equal(top, Assert.Single(scan.All));
            Assert.Equal(1, scan.Skipped);
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    [Fact]
    public async Task OnlyRecognizedNestedFilesPromptAndScopeCanBeCanceled()
    {
        var profile = new GameProfile(new ProfileSettings());
        var vm = TestApp.CreateViewModel(new AppSettings { AutoLoadLastProfile = false },
            [profile.Settings], _ => true);
        vm.SetActiveProfile(profile);
        WriteText("child/ignore.xyz", "");
        await vm.OpenFolderAsync(_dir, _ => throw new Exception("Unexpected scope prompt"));
        Assert.Contains("No text or map files", vm.StatusText);
        string top = WriteText("top.txt", "hello");
        await vm.OpenFolderAsync(_dir, _ => throw new Exception("Unexpected scope prompt"));
        WriteText("child/deeper/new.txt", "more");
        File.WriteAllText(top, "updated");
        await vm.OpenFolderAsync(_dir, scan =>
        {
            Assert.Single(scan.TopLevel);
            Assert.Equal(1, scan.NestedCount);
            return Task.FromResult<bool?>(null);
        });
        Assert.Equal("hello", Assert.Single(profile.Files).CurrentText);
        await vm.OpenFolderAsync(_dir, _ => Task.FromResult<bool?>(false));
        Assert.Equal("updated", Assert.Single(profile.Files).CurrentText);
        Assert.Equal(top, Assert.Single(profile.Settings.LoosePaths));
    }

    [Fact]
    public async Task LaterFullPathWinsAndReloadRequiresDiscard()
    {
        string last = WriteText(Path.Combine("z", "hero.txt"), "winner");
        string first = WriteText(Path.Combine("a", "hero.txt"), "shadowed");
        var profile = new GameProfile(new ProfileSettings());
        bool discard = false;
        int prompts = 0;
        var vm = TestApp.CreateViewModel(new AppSettings { AutoLoadLastProfile = false },
            [profile.Settings], _ => true, (_, _) => { prompts++; return Task.FromResult(discard); });
        vm.SetActiveProfile(profile);
        Task Open() => vm.OpenFolderAsync(_dir, _ => Task.FromResult<bool?>(true));
        GameFile Winner() => vm.Rows.Single(row => row.Entry.IsDuplicateWinner).Entry.File;
        await Open();
        var winner = Winner();
        Assert.Equal(last, winner.LoosePath);
        Assert.Equal(first, vm.Rows.Single(row => row.Entry.IsShadowed).Entry.File.LoosePath);
        winner.MarkEdited();
        File.WriteAllText(last, "changed");
        await Open();
        Assert.Same(winner, Winner());
        Assert.True(winner.HasPendingEdits);
        discard = true;
        await Open();
        Assert.Equal(2, prompts);
        Assert.Equal(last, Winner().LoosePath);
        Assert.Equal("changed", Winner().CurrentText);
        Assert.Equal(new[] { first, last }, profile.Settings.LoosePaths);
    }

    [Fact]
    public void CancelAfterReadingAssetsAndTextDoesNotInstallEither()
    {
        var profile = new GameProfile(new ProfileSettings());
        string image = WriteText("hero.png", "");
        string text = WriteText("hero.txt", "new");
        using var source = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() =>
        {
            var batch = FileService.ReadLooseFiles([image, text], [], [], cancellation: source.Token,
                report: count => { if (count == 2) source.Cancel(); });
            batch.Install(profile);
        });
        Assert.Empty(profile.Files);
        Assert.Empty(profile.Assets.LooseRoots());
    }
}

public sealed partial class KeyboardAccessTests
{
    [Fact]
    public Task FolderOpeningCancelButtonStopsBeforeInstall() => Run(async () =>
    {
        var (vm, window) = Open();
        try
        {
            WriteText("one.txt", "hello");
            var stages = new List<string>();
            vm.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName != nameof(vm.CanCancelOpen) || !vm.CanCancelOpen) return;
                stages.Add(vm.OpenProgressText);
                if (vm.OpenProgressText != "Opening files: 0 of 1") return;
                Dispatcher.UIThread.RunJobs();
                var button = Find<Button>(window, b => b.Command == vm.CancelOpenCommand);
                Assert.True(button.IsEffectivelyEnabled && button.IsVisible);
                button.Focus();
                Press(window, PhysicalKey.Enter);
            };
            await vm.OpenFolderAsync(_dir, _ => throw new Exception("Unexpected scope prompt"));
            Assert.Equal(new[] { "Scanning folders…", "Opening files: 0 of 1" }, stages);
            Assert.Empty(vm.Rows);
            Assert.False(vm.IsBusy);
            Assert.False(vm.CanCancelOpen);
            Assert.Contains("canceled", vm.StatusText);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task FolderOpeningScopeSupportsEnterEscapeAndInclude() => Run(async () =>
    {
        var owner = new Window();
        owner.Show();
        try
        {
            async Task<bool?> Choose(PhysicalKey key, bool include = false)
            {
                var dialog = new FolderScopeDialog(new FolderScan(["one"], ["one", "two"], 1));
                var result = dialog.ShowDialog<bool?>(owner);
                Dispatcher.UIThread.RunJobs();
                if (include) Find<Button>(dialog, b => b.Content as string == "Include subfolders").Focus();
                dialog.KeyPressQwerty(key, RawInputModifiers.None);
                if (dialog.IsVisible) dialog.KeyReleaseQwerty(key, RawInputModifiers.None);
                return await result.WaitAsync(TimeSpan.FromSeconds(3));
            }
            Assert.False(await Choose(PhysicalKey.Enter));
            Assert.True(await Choose(PhysicalKey.Space, true));
            Assert.Null(await Choose(PhysicalKey.Escape));
        }
        finally
        {
            owner.Close();
        }
    });
}
