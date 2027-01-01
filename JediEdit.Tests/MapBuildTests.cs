using System.IO;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public sealed class MapBuildTests : TempFolderTests
{
    [Fact]
    public void AdditionalInputsSurviveSettingsAndInvalidateTheSnapshot()
    {
        var token = TestContext.Current.CancellationToken;
        string tool = Path.GetFullPath("tool");
        var settings = new ViewModels.SettingsDialogViewModel(new AppSettings
        {
            MapBuildTool = tool, MapBuildInputs = ["scripts/a.shader", "unknown.bin"]
        }, [], null).BuildSettings();
        var profile = new Models.Game.GameProfile(new Models.Game.ProfileSettings { GameDirectory = _dir });
        Directory.CreateDirectory(Path.Combine(_dir, "scripts"));
        File.WriteAllText(Path.Combine(_dir, "scripts", "a.shader"), "sample");
        string binary = Path.Combine(_dir, "unknown.bin");
        File.WriteAllBytes(binary, [0, 255]);
        var recipe = MapBuildRecipe.Create(settings.MapBuildTool, "src/test.map", [1]);
        var frozen = recipe.WithInputs(settings.MapBuildInputs, profile, token);
        Assert.Contains("scripts/a.shader", frozen.Preview);
        Assert.Contains("unknown.bin", frozen.Preview);
        Assert.Equal(new byte[] { 0, 255 }, File.ReadAllBytes(binary));
        frozen.Validate(recipe.WithInputs(["unknown.bin", "scripts/a.shader"], profile, token), recipe.Output, [1]);
        File.WriteAllBytes(binary, [0, 254]);
        Assert.Throws<InvalidDataException>(() => frozen.Validate(
            recipe.WithInputs(settings.MapBuildInputs, profile, token), recipe.Output, [1]));
        foreach (string path in new[] { "../bad", "MAPS/test.bsp", "src/test.map", "a//b" })
            Assert.Throws<InvalidDataException>(() => recipe.WithInputs([path], profile, token));
        Assert.Throws<InvalidDataException>(() => recipe.WithInputs(["unknown.bin", "UNKNOWN.BIN"], profile, token));
    }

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
