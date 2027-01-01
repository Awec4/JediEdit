using System.IO;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public sealed class MapBuildTests
{
    [Fact]
    public void RecipeBindsOutputToFrozenInput()
    {
        string tool = Path.GetFullPath("local-tool");
        var recipe = MapBuildRecipe.Create(tool, "src/test.map", [1]);
        Assert.Equal("maps/test.bsp", recipe.Destination);
        recipe.Validate(recipe, "src/test.bsp", [1]);
        Assert.Throws<InvalidDataException>(() => recipe.Validate(recipe, "../test.bsp", [1]));
        Assert.Throws<InvalidDataException>(() => recipe.Validate(recipe, recipe.Output, []));
        var changed = MapBuildRecipe.Create(tool, recipe.Input, [2]);
        Assert.Throws<InvalidDataException>(() => recipe.Validate(changed, recipe.Output, [1]));
        Assert.Throws<InvalidDataException>(() => MapBuildRecipe.Create(tool, "../test.map", [1]));
    }
}
