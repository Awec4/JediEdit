using System.Numerics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;
using JediEdit.Views;
using static JediEdit.Tests.ModelFixtures;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
    [Fact]
    public Task EffectSounds_AreOffUntilChosenAndStopWithTheEffect() => Run(async () =>
    {
        File.WriteAllBytes(Path.Combine(_dir, "tone.wav"), SoundPlayerTests.Wav(1));
        var profile = new GameProfile(new() { GameDirectory = _dir });
        profile.AddFile(EffectFixtures.File("spark", "Sound;{;count 3;sound tone.wav;};Particle;{;life 3000;}"));
        var outputs = new List<SoundPlayerTests.FakeOutput>();
        var selection = new SelectionPreviewViewModel(new())
        {
            SoundOptions = () => new()
            {
                Output = () =>
                {
                    var output = new SoundPlayerTests.FakeOutput();
                    lock (outputs) outputs.Add(output);
                    return output;
                }
            }
        };
        var pane = new PreviewPane { Navigation = selection };
        var window = new Window { Content = pane, Width = 900, Height = 700 };
        window.Show();
        try
        {
            pane.Preview = new(new EffectPreview("spark", EffectLoader.Load(profile, profile.Files[0]), profile));
            await pane.Loading;
            var player = pane.FindControl<EffectPlayer>("Effects")!;
            var clock = player.FindControl<PreviewViewport>("Viewport")!.Playback;
            var bar = player.FindControl<PlaybackBar>("Playback")!;
            await Until(() => player.Sounds.Marker.EndsWith("tone.wav · muted"));
            Assert.Empty(outputs);

            var choice = player.FindControl<CheckBox>("EffectSounds")!;
            await Until(() => choice.IsEffectivelyVisible);
            choice.Focus();
            Press(window, PhysicalKey.Space);
            await player.Sounds.Loading;
            // Nothing that was already passed starts late.
            Assert.Equal(0, player.Sounds.Voices);
            clock.Restart();
            bar.Refresh();
            await Until(() => player.Sounds.Voices == 3 && outputs.Count == 1);
            clock.Pause();
            bar.Refresh();
            Assert.Equal(0, player.Sounds.Voices);
            await Until(() => outputs[0].Disposed);

            clock.Restart();
            bar.Refresh();
            await Until(() => player.Sounds.Voices == 3 && outputs.Count == 2);
            pane.IsVisible = false;
            Assert.Equal(0, player.Sounds.Voices);
            await Until(() => outputs[1].Disposed);

            pane.IsVisible = true;
            clock.Restart();
            bar.Refresh();
            await Until(() => player.Sounds.Voices == 3 && outputs.Count == 3);
            // A new effect starts immediately, while its sound bank is still loading.
            profile.AddFile(EffectFixtures.File("next", "Sound;{;sound tone.wav;};Particle;{;life 3000;}"));
            clock.Loop = false;
            pane.Preview = new(new EffectPreview("next", EffectLoader.Load(profile, profile.Files[1]), profile));
            await pane.Loading;
            await Until(() => player.Sounds.Voices == 1 && outputs.Count == 4);
            await player.Sounds.Opening;
            Assert.Contains(outputs[3].Pump(0.1), sample => sample > 0);

            pane.Preview = null;
            Assert.Equal(0, player.Sounds.Voices);
            Assert.False(player.Sounds.HasSounds);
            await Until(() => outputs[^1].Disposed);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task EventSounds_PausingDuringLoadCancelsTheInitialCue() => Run(async () =>
    {
        File.WriteAllBytes(Path.Combine(_dir, "tone.wav"), SoundPlayerTests.Wav(1));
        var output = new SoundPlayerTests.FakeOutput();
        var sounds = new EventSoundsViewModel(() => new() { Output = () => output }) { Enabled = true };
        sounds.SetSounds(new GameProfile(new() { GameDirectory = _dir }), ["tone.wav"]);
        sounds.Start(this);
        sounds.Cue("first", "tone.wav");
        var opening = sounds.Opening;
        sounds.Silence(this);
        await Task.WhenAll(sounds.Loading, opening, sounds.Starting);
        Assert.Equal(0, sounds.Voices);
        Assert.False(sounds.IsOpen(this));
    });

    [Fact]
    public Task AnimationSounds_AreOffUntilChosenAndStopWithThePreview() => Run(async () =>
    {
        File.WriteAllBytes(Path.Combine(_dir, "actor.glm"), Glm("rig", Mesh("body", default)));
        File.WriteAllBytes(Path.Combine(_dir, "rig.gla"), Gla((Turn(0), default), (Turn(0), Vector3.UnitX), (Turn(0), default)));
        File.WriteAllText(Path.Combine(_dir, "animation.cfg"), "RUN 0 3 0 20\n");
        File.WriteAllText(Path.Combine(_dir, "animevents.cfg"), "RUN AEV_SOUND 1 tone.wav 0 0 0\n");
        File.WriteAllBytes(Path.Combine(_dir, "tone.wav"), SoundPlayerTests.Wav(1));
        var outputs = new List<SoundPlayerTests.FakeOutput>();
        var vm = new ModelPreviewViewModel
        {
            SoundOptions = () => new()
            {
                Output = () =>
                {
                    var output = new SoundPlayerTests.FakeOutput();
                    lock (outputs) outputs.Add(output);
                    return output;
                }
            }
        };
        vm.SetContext(new GameProfile(new() { GameDirectory = _dir }), null, active: true);
        vm.Path = "actor.glm";
        await vm.Loading;
        Assert.DoesNotContain("animevents", vm.Preview!.Warnings);
        var viewport = new PreviewViewport { Inspector = vm, Model = vm.Preview };
        var tools = new ModelTools { Viewport = viewport, DataContext = vm };
        var window = new Window { Content = new StackPanel { Children = { viewport, tools } } };
        window.Show();
        try
        {
            viewport.Timeline.Reset(3, vm.Preview.Clips[0]);
            viewport.Timeline.Toggle();
            viewport.RefreshTimeline();
            await Until(() => vm.EventSounds.Marker.EndsWith("tone.wav · muted"));
            Assert.Empty(outputs);

            foreach (var expander in tools.GetLogicalDescendants().OfType<Expander>()) expander.IsExpanded = true;
            window.UpdateLayout();
            var choice = tools.FindControl<CheckBox>("AnimationSounds")!;
            Assert.True(choice.IsEffectivelyVisible);
            choice.Focus();
            Press(window, PhysicalKey.Space);
            await Until(() => vm.EventSounds.Voices > 0 && outputs.Count == 1);
            viewport.Timeline.Toggle();
            viewport.RefreshTimeline();
            Assert.Equal(0, vm.EventSounds.Voices);
            await Until(() => outputs[0].Disposed);

            viewport.Timeline.Toggle();
            viewport.RefreshTimeline();
            await Until(() => vm.EventSounds.Voices > 0 && outputs.Count == 2);
            viewport.IsVisible = false;
            Assert.Equal(0, vm.EventSounds.Voices);
            await Until(() => outputs[1].Disposed);
            Assert.Equal(2, outputs.Count);
        }
        finally { window.Close(); }
    });
}
