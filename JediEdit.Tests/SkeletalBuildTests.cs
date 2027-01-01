using System.Diagnostics;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

public sealed class SkeletalBuildTests : TempFolderTests
{
    private const string Folder = "models/players/twobone/";
    private const string Stem = Folder + "twobone";
    private const string Xsi = Folder + "test_turn.xsi";
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static string Fixture(string name) => Path.Combine(TestPaths.RepoRoot, "tools/fixtures/two-bone", name);

    private async Task<AssetBrowserViewModel> OpenAsync(string? converter = null)
    {
        string input = Path.Combine(_dir, "source.pk3");
        using (var zip = ZipFile.Open(input, ZipArchiveMode.Create))
        {
            zip.CreateEntryFromFile(Fixture(Stem + ".car"), Stem + ".car");
            zip.CreateEntryFromFile(Fixture(Xsi), Xsi);
            using var other = zip.CreateEntry("other.bin").Open();
            other.Write([1, 2, 3]);
        }
        var settings = new SettingsDialogViewModel(new AppSettings { SkeletalTool = converter ?? input }, [], null);
        var vm = new AssetBrowserViewModel(null) { SkeletalTool = settings.BuildSettings().SkeletalTool };
        await vm.BrowseAsync(input, true, Token);
        vm.Selected = vm.Rows.Single(r => r.GamePath == Stem + ".car");
        Assert.True(vm.CanBuildSkeleton);
        return vm;
    }

    private static Task<(int, string)> ConvertAsync(ProcessStartInfo start, CancellationToken token, string mode = "")
    {
        Assert.False(start.UseShellExecute);
        Assert.Equal("build", start.ArgumentList[0]);
        Assert.Equal(File.ReadAllBytes(Fixture(Stem + ".car")), File.ReadAllBytes(start.ArgumentList[1]));
        string xsi = Path.Combine(start.WorkingDirectory, Xsi);
        Assert.Equal(File.ReadAllBytes(Fixture(Xsi)), File.ReadAllBytes(xsi));
        Assert.Equal(2, Directory.GetFiles(start.WorkingDirectory, "*", SearchOption.AllDirectories).Length);
        string output = start.ArgumentList[start.ArgumentList.IndexOf("-outdir") + 1];
        var glm = ModelFixtures.Glm(Stem, ModelFixtures.Mesh("triangle", default));
        var gla = mode == "count" ? GlaReaderTests.Fixture() : ModelFixtures.Gla((Quaternion.Identity, Vector3.Zero));
        Encoding.ASCII.GetBytes(Stem).CopyTo(gla, 8);
        if (mode == "identity") gla[8] = (byte)'x';
        if (mode == "geometry") glm[148] = 0;
        if (mode == "degenerate")
            glm = ModelFixtures.Glm(Stem, new ModelFixtures.Part("triangle", default, default, Vector3.One));
        if (mode == "changed") File.AppendAllText(xsi, "changed");
        File.WriteAllBytes(Path.Combine(output, "twobone.glm"), glm);
        if (mode == "layout")
        {
            string folder = Path.Combine(output, Folder);
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "twobone.gla"), gla);
        }
        else if (mode != "missing") File.WriteAllBytes(Path.Combine(output, "twobone.gla"), gla);
        return Task.FromResult((mode == "failed" ? 1 : 0, mode));
    }

    [Fact]
    public Task ReopenPairAndUndoBothMembersTogether() => CheckPairAsync(null);

    [Fact]
    public Task RealConverterBuildsTheSamePairLayout() => CheckPairAsync(ExternalTool.Find("JEDIEDIT_TEST_G2C"));

    [Fact]
    public async Task UnexpectedOutputLayoutIsNamed()
    {
        var vm = await OpenAsync();
        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            vm.BuildSkeletonAsync(Token, (start, ct) => ConvertAsync(start, ct, "layout")));
        Assert.Contains($"Converter wrote output/{Stem}.gla, output/twobone.glm.", error.Message);
        Assert.False(vm.HasChanges);
    }

    private async Task CheckPairAsync(string? real)
    {
        var vm = await OpenAsync(real);
        string input = vm.Selected!.Member.Source;
        var original = File.ReadAllBytes(input);
        if (real == null) await vm.BuildSkeletonAsync(Token, (start, ct) => ConvertAsync(start, ct));
        else await vm.BuildSkeletonAsync(Token);
        var mesh = vm.Rows.Single(r => r.GamePath == Stem + ".glm");
        var animation = vm.Rows.Single(r => r.GamePath == Stem + ".gla");
        vm.Selected = mesh;
        var summary = await vm.ValidateModelAsync(Token);
        if (real != null) Assert.Contains("2 bones", summary);
        vm.UndoAsset();
        Assert.False(vm.HasChanges);
        Assert.Equal(3, vm.Rows.Count);
        vm.RedoAsset();
        Assert.Equal(5, vm.Rows.Count);
        string output = Path.Combine(_dir, "result.pk3");
        var expected = new[] { mesh, animation }.ToDictionary(r => r.GamePath,
            r => Assert.IsType<BuildReplacement>(r.Change!.Payload).Bytes);
        await vm.SaveAsync(output, Token);
        Assert.Equal(original, File.ReadAllBytes(input));
        using var zip = ZipFile.OpenRead(output);
        foreach (var (name, bytes) in expected)
        {
            using var stream = zip.GetEntry(name)!.Open();
            using var result = new MemoryStream();
            await stream.CopyToAsync(result, Token);
            Assert.Equal(bytes, result.ToArray());
            if (real != null) File.WriteAllBytes(Path.Combine(_dir, Path.GetFileName(name)), result.ToArray());
        }
        if (real != null)
            Assert.Contains("50 ms / vertex 1", TwoBoneCheck.Measure(Path.Combine(_dir, "twobone.glm"),
                Path.Combine(_dir, "twobone.gla"), Fixture(Folder + "animation.cfg")));
    }

    [Theory]
    [InlineData("geometry")]
    [InlineData("degenerate")]
    [InlineData("count")]
    [InlineData("identity")]
    [InlineData("changed")]
    [InlineData("missing")]
    [InlineData("failed")]
    public async Task FailedBuildLeavesNoPartialOutput(string mode)
    {
        var vm = await OpenAsync();
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            vm.BuildSkeletonAsync(Token, (start, ct) => ConvertAsync(start, ct, mode)));
        Assert.False(vm.HasChanges);
        Assert.False(vm.CanUndoAsset);
    }

    [Fact]
    public async Task StaleStagedInputCannotReplaceAnEarlierPair()
    {
        var vm = await OpenAsync();
        var car = vm.Selected;
        var xsi = vm.Rows.Single(r => r.GamePath == Xsi);
        string file = Path.Combine(_dir, "local.xsi");
        File.Copy(Fixture(Xsi), file);
        vm.Selected = xsi;
        await vm.ReplaceAsync(file, Token);
        vm.Selected = car;
        await vm.BuildSkeletonAsync(Token, (start, ct) => ConvertAsync(start, ct));
        var model = vm.Rows.Single(r => r.GamePath == Stem + ".glm");
        var previous = model.Change;
        vm.Selected = car;
        await Assert.ThrowsAsync<InvalidDataException>(() => vm.BuildSkeletonAsync(Token, (start, ct) =>
        {
            vm.Selected = xsi;
            vm.Revert();
            vm.Selected = car;
            return ConvertAsync(start, ct);
        }));
        Assert.Same(previous, model.Change);
    }

    [Fact]
    public async Task CanceledBuildDiscardsBothFiles()
    {
        var vm = await OpenAsync();
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => vm.BuildSkeletonAsync(stop.Token, (start, ct) =>
        {
            stop.Cancel();
            return ConvertAsync(start, ct);
        }));
        Assert.False(vm.HasChanges);
    }

    [Theory]
    [InlineData(Xsi)]
    [InlineData(Stem + ".gla")]
    public async Task ChangedSourceOrIncompletePairBlocksPublication(string member)
    {
        var vm = await OpenAsync();
        await vm.BuildSkeletonAsync(Token, (start, ct) => ConvertAsync(start, ct));
        vm.Selected = vm.Rows.Single(r => r.GamePath == member);
        vm.Delete();
        string output = Path.Combine(_dir, "stale.pk3");
        await Assert.ThrowsAsync<InvalidDataException>(() => vm.SaveAsync(output, Token));
        Assert.False(File.Exists(output));
        Assert.True(vm.HasChanges);
    }

    [Theory]
    [InlineData("$include other.car")]
    [InlineData("$basedir C:/game")]
    [InlineData("$aseanimgrab models/../outside.xsi")]
    public void RejectUnisolatedRecipes(string directive)
    {
        string text = File.ReadAllText(Fixture(Stem + ".car"));
        Assert.Throws<InvalidDataException>(() => SkeletalRecipe.Parse(Stem + ".car",
            Encoding.ASCII.GetBytes(directive + "\n" + text)));
    }
}
