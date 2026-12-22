using System.IO;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

/// <summary>Regression coverage for UI state that drives the XAML views.</summary>
public class UiStateTests
{
    private static string CorpusFile(string name) =>
        Path.Combine(TestPaths.ExampleFiles, "ext_data", "MB2", "character", name);

    [Fact]
    public void ProfileDialog_Validation_IsHiddenUntilTouchedOrSubmitted()
    {
        var vm = new ProfileDialogViewModel(null);

        Assert.False(vm.ShowValidationError);
        Assert.Equal(string.Empty, vm.VisibleValidationError);

        vm.MarkValidationAttempted();
        Assert.True(vm.ShowValidationError);
        Assert.NotEmpty(vm.VisibleValidationError);

        vm.Name = "My profile";
        Assert.False(vm.ShowValidationError);
        Assert.Equal(string.Empty, vm.VisibleValidationError);
    }

    [Fact]
    public void SettingsProfiles_ShowFallbackWhenNoGameFolder()
    {
        var empty = new ProfileSettings { Name = "Empty" };
        var full = new ProfileSettings { Name = "Full", GameDirectory = @"C:\games\mb2", Kind = GameKind.MB2 };
        var vm = new SettingsDialogViewModel(new AppSettings(), new[] { empty, full }, activeProfile: full);

        Assert.Equal("No game folder", vm.Profiles[0].GameDirectoryDisplay);
        Assert.Equal(@"C:\games\mb2", vm.Profiles[1].GameDirectoryDisplay);
    }

    [CorpusFact]
    public void EntryForm_SelectedTab_StartsOnFirstTabAndCanChange()
    {
        var enums = new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums"));
        var templates = new TemplateService(Path.Combine(TestPaths.RepoRoot, "Templates", "formats"), enums);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [CorpusFile("a3a_alien.mbch")]);
        var file = profile.Files.Single();

        var form = new EntryFormViewModel(
            file, templates.FindForExtension(".mbch")!, enums, profile.Assets, () => { });

        Assert.NotNull(form.SelectedTab);
        Assert.Same(form.AllTabs[0], form.SelectedTab);

        var last = form.AllTabs[^1];
        form.SelectedTab = last;
        Assert.Same(last, form.SelectedTab);
    }

    [CorpusFact]
    public void MainViewModel_EmptyStateAndStatus_HaveHelpfulText()
    {
        var vm = new MainViewModel(TestPaths.RepoRoot, new AppSettings(), []);

        Assert.False(vm.HasVisibleRows);
        Assert.Contains("No profile loaded", vm.EmptyGridMessage);
        Assert.True(vm.ShowEditorEmptyHint);
        Assert.Contains("Create a profile", vm.EditorEmptyHint);

        var profile = new GameProfile(new ProfileSettings { Name = "Movie Battles II", Kind = GameKind.MB2 });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [CorpusFile("a3a_alien.mbch")]);
        vm.RebuildRows();

        Assert.True(vm.HasVisibleRows);
        Assert.Contains("Profile: Movie Battles II |", vm.StatusText);
        Assert.DoesNotContain("Movie Battles II (Movie Battles II)", vm.StatusText);
        Assert.True(vm.ShowEditorEmptyHint);
        Assert.Contains("Select an entry", vm.EditorEmptyHint);

        vm.FilterText = "no-such-entry";
        Assert.False(vm.HasVisibleRows);
        Assert.Contains("No entries match", vm.EmptyGridMessage);
    }

    [Fact]
    public async Task MainViewModel_RawEditor_HidesNoStructuredFormNotice()
    {
        string path = Path.Combine(Path.GetTempPath(), $"jediedit-{System.Guid.NewGuid():N}.txt");
        File.WriteAllText(path, "hello");
        try
        {
            var vm = new MainViewModel(TestPaths.RepoRoot, new AppSettings(), []);
            var profile = new GameProfile(new ProfileSettings { Name = "t" });
            new FileService().LoadLooseFiles(profile, [path]);
            vm.SetActiveProfile(profile);
            vm.RebuildRows();

            await vm.TrySelectRowAsync(vm.Rows.Single());

            Assert.Contains("No structured form", vm.EditorEmptyHint);
            Assert.True(vm.ShowEditorEmptyHint);
            Assert.Equal(string.Empty, vm.RawEditorEmptyHint);
            Assert.False(vm.ShowRawEditorEmptyHint);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
