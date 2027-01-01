using System.IO;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public sealed class MapBuildTests : TempFolderTests
{
    [Fact]
    public async Task StageOnlyFreshOutputFromSuccessfulBuild()
    {
        var token = TestContext.Current.CancellationToken;
        string input = Path.Combine(_dir, "input.pk3"), output = Path.Combine(_dir, "output.pk3");
        using (var archive = System.IO.Compression.ZipFile.Open(input, System.IO.Compression.ZipArchiveMode.Create))
        using (var stream = archive.CreateEntry("src/test.map").Open()) stream.Write("{}"u8);
        var original = File.ReadAllBytes(input);
        string tool = Path.Combine(_dir, "compiler");
        File.WriteAllText(tool, "");
        var profile = new Models.Game.GameProfile(new Models.Game.ProfileSettings { GameDirectory = _dir });
        WriteText("dependency.bin", "original");
        var browser = new ViewModels.AssetBrowserViewModel(profile)
            { MapBuildTool = tool, MapBuildInputs = ["dependency.bin"] };
        await browser.BrowseAsync(input, true, token);
        browser.Selected = browser.Rows.Single();
        byte[] bsp = new byte[155];
        "RBSP"u8.CopyTo(bsp);
        bsp[4] = 1;
        bsp[8] = 152;
        bsp[12] = 3;
        "{}"u8.CopyTo(bsp.AsSpan(152));
        int exit = 1;
        bool mutate = false, changeDependency = false;
        Task<(int, string)> Run(System.Diagnostics.ProcessStartInfo start, CancellationToken ct)
        {
            Assert.False(start.UseShellExecute);
            string path = start.ArgumentList.Last();
            Assert.Equal("{}", File.ReadAllText(path));
            if (mutate) File.WriteAllText(path, "changed");
            if (changeDependency) File.WriteAllText(Path.Combine(start.WorkingDirectory, "dependency.bin"), "modified");
            File.WriteAllBytes(Path.ChangeExtension(path, ".bsp"), bsp);
            return Task.FromResult((exit, ""));
        }
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.BuildMapAsync(token, Run));
        exit = 0;
        mutate = true;
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.BuildMapAsync(token, Run));
        mutate = false;
        changeDependency = true;
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.BuildMapAsync(token, Run));
        changeDependency = false;
        bsp[12] = 4;
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.BuildMapAsync(token, Run));
        Assert.False(browser.HasChanges);
        bsp[12] = 3;
        await browser.BuildMapAsync(token, Run);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "src/test.map");
        string replacement = Path.Combine(_dir, "changed.map");
        File.WriteAllText(replacement, "{ changed }");
        await browser.ReplaceAsync(replacement, token);
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(output, token));
        Assert.False(File.Exists(output));
        browser.Revert();
        WriteText("dependency.bin", "modified");
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(output, token));
        Assert.False(File.Exists(output));
        WriteText("dependency.bin", "original");
        await browser.SaveAsync(output, token);
        Assert.Equal(original, File.ReadAllBytes(input));
        using var zip = System.IO.Compression.ZipFile.OpenRead(output);
        using var result = zip.GetEntry("maps/test.bsp")!.Open();
        using var bytes = new MemoryStream();
        await result.CopyToAsync(bytes, token);
        Assert.Equal(bsp, bytes.ToArray());
    }

    [Fact]
    public async Task RealCompilerWritesTheExpectedBsp()
    {
        string tool = ExternalTool.Find("JEDIEDIT_TEST_Q3MAP2");
        // A sealed room of six brushes with one spawn point.
        var map = new System.Text.StringBuilder("{\n\"classname\" \"worldspawn\"\n");
        foreach (var (x1, y1, z1, x2, y2, z2) in new[]
        {
            (-136, -136, -136, 136, 136, -128), (-136, -136, 128, 136, 136, 136),
            (-136, -136, -128, -128, 136, 128), (128, -136, -128, 136, 136, 128),
            (-128, -136, -128, 128, -128, 128), (-128, 128, -128, 128, 136, 128)
        })
        {
            const string texture = "system/caulk 0 0 0 0.5 0.5 0 0 0";
            map.Append($"{{\n( {x1} {y1} {z2} ) ( {x1} {y2} {z2} ) ( {x2} {y1} {z2} ) {texture}\n" +
                $"( {x1} {y1} {z2} ) ( {x2} {y1} {z2} ) ( {x1} {y1} {z1} ) {texture}\n" +
                $"( {x1} {y1} {z2} ) ( {x1} {y1} {z1} ) ( {x1} {y2} {z2} ) {texture}\n" +
                $"( {x2} {y2} {z1} ) ( {x2} {y1} {z1} ) ( {x1} {y2} {z1} ) {texture}\n" +
                $"( {x2} {y2} {z1} ) ( {x1} {y2} {z1} ) ( {x2} {y2} {z2} ) {texture}\n" +
                $"( {x2} {y2} {z1} ) ( {x2} {y2} {z2} ) ( {x2} {y1} {z1} ) {texture}\n}}\n");
        }
        map.Append("}\n{\n\"classname\" \"info_player_deathmatch\"\n\"origin\" \"0 0 0\"\n}\n");
        byte[] source = System.Text.Encoding.ASCII.GetBytes(map.ToString());
        var recipe = MapBuildRecipe.Create(tool, "maps/test.map", source);
        var (bytes, _) = await recipe.BuildAsync(source, [], null, TestContext.Current.CancellationToken);
        Assert.Contains("info_player_deathmatch", System.Text.Encoding.ASCII.GetString(bytes));
    }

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

    [Theory]
    [InlineData("maps/mp/test.map", "maps/mp/test.bsp")]
    [InlineData("MAPS/test.map", "maps/test.bsp")]
    [InlineData("src/mp/test.map", "maps/test.bsp")]
    public void MapsKeepTheirGameSubfolder(string input, string destination) =>
        Assert.Equal(destination, MapBuildRecipe.Create(Path.GetFullPath("tool"), input, [1]).Destination);

    [Fact]
    public void UnsavedLooseInputBlocksTheBuild()
    {
        var token = TestContext.Current.CancellationToken;
        string path = WriteText("base/scripts/a.shader", "textures/a\n{\n}\n");
        var profile = TestApp.CreateViewModel().Open(path);
        var recipe = MapBuildRecipe.Create(Path.GetFullPath("tool"), "src/test.map", [1]);
        Assert.Contains("scripts/a.shader", recipe.WithInputs(["scripts/a.shader"], profile, token).Preview);
        var file = Assert.Single(profile.Files);
        file.ReplaceDocument(file.ParseText("textures/b\n{\n}\n"));
        var error = Assert.Throws<InvalidDataException>(() => recipe.WithInputs(["scripts/a.shader"], profile, token));
        Assert.Contains("unsaved", error.Message);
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
