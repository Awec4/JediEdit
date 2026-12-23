using System.IO.Compression;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class SourceRefreshTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
    private readonly FileService _files = new();
    private readonly GameProfile _profile = new(new ProfileSettings());

    public void Dispose() => _root.Delete(true);

    private string WritePack(params (string Name, string Text)[] entries)
    {
        string path = Path.Combine(_root.FullName, "assets.pk3");
        using var stream = File.Create(path);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (var (name, text) in entries)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write(text);
        }
        return path;
    }

    [Fact]
    public void ReloadArchive_ReplacesEntriesAndDerivedIndexes()
    {
        string path = WritePack(("hero.txt", "old"), ("gone.txt", "removed"), ("textures/old.tga", ""),
            ("map.siege", "@T\n{\n UseTeam old\n}\n"), ("shaders/a.shader", "oldmat\n{\n}\n"));
        _files.LoadPk3(_profile, path);
        Assert.NotNull(_profile.Shaders.Resolve("oldmat"));
        Assert.True(_profile.Assets.TryGetImageSource("textures/old", out _));
        Assert.Single(_profile.MapLinks.Links);

        WritePack(("hero.txt", "new"), ("new.txt", "added"), ("textures/new.tga", ""),
            ("map.siege", "@T\n{\n UseTeam new\n}\n"), ("shaders/a.shader", "newmat\n{\n}\n"));
        _files.LoadPk3(_profile, Path.Combine(_root.FullName, ".", "assets.pk3"));
        Assert.Equal(4, _profile.Files.Count);
        Assert.All(_profile.BuildEntries(), e => Assert.Equal(1, e.DuplicateCount));
        Assert.Equal("new", _profile.Files.Single(f => f.FileName == "hero.txt").CurrentText);
        Assert.DoesNotContain(_profile.Files, f => f.FileName == "gone.txt");
        Assert.Null(_profile.Shaders.Resolve("oldmat"));
        Assert.NotNull(_profile.Shaders.Resolve("newmat"));
        Assert.False(_profile.Assets.TryGetImageSource("textures/old", out _));
        Assert.True(_profile.Assets.TryGetImageSource("textures/new", out _));
        Assert.Equal("new", Assert.Single(_profile.MapLinks.Links).TeamName);
    }

    [Fact]
    public async Task ProfileAndFolderRefresh_PreserveLoosePriorityAndUnrelatedEdits()
    {
        string first = Path.Combine(_root.FullName, "hero.txt");
        string second = Path.Combine(_root.CreateSubdirectory("other").FullName, "hero.txt");
        string alias = Path.Combine(_root.FullName, ".", "hero.txt");
        File.WriteAllText(first, "original");
        File.WriteAllText(second, "winner");
        string pk3 = WritePack(("another.txt", "archive"));
        var settings = new ProfileSettings
        {
            LoosePaths = [first, second, alias],
            Pk3Paths = [pk3, Path.Combine(_root.FullName, ".", "assets.pk3")]
        };
        var vm = new MainViewModel(TestPaths.RepoRoot, new AppSettings { AutoLoadLastProfile = false },
            [settings], _ => true, (_, _) => throw new Exception("Unexpected prompt"), settingsSaver: _ => true);
        await vm.ActivateProfileAsync(settings);
        var winner = vm.Rows.Single(r => r.Entry.IsDuplicateWinner).Entry.File;
        winner.MarkEdited();

        File.WriteAllText(first, "updated");
        await vm.OpenPathsAsync([], FileService.EnumerateLooseTextFiles(_root.FullName).Append(alias));
        Assert.Equal(3, vm.Rows.Count);
        Assert.Single(settings.Pk3Paths);
        Assert.Equal(new[] { first, second }, settings.LoosePaths);
        Assert.Same(winner, vm.Rows.Single(r => r.Entry.IsDuplicateWinner).Entry.File);
        Assert.True(winner.HasPendingEdits);
        Assert.Equal("updated", vm.Rows.Single(r => r.Entry.IsShadowed).Entry.File.CurrentText);
    }

    [Fact]
    public async Task Reload_ChecksPendingEditorAndArchiveSiblingsBeforeChangingAnything()
    {
        string path = WritePack(("first.txt", "original"), ("other.txt", "sibling"));
        string loose = Path.Combine(_root.FullName, "loose.txt");
        File.WriteAllText(loose, "loose");
        bool accept = false;
        var prompts = new List<string>();
        var vm = new MainViewModel(TestPaths.RepoRoot, new AppSettings { AutoLoadLastProfile = false },
            [_profile.Settings], _ => true, (_, message) =>
            {
                prompts.Add(message);
                return Task.FromResult(accept);
            });
        vm.SetActiveProfile(_profile);
        await vm.OpenPathsAsync([path, path], [loose]);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "first.txt"));
        vm.Editor.Text = "pending";
        _profile.Files.Single(f => f.FileName == "other.txt").MarkEdited();
        _profile.Files.Single(f => f.LoosePath == loose).MarkEdited();
        WritePack(("first.txt", "updated"));

        await vm.OpenPathsAsync([path], []);
        string prompt = Assert.Single(prompts);
        Assert.Contains("first.txt", prompt);
        Assert.Contains("other.txt", prompt);
        Assert.DoesNotContain("loose.txt", prompt);
        Assert.Equal("pending", vm.SelectedRow!.Entry.File.CurrentText);
        Assert.Equal(3, _profile.Files.Count);

        accept = true;
        await vm.OpenPathsAsync([path], []);
        Assert.Equal(2, prompts.Count);
        Assert.Equal("updated", vm.Editor.Text);
        Assert.Same(vm.SelectedRow!.Entry.File, _profile.Files.Single(f => f.SourcePk3Path != null));
        Assert.Equal("updated", _profile.Files.Single(f => f.SourcePk3Path != null).CurrentText);
        Assert.True(_profile.Files.Single(f => f.LoosePath == loose).HasPendingEdits);
        Assert.Single(_profile.Settings.Pk3Paths);

        await vm.ActivateProfileAsync(_profile.Settings);
        Assert.Contains("loose.txt", prompts.Last());
        Assert.False(vm.HasUnsavedChanges);
    }

    [Fact]
    public void FailedArchiveRefresh_KeepsLoadedFilesAndAssets()
    {
        string path = WritePack(("hero.txt", "original"), ("textures/keep.tga", ""));
        var original = Assert.Single(_files.LoadPk3(_profile, path).TextFiles);
        original.MarkEdited();
        WritePack(("partial.txt", "unwanted"), ("too-big.txt", new string('a', FileService.MaxTextEntryBytes + 1)));
        Assert.Throws<InvalidDataException>(() => _files.LoadPk3(_profile, path));
        Assert.Same(original, Assert.Single(_profile.Files));
        Assert.True(original.HasPendingEdits);
        Assert.True(_profile.Assets.TryGetImageSource("textures/keep", out _));
    }
}
