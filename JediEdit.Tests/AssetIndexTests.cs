using JediEdit.Models.Game;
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
        Assert.Contains("foo", index.GetNames(AssetKind.Model));

        index.AddFromArchiveEntry("models/players/kyle/model.glm");
        Assert.Contains("kyle", index.GetNames(AssetKind.PlayerModel));
        Assert.DoesNotContain("model.glm", index.GetNames(AssetKind.PlayerModel));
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
