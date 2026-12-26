using System.IO.Compression;
using JediEdit.Models.Game;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public class AssetIndexTests
{
    [Fact]
    public void PlayerModel_RequiresModelDirectorySegment()
    {
        var index = new AssetIndex();

        index.AddFromArchiveEntry("models/players/foo.glm");
        Assert.Empty(index.GetNames(AssetKind.PlayerModel));
        Assert.Contains("models/players/foo.glm", index.GetNames(AssetKind.Model));

        index.AddFromArchiveEntry("models/players/kyle/model.glm");
        Assert.Contains("kyle", index.GetNames(AssetKind.PlayerModel));
        Assert.DoesNotContain("model.glm", index.GetNames(AssetKind.PlayerModel));
    }

    [Fact]
    public void EffectsAndModels_KeepThePathTheGameNeeds()
    {
        var index = new AssetIndex();
        index.AddFromArchiveEntry("Effects/Blaster/Shot.efx");
        index.AddFromArchiveEntry("docs/readme.efx");
        index.AddFromArchiveEntry("models/weapons2/x/x_w.glm");

        Assert.Equal(["blaster/shot"], index.GetNames(AssetKind.Effect));
        Assert.Equal(["models/weapons2/x/x_w.glm"], index.GetNames(AssetKind.Model));
    }

    [Fact]
    public void ArchivedVehiclesNpcsAndWeapons_AreListedByBlockName()
    {
        string path = Path.Combine(Path.GetTempPath(), $"jediedit-{Guid.NewGuid():N}.pk3");
        try
        {
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                foreach (string ext in new[] { "veh", "npc", "vwp" })
                {
                    using var writer = new StreamWriter(zip.CreateEntry($"ext_data/pack.{ext}").Open());
                    writer.Write($"first_{ext}\n{{\n}}\nsecond_{ext}\n{{\n}}\n");
                }
            }

            var profile = new GameProfile(new ProfileSettings());
            new FileService().LoadPk3(profile, path);

            Assert.Equal(["first_veh", "second_veh"], profile.Assets.GetNames(AssetKind.Vehicle));
            Assert.Equal(["first_npc", "second_npc"], profile.Assets.GetNames(AssetKind.Npc));
            Assert.Equal(["first_vwp", "second_vwp"], profile.Assets.GetNames(AssetKind.VehicleWeapon));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void NameLists_AreSharedUntilTheirAssetsChange()
    {
        var index = new AssetIndex();
        index.Add(AssetKind.Image, "gfx/b.tga");
        var images = index.GetNames(AssetKind.Image);
        var shaders = index.GetShaderNames();
        index.Add(AssetKind.Sound, "sound/a.wav");
        Assert.Same(images, index.GetNames(AssetKind.Image));
        Assert.Same(shaders, index.GetShaderNames());

        index.Add(AssetKind.Image, "gfx/a.tga");
        Assert.Equal(["gfx/b.tga"], images);
        Assert.Equal(["gfx/a.tga", "gfx/b.tga"], index.GetShaderNames());
    }
}
