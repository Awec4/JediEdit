using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class PreviewInspectionTests : TempFolderTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(148)]
    [InlineData(156)]
    [InlineData(160)]
    [InlineData(164)]
    public void BinaryChecksNameTheMemberFieldAndByteAndAllowRecovery(int offset)
    {
        var bytes = ModelFixtures.TwoLevels();
        var bad = bytes.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(bad.AsSpan(offset), -1);
        var error = Assert.Throws<InvalidDataException>(() => ModelValidation.ReadMesh("broken.glm", bad, 0, Token));
        Assert.Contains("broken.glm", error.Message);
        Assert.Contains($"byte {offset}", error.Message);
        Assert.Contains("-1, expected", error.Message);
        Assert.Throws<InvalidDataException>(() => ModelValidation.ReadMesh("short.glm", bytes[..^1], 0, Token));
        Assert.Equal(2, ModelValidation.ReadMesh("good.glm", bytes, 0, Token).LodCount);
    }

    [Fact]
    public async Task ValidationAndScreenshotRejectTheSameBadLaterFrameBeforeGraphics()
    {
        const string path = "models/test/model.glm";
        var profile = new GameProfile(new ProfileSettings { GameDirectory = _dir });
        Directory.CreateDirectory(Path.Combine(_dir, "models", "test"));
        File.WriteAllBytes(Path.Combine(_dir, path), ModelFixtures.TwoLevels());
        var gla = ModelFixtures.Gla((Quaternion.Identity, default), (Quaternion.Identity, Vector3.UnitX));
        gla[BitConverter.ToInt32(gla, 80) + 3] = 255;
        File.WriteAllBytes(Path.Combine(_dir, "models/test/rig.gla"), gla);
        var error = Assert.Throws<InvalidDataException>(() => ModelValidation.Check(new(profile), path, Token));
        var capture = await Assert.ThrowsAsync<InvalidDataException>(() =>
            ModelCapture.PrepareAsync(profile, path, SkinResolver.Embedded, 0, 0, 0, Token));
        Assert.Equal(error.Message, capture.Message);
        Assert.Contains("rig.gla", error.Message);
        Assert.Contains("frame 1", error.Message);
        Assert.Contains("byte 279", error.Message);
        var missing = await Assert.ThrowsAsync<FileNotFoundException>(() =>
            ModelCapture.PrepareAsync(profile, "missing.glm", SkinResolver.Embedded, 0, 0, 0, Token));
        Assert.Contains("missing.glm", missing.Message);
    }

    [Fact]
    public async Task SecondLevelKeepsSkinAndRestoresSelectionOnDamagedMesh()
    {
        var path = Path.Combine(_dir, "test.glm");
        var bytes = ModelFixtures.TwoLevels();
        File.WriteAllBytes(path, bytes);
        var vm = new ModelPreviewViewModel();
        vm.SetContext(new GameProfile(new ProfileSettings { GameDirectory = _dir }), null, active: true);
        vm.Path = "test.glm";
        await vm.Loading;
        Assert.True(vm.CanSwitchLevel);
        Assert.Equal(6, vm.Preview!.Vertices.Length);
        vm.Skin = SkinResolver.Embedded;
        await vm.Loading;
        vm.Level = 1;
        await vm.Loading;
        Assert.Equal(3, vm.Preview!.Vertices.Length);
        Assert.Equal(SkinResolver.Embedded, vm.Skin);
        vm.Level = 0;
        await vm.Loading;
        var last = vm.Preview;
        int second = BitConverter.ToInt32(bytes, 148);
        second += BitConverter.ToInt32(bytes, second);
        bytes[second + 4] = 0;
        File.WriteAllBytes(path, bytes);
        vm.Level = 1;
        await vm.Loading;
        Assert.Same(last, vm.Preview);
        Assert.Equal(0, vm.Level);
        Assert.Contains($"byte {second + 4}", vm.Status);
        await vm.ValidateModelAsync();
        Assert.Contains("test.glm", vm.Status);
        Assert.Same(last, vm.Preview);
    }

    [Fact]
    public void RepeatedNamesAndHiddenNodesUseIndicesAndFollowTheAnimatedPose()
    {
        var mesh = GlmReader.Read(ModelFixtures.Glm("rig", ModelFixtures.Mesh("root", default),
            ModelFixtures.Mesh("other", default), ModelFixtures.Mesh("same", default),
            ModelFixtures.Mesh("same", Vector3.UnitX), ModelFixtures.Tag("*bolt", Vector3.UnitX)), Token);
        var parts = mesh.Surfaces.ToArray();
        parts[0] = parts[0] with { Children = [1, 2, 4] };
        parts[1] = parts[1] with { Children = [3] };
        parts[3] = parts[3] with { Parent = 1, VisibleByDefault = false };
        var gla = GlaReader.Read(ModelFixtures.Gla((Quaternion.Identity, default), (Quaternion.Identity, Vector3.UnitX)), Token);
        var scene = ModelPreviewScene.Create(mesh with { Surfaces = [.. parts] }, Token, gla: gla);
        var nodes = scene.Inspect();
        var hidden = Assert.Single(nodes[0].Children[0].Children);
        Assert.Contains("hidden", hidden.Details);
        Assert.Equal(3, hidden.Index);
        Assert.Equal(2, nodes[0].Children[1].Index);
        var a = gla.SkinMatrices(0);
        var b = gla.SkinMatrices(1);
        foreach (var node in new[] { hidden, nodes[0].Children[2], nodes[1] })
            Assert.NotEqual(scene.Highlight(node, default, a), scene.Highlight(node, default, b));
        Assert.NotEqual(scene.Highlight(hidden, default, a), scene.Highlight(nodes[0].Children[1], default, a));
    }

    [Fact]
    public void EventsAreTheRenderedSamplesIncludingZeroLifeTiesAndBackwardSeeks()
    {
        var definition = EffectFixtures.Load("Particle;{;delay 35;count 2;life 20 200;};Sound;{;delay 40;}");
        var timeline = new EffectTimeline();
        var simulator = new EffectSimulator(definition, 17);
        timeline.Build(simulator, Token);
        Assert.Equal([0, 0, 1], timeline.Events.Select(e => e.Primitive));
        var at = TimeSpan.FromMilliseconds(40);
        simulator.Seek(at);
        Assert.Equal(simulator.Live.ToArray().Select(p => p.End), timeline.Events.Take(2).Select(e => e.End));
        Assert.Equal(35, timeline.Events[0].Delay);
        Assert.Equal(40, timeline.Events[2].End);
        Assert.Equal(timeline.Events[0], timeline.Step(TimeSpan.Zero, 1, true));
        Assert.Equal(timeline.Events[1], timeline.Step(at, 1, true));
        Assert.Equal(timeline.Events[2], timeline.Step(at, 1, true));
        Assert.Null(timeline.Step(at, 1, false));
        Assert.Equal(timeline.Events[0], timeline.Step(at, 1, true));
        Assert.Equal(timeline.Events[2], timeline.Step(at, -1, true));
        timeline.Scrub(TimeSpan.Zero);
        Assert.Equal(timeline.Events[0], timeline.Step(TimeSpan.Zero, 1, true));
        simulator.Seek(TimeSpan.Zero);
        simulator.Seek(at);
        Assert.Equal(simulator.Live.ToArray().Select(p => p.End), timeline.Events.Take(2).Select(e => e.End));
    }

    [Fact]
    public void DenseRepeatIndexStopsWithoutChangingSimulationLimits()
    {
        var effect = EffectFixtures.Load("repeatDelay 10;Sound;{;count 500;}");
        var timeline = new EffectTimeline();
        var simulator = new EffectSimulator(effect, 1, true);
        timeline.Build(simulator, Token);
        Assert.True(timeline.Truncated);
        Assert.Equal(EffectTimeline.Limit, timeline.Events.Count);
        Assert.True(timeline.Duration < EffectSimulator.MaxDuration.TotalMilliseconds);
        Assert.Equal(0, simulator.Dropped);
        timeline.Build(new(EffectFixtures.Load("Particle;{;life 100;}")), Token);
        Assert.False(timeline.Truncated);
        Assert.Equal(0, timeline.Omitted);
        Assert.Single(timeline.Events);
    }

    [Fact]
    public async Task SkippedShaderStageLinksToItsExactSpanAndCompositeKeepsRealDepth()
    {
        const string text = "gfx/test\n{\n { map $whiteimage }\n { videoMap intro.roq }\n {\n map $whiteimage\n depthFunc equal\n blendFunc add\n }\n}\n";
        var file = new GameFile(Encoding.UTF8.GetBytes(text), "test.shader", null, null, 0);
        var profile = new GameProfile(new ProfileSettings());
        profile.AddFile(file);
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        await vm.RebuildRowsAsync();
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var parent = file.Document.FindBlock("gfx/test")!;
        var compiled = MaterialCompiler.Compile(parent);
        var link = Assert.Single(PreviewWarning.Stages(file, parent, compiled), w => w.Message.Length > 0);
        Assert.Equal("Stage 2", link.Label);
        Assert.Null(await vm.NavigatePreviewAsync(link, true));
        Assert.Equal(2, vm.Form!.SelectedStageNumber);
        Assert.Equal(link.Block.RawText, text.Substring(vm.SelectedRawOffset, vm.SelectedRawLength));
        Assert.False(file.HasPendingEdits);
        var material = MaterialCompiler.Prepare(compiled, profile.Textures, Token);
        Assert.Equal([1, 3], material.Passes.ToArray().Select(p => p.Definition.Stage));
        Assert.True(Assert.Single(material.Composite(0, new HashSet<int>()).Passes.ToArray()).Definition.WriteDepth);
        var muted = new HashSet<int> { 1 };
        Assert.Equal(DepthComparison.Equal, Assert.Single(material.Composite(1, muted).Passes.ToArray()).Definition.Depth);
        Assert.Equal(DepthComparison.LessOrEqual, material.Solo(1).Passes.Span[0].Definition.Depth);
        muted.Clear();
        Assert.Same(material, material.Composite(null, muted));
    }

    [Fact]
    public async Task WarningWithNoFormTabLeavesSelectionUntouchedAndCanOpenRaw()
    {
        var profile = EffectFixtures.Profile(("first", "Particle;{;life 10;}"),
            ("second", "UnknownPrimitive;{;life 20;}"));
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        await vm.RebuildRowsAsync();
        var row = vm.Rows.First(r => r.Entry.File == profile.Files[0]);
        await vm.TrySelectRowAsync(row);
        var form = vm.Form;
        var file = profile.Files[1];
        var warning = new PreviewWarning(file, null, file.Document.FindBlock("UnknownPrimitive")!, "Unknown", "Unsupported");
        Assert.Contains("No form tab", await vm.NavigatePreviewAsync(warning, false));
        Assert.Same(row, vm.SelectedRow);
        Assert.Same(form, vm.Form);
        Assert.Equal(row.Entry.File.CurrentText, vm.Editor.Text);
        Assert.Null(await vm.NavigatePreviewAsync(warning, true));
        Assert.Same(file, vm.SelectedRow!.Entry.File);
    }

    [Fact]
    public async Task NestedWarningsFollowExactRepeatedPrimitiveAndRefusePendingOrStaleText()
    {
        var profile = EffectFixtures.Profile(("root", "FxRunner;{;playfx sub;}"),
            ("sub", "Particle;{;life 10;};Particle;{;life 20;}"));
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        await vm.RebuildRowsAsync();
        await vm.TrySelectRowAsync(vm.Rows.First(r => r.Entry.File == profile.Files[0]));
        var effect = EffectLoader.Load(profile, profile.Files[0]);
        var materials = await EffectMaterials.PrepareAsync(effect, profile, GameRenderer.Classic, Token);
        var link = materials.Links.First(w => w.Label.EndsWith("Particle 2"));
        Assert.Null(await vm.NavigatePreviewAsync(link, false));
        Assert.Same(profile.Files[1], vm.SelectedRow!.Entry.File);
        Assert.Equal(2, vm.Form!.SelectedStageNumber);
        Assert.Contains("life 20", vm.Editor.Text!.Substring(vm.SelectedRawOffset, vm.SelectedRawLength));
        vm.Form.MoveStageUp();
        Assert.Null(await vm.NavigatePreviewAsync(link, false));
        Assert.Equal(1, vm.Form!.SelectedStageNumber);
        string original = vm.Editor.Text!;
        vm.Editor.Text = original + "// pending";
        Assert.Contains("pending", await vm.NavigatePreviewAsync(link, true));
        Assert.Equal(original, link.File.CurrentText);
        vm.ApplyEditorText(original + "// reparsed");
        Assert.Contains("changed", await vm.NavigatePreviewAsync(link, false));
    }
}
