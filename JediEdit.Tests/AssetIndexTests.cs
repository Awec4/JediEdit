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
}
