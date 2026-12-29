using System.IO.Compression;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;

namespace JediEdit.Tests;

public sealed class AssetResolverTests : TempFolderTests
{
    private readonly GameProfile _profile = new(new ProfileSettings());
    private readonly FileService _files = new();


    private string Loose(string folder, byte value)
    {
        string dir = Directory.CreateDirectory(Path.Combine(_root.FullName, folder)).FullName;
        File.WriteAllBytes(Path.Combine(dir, "Hero.GLM"), [value]);
        string text = Path.Combine(dir, "hero.txt");
        File.WriteAllText(text, "test");
        _files.LoadLooseFiles(_profile, [text]);
        return dir;
    }

    private string Pack(string name, string path, byte value)
    {
        string file = Path.GetFullPath(Path.Combine(_root.FullName, name));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using (var archive = ZipFile.Open(file, ZipArchiveMode.Create))
        {
            using (var stream = archive.CreateEntry(path).Open())
            {
                stream.Write([value, 0, 255]);
            }
            archive.CreateEntry("hero.txt");
        }

        _files.LoadPk3(_profile, file);
        return file;
    }

    [Fact]
    public void WinnersMatchTextEntriesRegardlessOfArchiveLoadOrder()
    {
        var resolver = new AssetResolver(_profile);
        void Check(byte expected)
        {
            var winner = _profile.BuildEntries().Single(e => e.IsDuplicateWinner).File;
            var source = Assert.IsType<AssetSource>(resolver.Resolve("hero.glm"));
            Assert.Equal(winner.SourcePk3Path, source.ArchivePath);
            Assert.Equal(Path.GetDirectoryName(winner.LoosePath), Path.GetDirectoryName(source.LoosePath));
            Assert.Equal(expected, resolver.ReadBytes("HERO.GLM")[0]);
        }

        Loose("z", 1);
        Loose("a", 2);
        Check(2);
        Pack("z.pk3", "Hero.Glm", 3);
        Pack("a.pk3", "hero.glm", 4);
        Check(3);
        Pack("dl_a.pk3", "hero.glm", 5);
        Loose("later", 6);
        Check(3);
        Pack("zz.pk3", "hero.glm", 7);
        Pack("base/zzz.pk3", "hero.glm", 8);
        Check(7);
    }

    [Theory]
    [InlineData("base/zz_x.pk3", "MBII", true)]
    [InlineData("base/zz_x.pk3", "base", false)]
    [InlineData("MBII/a.pk3", "MBII", false)]
    [InlineData("MBII/dl_a.pk3", "base", true)]
    public void LooseAssetsAndClassIconsFollowTheSearchPath(string pk3, string gameFolder, bool looseWins)
    {
        const string image = "gfx/hero.png";
        string folder = Path.Combine(_root.FullName, gameFolder);
        string loose = Path.Combine(folder, "gfx", "hero.png");
        Directory.CreateDirectory(Path.GetDirectoryName(loose)!);
        File.WriteAllBytes(loose, [1]);
        _profile.Settings.GameDirectory = folder;
        Pack(pk3, image, 2);
        _profile.AddFile(new GameFile("ClassInfo\n{\nuishader \"gfx/hero\"\n}\n"u8.ToArray(),
            "ext_data/mb2/character/hero.mbch", "a.pk3", null, 0));

        Assert.Equal(looseWins ? 1 : 2, new AssetResolver(_profile).ReadBytes(image, cancellation: TestContext.Current.CancellationToken)[0]);
        var icon = new ClassIconResolver(_profile).Resolve("hero");
        Assert.Equal(looseWins ? loose : image, icon.ResolvedPath);
    }

    private string LooseImage(string path, byte value, bool load = true)
    {
        string file = Path.GetFullPath(Path.Combine(_root.FullName, path));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, [value]);
        if (load) _files.LoadLooseFiles(_profile, [file]);
        return file;
    }

    /// <summary>The model preview and the class icon must agree.</summary>
    private void CheckImage(string expected)
    {
        if (_profile.Files.All(f => f.Extension != ".mbch"))
        {
            _profile.AddFile(new GameFile("ClassInfo\n{\nuishader \"gfx/hero\"\n}\n"u8.ToArray(),
                "ext_data/mb2/character/hero.mbch", "a.pk3", null, 0));
        }

        var source = new AssetResolver(_profile).Resolve("gfx/hero.png");
        Assert.Equal(expected, source?.LoosePath ?? source?.ArchivePath);
        string? icon = new ClassIconResolver(_profile).Resolve("hero").ResolvedPath;
        Assert.Equal(source?.LoosePath ?? source?.EntryName, icon);
    }

    [Fact]
    public void OpenedLooseImageIsFoundByItsGamePathWithoutAGameFolder()
    {
        string mod = LooseImage("MBII/gfx/hero.png", 1);
        CheckImage(mod);
        Pack("base/zz_x.pk3", "gfx/hero.png", 2);
        CheckImage(mod);
        CheckImage(Pack("MBII/a.pk3", "gfx/hero.png", 3));
    }

    [Fact]
    public void OpenedLooseFileMakesTheRestOfItsGameFolderAvailable()
    {
        LooseImage("MBII/models/players/hero/skin.png", 1);
        CheckImage(LooseImage("MBII/gfx/hero.png", 2, load: false));
    }

    [Fact]
    public void LooseImagesRankByFolderThenLoadOrder()
    {
        _profile.Settings.GameDirectory = Path.Combine(_root.FullName, "MBII");
        LooseImage("MBII/gfx/hero.png", 1, load: false);
        string first = LooseImage("first/gfx/hero.png", 2);
        string second = LooseImage("second/gfx/hero.png", 3);
        LooseImage("base/gfx/hero.png", 4);
        LooseImage("first/gfx/other.png", 5);
        CheckImage(second);
        Pack("MBII/dl_a.pk3", "gfx/hero.png", 6);
        CheckImage(second);
        File.Delete(second);
        CheckImage(first);
    }

    [Fact]
    public void LooseFilesWithTheSameNameRankByFolderBeforeLoadOrder()
    {
        string mod = LooseImage("MBII/gfx/hero.png", 1);
        LooseImage("elsewhere/hero.png", 2);
        Assert.Equal(mod, new AssetResolver(_profile).Resolve("hero.png")?.LoosePath);
    }

    [Fact]
    public void DeletedLooseWinnerFallsBackToThePk3()
    {
        string mod = LooseImage("MBII/gfx/hero.png", 1);
        string pk3 = Pack("base/a.pk3", "gfx/hero.png", 2);
        CheckImage(mod);
        File.Delete(mod);
        CheckImage(pk3);
    }

    [Fact]
    public void ExplicitLooseOrderSurvivesAnotherFileFromEarlierDirectory()
    {
        string first = Loose("first", 1);
        string second = Loose("second", 2);
        _files.LoadLooseFiles(_profile, [Path.Combine(first, "Hero.GLM"),
            Path.Combine(second, "Hero.GLM"), Path.Combine(first, "hero.txt")]);
        Assert.Equal(new byte[] { 2 }, new AssetResolver(_profile).ReadBytes("hero.glm", cancellation: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ArchiveKeepsExactEntryNameAndReleasesHandles()
    {
        const string name = @"Models\Players\Hero\Model.GLM";
        string file = Pack("a.pk3", name, 17);
        var resolver = new AssetResolver(_profile);
        const string key = "models/players/hero/model.glm";
        Assert.Equal(name, resolver.Resolve(key)?.EntryName);
        Assert.Throws<InvalidDataException>(() => resolver.ReadBytes(key, 2, TestContext.Current.CancellationToken));
        Assert.Equal(new byte[] { 17, 0, 255 }, resolver.ReadBytes(key, 3, TestContext.Current.CancellationToken));
        using (var stream = File.Open(file, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            archive.CreateEntry("different.glm");
        }
        Assert.Throws<FileNotFoundException>(() => resolver.ReadBytes(key, cancellation: TestContext.Current.CancellationToken));
        using var exclusive = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None);
    }

    [Fact]
    public void LooseReadsAreLazyBoundedAndDoNotCreateEditorRows()
    {
        string models = Directory.CreateDirectory(Path.Combine(_root.FullName, "Models")).FullName;
        string path = Path.Combine(models, "Hero.GLA");
        File.WriteAllBytes(path, [1]);
        var resolver = new AssetResolver(_profile);
        _profile.Settings.GameDirectory = _root.FullName;
        Assert.Equal(path, resolver.Resolve(@"models\hero.gla")?.LoosePath);
        Assert.Empty(_files.LoadLooseFiles(_profile, [path]));
        File.WriteAllBytes(path, [0, 255]);
        Assert.Throws<InvalidDataException>(() => resolver.ReadBytes("hero.gla", 1, TestContext.Current.CancellationToken));
        Assert.Equal(new byte[] { 0, 255 }, resolver.ReadBytes("Models/Hero.gla", 2, TestContext.Current.CancellationToken));
        Assert.Empty(_profile.Files);
        File.Delete(path);
        Assert.Null(resolver.Resolve("hero.gla"));
        Assert.Throws<FileNotFoundException>(() => resolver.ReadBytes("hero.gla", cancellation: TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("")]
    [InlineData("/models/file")]
    [InlineData(@"C:\file")]
    [InlineData(@"\\server\file")]
    [InlineData(@"models\..\file")]
    [InlineData("models/./file")]
    [InlineData("models//file")]
    [InlineData(".. /file")]
    [InlineData("file:stream")]
    public void RejectsUnsafePaths(string path)
    {
        Assert.Throws<ArgumentException>(() => new AssetResolver(_profile).ReadBytes(path, cancellation: TestContext.Current.CancellationToken));
    }
}
