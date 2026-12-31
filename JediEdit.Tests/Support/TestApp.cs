using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>Builds app objects that use the repository's templates and never read or write
/// the settings and profiles of the person running the tests.</summary>
public static class TestApp
{
    public static EnumDataService Enums() => new(Path.Combine(TestPaths.RepoRoot, "Templates", "enums"));

    public static TemplateService Templates(EnumDataService? enums = null) =>
        new(Path.Combine(TestPaths.RepoRoot, "Templates", "formats"), enums ?? Enums());

    public static MainViewModel CreateViewModel(
        AppSettings? settings = null,
        IReadOnlyList<ProfileSettings>? profiles = null,
        Func<IReadOnlyList<ProfileSettings>, bool>? profileSaver = null,
        Func<string, string, Task<bool>>? confirm = null,
        TimeSpan? transientStatusLifetime = null,
        Func<AppSettings, bool>? settingsSaver = null,
        Func<string, string, Task>? notify = null,
        Func<string, string, bool, Task<string?>>? pickSaveTarget = null,
        Func<string, string, Task<CloseChoice>>? confirmClose = null,
        PresetStore? presets = null,
        Func<AppSettings, string?>? applyAppearance = null) =>
        new(TestPaths.RepoRoot, settings ?? new AppSettings(), profiles ?? [], profileSaver ?? (_ => true),
            confirm, transientStatusLifetime, settingsSaver ?? (_ => true), notify, pickSaveTarget, confirmClose,
            presets ?? new PresetStore(null), applyAppearance);

    public static GameProfile LoadLoose(params string[] paths)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, paths);
        return profile;
    }

    /// <summary>Makes a new profile with <paramref name="paths"/> active and shows its rows.</summary>
    public static GameProfile Open(this MainViewModel vm, params string[] paths)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, paths);
        vm.RebuildRows();
        return profile;
    }

    public static EntryFormViewModel CreateForm(GameProfile profile, GameFile file, FaBlockToken? targetBlock = null)
    {
        var templates = Templates();
        return new EntryFormViewModel(file, templates.FindForFile(file.EntryPath)!, templates.Enums,
            profile.Assets, () => { }, null, profile, null, targetBlock);
    }

    /// <summary>Opens the Preview tab for the selected row, after writing the form as leaving a field does.</summary>
    public static PreviewContent? OpenPreview(this MainViewModel vm)
    {
        vm.Form?.Commit();
        vm.SelectionPreview.TabActive = false;
        vm.SelectionPreview.TabActive = true;
        return vm.SelectionPreview.Content;
    }

    public static FieldViewModel Field(this EntryFormViewModel form, string key) =>
        form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == key);
}
