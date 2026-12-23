using System.IO.Compression;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;

namespace JediEdit.Tests;

public sealed class AssetResolverTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
    private readonly GameProfile _profile = new(new ProfileSettings());
    private readonly FileService _files = new();

    public void Dispose() => _root.Delete(true);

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
        string file = Path.Combine(_root.FullName, name);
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
        Pack("zz.pk3", "hero.glm", 7);
        Check(5);
    }

    [Fact]
    public void ExplicitLooseOrderSurvivesAnotherFileFromEarlierDirectory()
    {
        string first = Loose("first", 1);
        string second = Loose("second", 2);
        _files.LoadLooseFiles(_profile, [Path.Combine(first, "Hero.GLM"),
            Path.Combine(second, "Hero.GLM"), Path.Combine(first, "hero.txt")]);
        Assert.Equal(new byte[] { 2 }, new AssetResolver(_profile).ReadBytes("hero.glm"));
    }

    [Fact]
    public void ArchiveKeepsExactEntryNameAndReleasesHandles()
    {
        const string name = @"Models\Players\Hero\Model.GLM";
        string file = Pack("a.pk3", name, 17);
        var resolver = new AssetResolver(_profile);
        const string key = "models/players/hero/model.glm";
        Assert.Equal(name, resolver.Resolve(key)?.EntryName);
        Assert.Throws<InvalidDataException>(() => resolver.ReadBytes(key, 2));
        Assert.Equal(new byte[] { 17, 0, 255 }, resolver.ReadBytes(key, 3));
        using (var stream = File.Open(file, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            archive.CreateEntry("different.glm");
        }
        Assert.Throws<FileNotFoundException>(() => resolver.ReadBytes(key));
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
        Assert.Throws<InvalidDataException>(() => resolver.ReadBytes("hero.gla", 1));
        Assert.Equal(new byte[] { 0, 255 }, resolver.ReadBytes("Models/Hero.gla", 2));
        Assert.Empty(_profile.Files);
        File.Delete(path);
        Assert.Null(resolver.Resolve("hero.gla"));
        Assert.Throws<FileNotFoundException>(() => resolver.ReadBytes("hero.gla"));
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
        Assert.Throws<ArgumentException>(() => new AssetResolver(_profile).ReadBytes(path));
    }
}
