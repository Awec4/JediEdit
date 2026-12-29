using System.IO.Compression;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.Tests;

/// <summary>Archives can store paths with backslashes, which .NET only splits on Windows.</summary>
public sealed class EntryPathTests : TempFolderTests
{
    [Theory]
    [InlineData("maps/one.siege", "one.siege", "one", ".siege")]
    [InlineData("maps\\one.siege", "one.siege", "one", ".siege")]
    [InlineData("a/b\\c.d.txt", "c.d.txt", "c.d", ".txt")]
    [InlineData("v1.2\\readme", "readme", "readme", "")]
    [InlineData("one.siege", "one.siege", "one", ".siege")]
    [InlineData("maps\\", "", "", "")]
    public void Paths_SplitAtBothSlashes(string path, string name, string stem, string extension)
    {
        Assert.Equal(name, EntryPaths.FileName(path));
        Assert.Equal(stem, EntryPaths.Stem(path));
        Assert.Equal(extension, EntryPaths.Extension(path));
    }

    [Theory]
    [InlineData('/')]
    [InlineData('\\')]
    public void ArchivedFiles_AreRecognizedAndLinkedWithEitherSlash(char slash)
    {
        string pk3 = Path.Combine(_dir, "a.pk3");
        using (var zip = ZipFile.Open(pk3, ZipArchiveMode.Create))
        {
            void Add(string path, string text)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path.Replace('/', slash)).Open());
                writer.Write(text);
            }

            Add("maps/one.siege", "Teams\n{\n\tteam1 Rebels\n}\nRebels\n{\n\tUseTeam \"heroes\"\n}\n");
            Add("ext_data/Siege/Teams/heroes.team", "name \"Heroes\"\nClasses\n{\n\tclass1 \"Scout\"\n}\n");
            Add("ext_data/Siege/Classes/scout.scl", "ClassInfo\n{\n\tname \"Scout\"\n}\n");
            Add("ext_data/weapons.dat", "{\n\tweapontype WP_BLASTER\n\tweaponclass weapon_blaster\n}\n");
        }

        var profile = new GameProfile(new ProfileSettings { Kind = GameKind.JA });
        new FileService().LoadPk3(profile, pk3);
        GameFile File(string name) => profile.Files.Single(f => f.FileName == name);

        Assert.Equal(["one"], profile.MapLinks.MapsForTeam("heroes"));
        Assert.Same(File("one.siege"), Assert.Single(profile.MapLinks.SiegeFilesFor(["one"])));
        var scout = File("scout.scl");
        Assert.Equal(["one"], profile.MapLinks.MapsUsingFile(scout, scout.Document));

        var weapons = File("weapons.dat");
        Assert.True(KnownFormats.HasForm(weapons.EntryPath));
        Assert.Equal("weapons", TestApp.Templates().FindForFile(weapons.EntryPath)?.Format);
    }
}
