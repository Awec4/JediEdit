using System.Collections.Concurrent;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>Rows appear before their issue checks finish; the result must equal a direct check.</summary>
public sealed class ProfileLoadingTests : IDisposable
{
    private const string BadShader = "gfx/one\n{\n\tqer_editorimage gfx/missing.tga\n}\ngfx/two\n{\n\t{\n\t\tmap gfx/found.tga\n\t}\n}\n";
    private const string BadClass = "classinfo\n{\n  name \"Hero\"\n  maxhealth  100\n  maxhealt 5\n}\n";

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();

    public void Dispose() => _root.Delete(true);

    private string Pack(string name, params (string Path, string Text)[] entries)
    {
        string archive = Path.Combine(_root.FullName, name);
        File.Delete(archive);
        using var zip = ZipFile.Open(archive, ZipArchiveMode.Create);
        foreach (var (path, text) in entries)
        {
            using var stream = zip.CreateEntry(path).Open();
            stream.Write(Encoding.UTF8.GetBytes(text));
        }
        return archive;
    }

    private string MixedPack() => Pack("a.pk3",
        ("shaders/a.shader", BadShader), ("gfx/found.jpg", ""),
        ("ext_data/mb2/character/hero.mbch", BadClass), ("readme.txt", "text"));

    private static MainViewModel NewViewModel(ProfileSettings settings) =>
        new(TestPaths.RepoRoot, new AppSettings { AutoLoadLastProfile = false }, [settings], _ => true,
            (_, _) => Task.FromResult(true), settingsSaver: _ => true);

    private static string Describe(EntryRowViewModel r) => string.Join("|", r.DisplayName, r.DiagnosticsBadge,
        r.IssueSortKey, r.HasMajorIssue, r.MajorIssueTooltip, r.HasInformation, r.DuplicateDisplay,
        r.MaxHealth, r.PowerEstimate, r.GridValues["name"]);

    private static void AssertMatchesDirectCheck(MainViewModel vm, GameProfile profile)
    {
        var templates = new TemplateService(Path.Combine(TestPaths.RepoRoot, "Templates", "formats"),
            new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums")));
        var expected = profile.BuildEntries(templates).Select(e => Describe(EntryRowViewModel.Create(
            e, templates, templates.Enums.ForGame(profile.Kind), vm.Power, profile.Textures, profile.Vehicles)));
        Assert.Equal(expected, vm.Rows.Select(Describe));
    }

    private static GameProfile ActiveProfile(MainViewModel vm) => (GameProfile)typeof(MainViewModel)
        .GetField("_activeProfile", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(vm)!;

    /// <summary>Runs a test on one thread, like the app: background results can only be
    /// applied while the test awaits something.</summary>
    internal static void OnUiThread(Func<Task> test)
    {
        var context = new QueueContext();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            var task = test();
            task.ContinueWith(_ => context.Queue.CompleteAdding(), TaskScheduler.Default);
            foreach (var (callback, state) in context.Queue.GetConsumingEnumerable()) callback(state);
            task.GetAwaiter().GetResult();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private sealed class QueueContext : SynchronizationContext
    {
        public BlockingCollection<(SendOrPostCallback, object?)> Queue { get; } = new();
        public override void Post(SendOrPostCallback d, object? state)
        {
            try
            {
                Queue.Add((d, state));
            }
            catch (InvalidOperationException) when (Queue.IsAddingCompleted)
            {
                // A timer, such as the delayed form loading message, can outlive the test.
            }
        }
    }

    [Fact]
    public void Loading_ShowsRowsAndColumnsFirst_ThenFillsInIssues() => OnUiThread(async () =>
    {
        var settings = new ProfileSettings { Kind = GameKind.MB2, Pk3Paths = [MixedPack()] };
        var vm = NewViewModel(settings);
        await vm.ActivateProfileAsync(settings);

        Assert.False(vm.IsBusy);
        Assert.True(vm.IsCheckingRows);
        Assert.Equal(4, vm.Rows.Count);
        var hero = vm.Rows.Single(r => r.Extension == ".mbch");
        Assert.Equal("100", hero.MaxHealth);
        Assert.Equal(string.Empty, hero.DiagnosticsBadge);
        Assert.Contains("Checking for issues", vm.StatusText);

        await vm.RowChecks;
        Assert.False(vm.IsCheckingRows);
        Assert.DoesNotContain("Checking for issues", vm.StatusText);
        Assert.Contains("!", hero.DiagnosticsBadge);
        Assert.Equal("!", vm.Rows.Single(r => r.DisplayName == "gfx/one").DiagnosticsBadge);
        Assert.Equal(string.Empty, vm.Rows.Single(r => r.DisplayName == "gfx/two").DiagnosticsBadge);
        AssertMatchesDirectCheck(vm, ActiveProfile(vm));
    });

    [Fact]
    public void EditDuringChecks_IsNotOverwrittenByOutdatedResults() => OnUiThread(async () =>
    {
        var settings = new ProfileSettings { Kind = GameKind.MB2, Pk3Paths = [MixedPack()] };
        var vm = NewViewModel(settings);
        await vm.ActivateProfileAsync(settings);
        var hero = vm.Rows.Single(r => r.Extension == ".mbch");
        string shaderBytes = Encoding.UTF8.GetString(vm.Rows[0].Entry.File.ToBytes());
        Assert.True(vm.IsCheckingRows);

        _ = vm.TrySelectRowAsync(hero);
        vm.ApplyEditorText(BadClass.Replace("  maxhealt 5\n", "").Replace("100", "250"));
        Assert.True(vm.IsCheckingRows);
        string edited = Describe(hero);

        await vm.RowChecks;
        Assert.Equal(edited, Describe(hero));
        Assert.Equal("250", hero.MaxHealth);
        Assert.Equal(BadShader, shaderBytes);
        AssertMatchesDirectCheck(vm, ActiveProfile(vm));
    });

    [Fact]
    public void StructuralEditDuringChecks_KeepsCheckingTheOtherRows() => OnUiThread(async () =>
    {
        var settings = new ProfileSettings
        {
            Kind = GameKind.MB2,
            Pk3Paths = [MixedPack(), Pack("b.pk3", ("shaders/b.shader", "gfx/three\n{\n}\n"))]
        };
        var vm = NewViewModel(settings);
        await vm.ActivateProfileAsync(settings);
        _ = vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "gfx/three"));

        // The higher-priority archive now also defines a material of the other file.
        vm.ApplyEditorText("gfx/three\n{\n}\nGFX/two\n{\n}\n");
        Assert.True(vm.IsCheckingRows);
        await vm.RowChecks;
        Assert.True(vm.Rows.Single(r => r.Entry.BlockPath == "gfx/two").IsShadowed);
        AssertMatchesDirectCheck(vm, ActiveProfile(vm));

        // Unrelated rows are reused, but a row whose shadowing changes is checked again.
        vm.RevertAllUnsavedChanges();
        Assert.False(vm.IsCheckingRows);
        AssertMatchesDirectCheck(vm, ActiveProfile(vm));
    });

    [Fact]
    public void IssueFilterChosenDuringChecks_ShowsMatchesWhenDone() => OnUiThread(async () =>
    {
        var settings = new ProfileSettings
        {
            Kind = GameKind.MB2,
            Pk3Paths = [Pack("a.pk3", ("ext_data/mb2/teams/x.mbtc", "name x\nClasses\n{\n  class1 \"\"\n}\n"), ("a.txt", ""))]
        };
        var vm = NewViewModel(settings);
        await vm.ActivateProfileAsync(settings);
        vm.SelectedRowFilter = RowFilter.MajorIssues;
        Assert.Empty(vm.Rows);
        Assert.StartsWith("Checking files", vm.EmptyGridMessage);

        await vm.RowChecks;
        Assert.Equal(".mbtc", Assert.Single(vm.Rows).Extension);
        Assert.True(vm.HasVisibleRows);
    });

    [Fact]
    public void AddingFiles_RechecksRowsThatDependOnAssets() => OnUiThread(async () =>
    {
        var settings = new ProfileSettings { Kind = GameKind.MB2, Pk3Paths = [MixedPack()] };
        var vm = NewViewModel(settings);
        await vm.ActivateProfileAsync(settings);

        // Loading more while checks run must stop them and still finish everything.
        await vm.OpenPathsAsync([Pack("b.pk3", ("gfx/missing.png", ""))], []);
        await vm.RowChecks;
        Assert.Equal(string.Empty, vm.Rows.Single(r => r.DisplayName == "gfx/one").DiagnosticsBadge);
        AssertMatchesDirectCheck(vm, ActiveProfile(vm));
    });

    [Fact]
    public async Task ReloadingSeveralArchives_IndexesTheNewContents()
    {
        string a = Pack("a.pk3", ("shaders/a.shader", "gfx/old\n{\n}\n"), ("m.siege", "t\n{\nUseTeam Old\n}\n"), ("gfx/old.tga", ""));
        string b = Pack("b.pk3", ("shaders/b.shader", "gfx/old2\n{\n}\n"));
        var settings = new ProfileSettings { Kind = GameKind.MB2, Pk3Paths = [a, b] };
        var vm = NewViewModel(settings);
        await vm.ActivateProfileAsync(settings);
        await vm.RowChecks;
        var profile = ActiveProfile(vm);

        Pack("a.pk3", ("shaders/a.shader", "gfx/new\n{\n}\n"), ("m.siege", "t\n{\nUseTeam New\n}\n"), ("gfx/new.tga", ""));
        Pack("b.pk3", ("shaders/b.shader", "gfx/new2\n{\n}\n"));
        string c = Pack("c.pk3", ("shaders/c.shader", "gfx/added\n{\n}\n"));
        string broken = Path.Combine(_root.FullName, "broken.pk3");
        File.WriteAllText(broken, "not a zip");
        await vm.OpenPathsAsync([a, b, broken, c], []);
        await vm.RowChecks;
        Assert.Contains("broken.pk3", vm.StatusText);
        Assert.Equal(["gfx/added", "gfx/new", "gfx/new2"], profile.Shaders.Names.Order());
        Assert.Equal("New", Assert.Single(profile.MapLinks.Links).TeamName);
        Assert.True(profile.Assets.TryGetImageSource("gfx/new", out _));
        Assert.False(profile.Assets.TryGetImageSource("gfx/old", out _));
        Assert.Equal(4, vm.Rows.Count);
        AssertMatchesDirectCheck(vm, profile);
    }

    [Fact]
    public void ApplyingSettings_RecomputesRowsInTheBackground() => OnUiThread(async () =>
    {
        var settings = new ProfileSettings { Kind = GameKind.MB2, Pk3Paths = [MixedPack()] };
        var vm = NewViewModel(settings);
        await vm.ActivateProfileAsync(settings);
        await vm.RowChecks;
        var hero = vm.Rows.Single(r => r.Extension == ".mbch");
        string before = hero.PowerEstimate;

        var updated = new AppSettings { AutoLoadLastProfile = false };
        updated.Power.Components["maxhealth"].Weight = 5;
        await (Task)typeof(MainViewModel).GetMethod("ApplySettingsAsync", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(vm, [updated, settings, null])!;
        Assert.True(vm.IsCheckingRows);
        await vm.RowChecks;
        Assert.Same(hero, vm.Rows.Single(r => r.Extension == ".mbch"));
        Assert.NotEqual(before, hero.PowerEstimate);
        AssertMatchesDirectCheck(vm, ActiveProfile(vm));
    });

    [Fact]
    public async Task ImageChecks_FindLooseImagesAndNoticeNewOnes()
    {
        Directory.CreateDirectory(Path.Combine(_root.FullName, "GFX"));
        File.WriteAllBytes(Path.Combine(_root.FullName, "GFX", "Found.JPG"), []);
        string shader = Path.Combine(_root.FullName, "a.shader");
        File.WriteAllText(shader, BadShader);
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadLooseFiles(profile, [shader]);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        vm.SetActiveProfile(profile);
        Assert.Equal(["!", ""], vm.Rows.Select(r => r.DiagnosticsBadge));

        // Remembered folder listings must not outlive one scan.
        File.WriteAllBytes(Path.Combine(_root.FullName, "GFX", "missing.png"), []);
        await vm.RebuildRowsAsync();
        Assert.Equal(["", ""], vm.Rows.Select(r => r.DiagnosticsBadge));
    }

    [Fact]
    public void MapLinks_IgnoreRepeatsWithDifferentCasing()
    {
        var links = new MapLink();
        var team = new GameFile(Encoding.UTF8.GetBytes("Classes\n{\nclass1 Hero\nclass2 HERO\nclass3 Other\n}\n"),
            "x.team", null, null, 0);
        links.AddFromTeamDocument(team, team.Document);
        links.AddFromTeamDocument(team, team.Document);
        Assert.Equal(["Hero", "Other"], links.TeamClasses.Select(l => l.ClassName));

        var siege = new GameFile(Encoding.UTF8.GetBytes("a\n{\nUseTeam X\n}\nb\n{\nuseteam x\n}\n"), "m.siege", null, null, 0);
        links.AddFromSiegeDocument(siege, siege.Document);
        Assert.Equal("X", Assert.Single(links.Links).TeamName);
        Assert.Equal(["m"], links.MapsForClass("hero"));
    }
}
