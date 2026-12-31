using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless;
using JediEdit.Rendering;
using static JediEdit.Tests.ModelFixtures;
using Avalonia.Input;
using Avalonia.LogicalTree;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;
using JediEdit.Views;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
    [Fact]
    public Task DetachedCaptureFailureReleasesPlaybackWithoutOpeningADialog() => Run(async () =>
    {
        var viewport = new PreviewViewport();
        await viewport.FreezeReferenceAsync(() => Task.FromException<byte[]>(new InvalidOperationException("detached")));
        Assert.False(viewport.HoldingReference);
        Assert.False(viewport.Comparing);
    });

    [Fact]
    public Task InitialHighlightAndStaticHandItemUseEvaluatedBones() => Run(() =>
    {
        var model = GlmReader.Read(Glm("rig", Mesh("body", default), Tag("*r_hand", Vector3.UnitX)));
        var animated = GlaReader.Read(Gla((Turn(0), default), (Turn(90), default)));
        var scene = ModelPreviewScene.Create(model, gla: animated);
        var viewport = new PreviewViewport { Model = scene, SelectedNode = scene.Inspect()[0] };
        var bounds = viewport.Highlight!.Value;
        Assert.NotEqual(bounds.Minimum, bounds.Maximum);
        var one = GlaReader.Read(Gla((Turn(0), default)));
        File.WriteAllBytes(Path.Combine(_dir, "hilt.glm"), Glm("static", Mesh("grip", default)));
        var assets = new AssetResolver(new GameProfile(new() { GameDirectory = _dir }));
        var mounted = ModelPreviewScene.Create(model, gla: one).Attach(assets, "hilt.glm", false, TestContext.Current.CancellationToken);
        viewport.Model = mounted;
        viewport.RefreshTimeline();
        Assert.Single(mounted.Items);
        Assert.Equal(mounted.Vertices.Span[3].Position, viewport.Posed.Span[3].Position);
        return Task.CompletedTask;
    });

    [Fact]
    public Task SpaceCannotPauseAHeldModel() => Run(async () =>
    {
        var model = GlmReader.Read(Glm("rig", Mesh("body", default)));
        var rig = GlaReader.Read(Gla((Turn(0), default), (Turn(90), default)));
        var viewport = new PreviewViewport { Focusable = true, Model = ModelPreviewScene.Create(model, gla: rig) };
        var window = new Window { Content = viewport, Width = 320, Height = 240 };
        window.Show();
        viewport.Focus();
        viewport.Timeline.Toggle();
        await viewport.FreezeReferenceAsync(() => Task.FromResult(GameImageDecoder.EncodePng(1, 1, [1, 2, 3, 255])));
        Press(window, PhysicalKey.Space);
        viewport.ClearReference();
        Assert.True(viewport.Timeline.IsPlaying);
        window.Close();
    });

    [Fact]
    public Task FrozenModelLocksBothQueuesSplitsAndPoseReplacement() => Run(async () =>
    {
        var viewport = new PreviewViewport();
        var tools = new ModelTools { Viewport = viewport, DataContext = new ModelPreviewViewModel() };
        var window = new Window { Content = new StackPanel { Children = { viewport, tools } } };
        window.Show();
        try
        {
            foreach (var expander in tools.GetLogicalDescendants().OfType<Expander>().Where(e =>
                e.Header is "Player checks" or "Appearance and animation" or "Primary sequence" or "Secondary sequence").ToArray())
                expander.IsExpanded = true;
            window.UpdateLayout();
            var controls = tools.GetLogicalDescendants().OfType<Button>().Where(b => b.Content is
                "Lock to queue" or "Repeat" or "Split at selected bone" or "Clear split" or
                "Replace primary queue with available poses").ToArray();
            Assert.Equal(7, controls.Length);
            Assert.All(controls, b => Assert.True(b.IsEffectivelyEnabled));
            await viewport.FreezeReferenceAsync(() => Task.FromResult(GameImageDecoder.EncodePng(1, 1, [1, 2, 3, 255])));
            Assert.All(controls, b => Assert.False(b.IsEffectivelyEnabled));
            viewport.ClearReference();
            Assert.All(controls, b => Assert.True(b.IsEffectivelyEnabled));
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task FailedEventIndexKeepsPreviousEffectAndDuration() => Run(async () =>
    {
        var player = new EffectPlayer();
        var profile = EffectFixtures.Profile(("spark", "Particle;{;life 1007;shader sample;}"));
        var preview = new EffectPreview("spark", EffectLoader.Load(profile, profile.Files[0]), profile);
        await player.SetEffectAsync(preview);
        var viewport = player.FindControl<PreviewViewport>("Viewport")!;
        var duration = viewport.Playback.Duration;
        var details = player.FindControl<TextBlock>("EventDetails")!.Text;
        var seed = player.FindControl<NumericUpDown>("Seed")!;
        seed.Maximum = decimal.MaxValue;
        seed.Value = (decimal)int.MaxValue + 1;
        await player.Indexing;
        Assert.Contains("Unable to index", player.FindControl<TextBlock>("Warnings")!.Text);
        Assert.Equal(details, player.FindControl<TextBlock>("EventDetails")!.Text);
        Assert.Equal(duration, viewport.Playback.Duration);
        seed.Value = 42;
        await player.Indexing;
        Assert.Equal(42, viewport.Seed);
    });

    [Fact]
    public Task ClearingAnInFlightFreezeAllowsANewCaptureAfterTheFirstDrains() => Run(async () =>
    {
        var view = new PreviewViewport();
        var pending = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        int captures = 0;
        var first = view.FreezeReferenceAsync(() => pending.Task);
        view.ClearReference();
        var second = view.FreezeReferenceAsync(() =>
        {
            captures++;
            return Task.FromResult(GameImageDecoder.EncodePng(1, 1, [1, 2, 3, 255]));
        });
        Assert.Same(second, view.FreezeReferenceAsync(() => throw new InvalidOperationException()));
        Assert.Equal(0, captures);
        pending.SetResult([]);
        await Task.WhenAll(first, second);
        Assert.Equal(1, captures);
        Assert.True(view.Comparing);
        Assert.True(view.HoldingReference);
        view.ClearReference();
    });

    [Fact]
    public Task FrozenReferenceHoldsEffectAndReleasesItOnProfileChange() => Run(async () =>
    {
        var (vm, main) = Open(Write("test.efx", "Particle\n{\n life 1000\n shader sample\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Press(main, PhysicalKey.Digit3, RawInputModifiers.Control);
        var pane = Find<PreviewPane>(main);
        await Settle(pane);
        var player = Find<EffectPlayer>(pane);
        var viewport = player.FindControl<PreviewViewport>("Viewport")!;
        var profile = EffectFixtures.Profile(("spark", "Particle;{;life 1000;shader sample;}"));
        var preview = new EffectPreview("spark", EffectLoader.Load(profile, profile.Files[0]), profile);
        await player.SetEffectAsync(preview);
        main.UpdateLayout();
        var initial = viewport.Bounds;
        viewport.Playback.Seek(TimeSpan.FromMilliseconds(300));
        viewport.SamplePlayback(false);
        static Task<byte[]> Picture() => Task.FromResult(GameImageDecoder.EncodePng(1, 1, [1, 2, 3, 255]));
        var capture = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = viewport.FreezeReferenceAsync(() => capture.Task);
        Assert.Same(first, viewport.FreezeReferenceAsync(() => throw new InvalidOperationException()));
        capture.SetResult(await Picture());
        await first;
        Assert.True(viewport.Comparing);
        Assert.False(player.FindControl<Button>("NextEvent")!.IsEnabled);
        viewport.Divide(.8);
        viewport.Playback.Restart();
        Assert.False(viewport.Playback.IsRunning);
        Assert.False(viewport.Mismatch);
        profile.AddFile(new("sample { { map $whiteimage } }"u8.ToArray(), "shaders/test.shader", null, null, 0));
        await player.SetEffectAsync(preview with { });
        Assert.Equal(300, viewport.Playback.Position.TotalMilliseconds);
        Assert.True(viewport.Comparing);
        Assert.False(viewport.Mismatch, $"Initial {initial} now {viewport.Bounds}");
        viewport.Width = viewport.Bounds.Width / 2;
        main.UpdateLayout();
        Assert.True(viewport.Mismatch);
        await viewport.FreezeReferenceAsync(Picture);
        Assert.False(viewport.Mismatch);
        viewport.Seed++;
        Assert.True(viewport.Mismatch);
        await player.SetEffectAsync(preview with { Profile = new GameProfile(new()) });
        Assert.False(viewport.Comparing);
        Assert.False(viewport.HoldingReference);
        main.Close();
    });
}
