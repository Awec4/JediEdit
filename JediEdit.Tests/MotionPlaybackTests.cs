using System.Numerics;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;
using static JediEdit.Tests.ModelFixtures;
using static JediEdit.Tests.EffectFixtures;

namespace JediEdit.Tests;

public sealed class MotionPlaybackTests : TempFolderTests
{
    private sealed class ManualTime : TimeProvider
    {
        internal long Milliseconds;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Milliseconds;
    }

    private const string Spark = "Particle;{;life 1000;shader fx;}";
    private readonly GameProfile _profile;
    public MotionPlaybackTests()
    {
        _profile = new(new ProfileSettings { GameDirectory = _dir });
        _profile.AddFile(EffectFixtures.File("spark", Spark));
    }

    private void Save(string name, byte[] data)
    {
        string path = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllBytes(path, data);
    }

    private async Task<ModelPreviewViewModel> Open()
    {
        Save("actor.glm", Glm("rig", Mesh("body", default), Tag("*r_hand", Vector3.UnitX), Tag("*l_hand", -Vector3.UnitX)));
        Save("rig.gla", Gla((Turn(0), Vector3.UnitZ), (Turn(0), -Vector3.UnitZ), (Turn(0), Vector3.UnitX)));
        Save("animation.cfg", "RUN 0 3 2 10\nBACK 0 3 0 -20\n"u8.ToArray());
        var vm = new ModelPreviewViewModel();
        vm.SetContext(_profile, null, active: true);
        vm.Path = "actor.glm";
        await vm.Loading;
        Assert.NotNull(vm.Preview);
        return vm;
    }

    [Fact]
    public async Task ActiveGlaSelectsCompanionAndInvalidRecordsLeaveOtherEffectsUsable()
    {
        Save("animevents.cfg", """
            LOWEREVENTS
            {
                RUN AEV_SOUND 0 ignore
                RUN AEV_EFFECT 1 effects/SPARK.efx *R_HAND 0 // valid
                RUN AEV_EFFECT -1 spark *r_hand
                RUN AEV_EFFECT 3 spark *r_hand
                RUN AEV_EFFECT 2 missing *l_hand
                RUN AEV_EFFECT 2 spark *absent
                RUN AEV_EFFECT nope spark
            }
            UPPEREVENTS {
                BACK aev_effect 2 spark *l_hand 100
            }
            """u8.ToArray());
        var vm = await Open();
        var scene = vm.Preview!;
        Assert.Contains("Invalid AEV_EFFECT", scene.Warnings);
        Assert.Contains("Missing effect", scene.Warnings);
        Assert.Contains("*absent", scene.Warnings);
        Assert.Collection(scene.Motion!.Frames,
            f => Assert.Equal(new AnimationEvent(scene.Clips[1], 1, false, "effects/SPARK.efx", "*R_HAND", 0), f.Event),
            f => Assert.Equal(new AnimationEvent(scene.Clips[0], 2, true, "spark", "*l_hand", 100), f.Event));

        Save("alt/new.gla", Gla((Turn(0), default), (Turn(90), default)));
        Save("alt/animation.cfg", "WAVE 0 2 0 10\n"u8.ToArray());
        Save("alt/animevents.cfg", "WAVE AEV_EFFECT 0 blink none\n"u8.ToArray());
        Save("effects/blink.efx", Encoding.UTF8.GetBytes(Spark.Replace(';', '\n')));
        vm.GlaPath = "alt/new.gla";
        vm.ApplyAnimation();
        await vm.Loading;
        Assert.Equal("blink", Assert.Single(vm.Preview!.Motion!.Frames).Scene.Effect.Name);
        vm.AnimationEffects = false;
        await vm.Loading;
        Assert.Null(vm.Preview!.Motion);
        vm.AnimationEffects = true;
        vm.RestoreAnimation();
        await vm.Loading;
        Assert.Equal(2, vm.Preview!.Motion!.Frames.Length);
    }

    [Fact]
    public async Task SkippedEventsUseExactSplitPoseAndAgeAcrossReverseAndLoopBoundaries()
    {
        Save("animevents.cfg", """
            LOWEREVENTS {
              RUN AEV_EFFECT 1 spark *r_hand
            }
            UPPEREVENTS {
              BACK AEV_EFFECT 2 spark *l_hand
              BACK AEV_EFFECT 1 spark *l_hand
            }
            """u8.ToArray());
        var scene = (await Open()).Preview!;
        var time = new ManualTime();
        var primary = new Md3Timeline(time);
        var secondary = new Md3Timeline(time);
        primary.Reset(3, scene.Clips[1]);
        secondary.Reset(3, scene.Clips[0]);
        var player = new MotionPlayback(scene, scene.Motion!);
        void Update()
        {
            primary.Tick();
            secondary.Tick();
            player.Update(primary, secondary, 0, scene.Vertices.Span, false);
        }
        Update();
        primary.Toggle();
        secondary.Toggle();
        Update();
        var first = Assert.Single(player.Active);
        Near(scene.ToDisplay(default), first.Placement.Translation);
        time.Milliseconds = 125;
        Update();
        Assert.Equal(3, player.Active.Count);
        var lower = player.Active.Single(b => b.Age.TotalMilliseconds == 25);
        Near(scene.ToDisplay(Vector3.UnitX + Vector3.UnitZ), lower.Placement.Translation);
        var upper = player.Active.Single(b => b.Age.TotalMilliseconds == 75);
        Near(scene.ToDisplay(-Vector3.UnitX - Vector3.UnitZ), upper.Placement.Translation);

        var busy = new MotionPlayback(scene, new([.. Enumerable.Repeat(scene.Motion!.Frames[0], 34)], []));
        busy.Update(primary, secondary, -1, scene.Vertices.Span, false);
        var toggled = new MotionPlayback(scene, scene.Motion!);
        toggled.Update(primary, secondary, -1, scene.Vertices.Span, false);
        toggled.Update(primary, secondary, 0, scene.Vertices.Span, false);
        Assert.Empty(toggled.Active);

        var session = new PreviewSession(scene.Vertices);
        session.SetModel(scene.Vertices, batches: scene.Batches);
        session.SetModelEffects(null, player);
        var frame = session.BuildFrame(240, 240);
        var bursts = frame.Material.Batches.ToArray().Skip(scene.Batches.Length).ToArray();
        Assert.Equal(3, bursts.Length);
        for (int i = 0; i < bursts.Length; i++)
        {
            Assert.Equal(player.Active[i].Age, frame.SampleTime - bursts[i].Start);
            var vertices = frame.Vertices.Slice(bursts[i].First, bursts[i].Count).ToArray();
            Near(player.Active[i].Placement.Translation, vertices.Aggregate(Vector3.Zero, (sum, v) => sum + v.Position) / vertices.Length);
        }

        time.Milliseconds = 305;
        Update();
        busy.Update(primary, secondary, -1, scene.Vertices.Span, false);
        Assert.True(busy.Truncated);
        busy.Update(primary, secondary, -1, scene.Vertices.Span, false);
        Assert.False(busy.Truncated);
        Assert.Equal(7, player.Active.Count); // second upper lap, then both tracks enter their loop together
        Assert.Equal(2, player.Active.Count(b => b.Age.TotalMilliseconds == 5));
        primary.Toggle();
        secondary.Toggle();
        var paused = player.Active.ToArray();
        time.Milliseconds += 900;
        Update();
        Assert.Equal(paused, player.Active);
        primary.Seek(1);
        secondary.Seek(1);
        Update();
        Assert.Empty(player.Active);
        primary.Toggle();
        secondary.Toggle();
        Update();
        Assert.Empty(player.Active);
    }

    [Fact]
    public async Task EventAndEffectWinnersUsePendingEditsWithoutChangingBytes()
    {
        var cfg = new GameFile("RUN AEV_EFFECT 0 wrong none\r\n"u8.ToArray(), "animevents.cfg", "z.pk3", null, 1);
        var effect = EffectFixtures.File("spark", Spark, "z.pk3", 2);
        _profile.AddFile(cfg);
        _profile.AddFile(effect);
        _profile.AddFile(new("BACK AEV_EFFECT 1 wrong none\n"u8.ToArray(), "animevents.cfg", "b.pk3", null, 3));
        cfg.ReplaceDocument(cfg.ParseText("// note\r\nrun  AEV_EFFECT 2 spark *l_hand\r\n"));
        effect.ReplaceDocument(EffectFixtures.File("spark", "Particle;{;life 700;}").Document);
        var before = cfg.ToBytes();
        var trigger = Assert.Single((await Open()).Preview!.Motion!.Frames);
        Assert.Equal(2, trigger.Event.Frame);
        Assert.Equal(new(700), trigger.Scene.Effect.Primitives[0].Life);
        Assert.Equal(before, cfg.ToBytes());
        Assert.True(cfg.HasPendingEdits);
        Assert.True(effect.HasPendingEdits);
    }

    [Fact]
    public async Task SoundsCueOnceForEveryForwardCrossingAndStaySilentInReverse()
    {
        Save("animevents.cfg", """
            RUN AEV_SOUND 0 sound/first.wav 0 0 0
            RUN AEV_SOUND 2 sound/step%d.wav 1 3 0
            BACK AEV_SOUND 1 sound/back.wav 0 0 0
            """u8.ToArray());
        var vm = await Open();
        var scene = vm.Preview!;
        Assert.Empty(scene.Motion!.Frames);
        Assert.True(vm.EventSounds.HasSounds);
        var run = scene.Clips.Single(c => c.Name == "RUN");
        SoundCue[] Play(AnimationClip clip, params int[] times)
        {
            var time = new ManualTime();
            var timeline = new Md3Timeline(time);
            timeline.Reset(3, clip);
            timeline.Loop = true;
            var player = new MotionPlayback(scene, scene.Motion!, time);
            var cues = new List<SoundCue>();
            void Update()
            {
                timeline.Tick();
                player.Update(timeline, new(), -1, scene.Vertices.Span, false);
                cues.AddRange(player.Cues);
            }
            Update();
            Assert.Empty(cues);
            timeline.Toggle();
            Update();
            foreach (int at in times) { time.Milliseconds = at; Update(); }
            int played = cues.Count;
            timeline.Seek(2);
            Update();
            timeline.Toggle();
            Update();
            Assert.Equal(played, cues.Count);
            return [.. cues];
        }
        // Ten frames a second, and laps repeat only the last two of three frames.
        var fine = Play(run, [.. Enumerable.Range(1, 95).Select(i => i * 10)]);
        var skipped = Play(run, 950);
        Assert.Equal(5, fine.Length);
        Assert.Equal(fine, skipped);
        Assert.Single(fine, c => c.Name == "sound/first.wav");
        Assert.All(fine, c => Assert.False(c.Reverse));
        Assert.All(Play(scene.Clips.Single(c => c.Name == "BACK"), 120), c => Assert.Equal(("sound/back.wav", true), (c.Name, c.Reverse)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplayingFinishedTrackFiresFirstFrameOnceWithoutReplayingSeeks(bool queue)
    {
        Save("animevents.cfg", "RUN AEV_EFFECT 0 spark none\n"u8.ToArray());
        var scene = (await Open()).Preview!;
        var time = new ManualTime();
        var primary = new Md3Timeline(time);
        var secondary = new Md3Timeline(time);
        var clip = scene.Clips.Single(c => c.Name == "RUN");
        if (queue) primary.SetQueue([clip], false);
        else
        {
            primary.Reset(3, clip);
            primary.Loop = false;
        }
        var player = new MotionPlayback(scene, scene.Motion!, time);
        void Update() => player.Update(primary, secondary, -1, scene.Vertices.Span, false);
        Update();
        primary.Toggle();
        Update();
        Assert.Single(player.Active);
        time.Milliseconds = 400;
        primary.Tick();
        Update();
        Assert.False(primary.IsPlaying);
        primary.Toggle();
        Update();
        Assert.Equal(TimeSpan.Zero, Assert.Single(player.Active).Age);
        time.Milliseconds += 10;
        primary.Tick();
        Update();
        Assert.Equal(TimeSpan.FromMilliseconds(10), Assert.Single(player.Active).Age);
        primary.Seek(0);
        Update();
        primary.Toggle();
        Update();
        Assert.Empty(player.Active);
    }

    [Fact]
    public async Task SplitReplayStartsBothTracksButScrubbingToZeroStaysSilent()
    {
        Save("animevents.cfg", """
            LOWEREVENTS {
              RUN AEV_EFFECT 0 spark *r_hand
            }
            UPPEREVENTS {
              BACK AEV_EFFECT 2 spark *l_hand
            }
            """u8.ToArray());
        var scene = (await Open()).Preview!;
        var time = new ManualTime();
        var primary = new Md3Timeline(time);
        var secondary = new Md3Timeline(time);
        primary.Reset(3, scene.Clips.Single(c => c.Name == "RUN"));
        primary.Loop = false;
        secondary.Reset(3, scene.Clips.Single(c => c.Name == "BACK"));
        var player = new MotionPlayback(scene, scene.Motion!, time);
        void Update() => player.Update(primary, secondary, 0, scene.Vertices.Span, false);
        primary.Seek(2);
        secondary.SeekTo(primary);
        Update();
        primary.Toggle();
        secondary.SeekTo(primary);
        secondary.Toggle();
        Update();
        Assert.Equal(2, player.Active.Count);
        Assert.All(player.Active, burst => Assert.Equal(TimeSpan.Zero, burst.Age));
        primary.Seek(0);
        secondary.SeekTo(primary);
        Update();
        primary.Toggle();
        secondary.Toggle();
        Update();
        Assert.Empty(player.Active);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LastFrameBurstFinishesOnceAndRespectsSuspension(bool runningChild)
    {
        Save("animevents.cfg", "RUN AEV_EFFECT 2 spark *r_hand\n"u8.ToArray());
        var scene = (await Open()).Preview!;
        var time = new ManualTime();
        var children = new AttachmentPlayback(time);
        if (runningChild)
        {
            Save("child.glm", Glm("rig", Mesh("child", default)));
            scene = scene.Attach(new AssetResolver(_profile), new Attachment(1, 0, "Right hand", "child.glm")
                { Playing = true }, TestContext.Current.CancellationToken);
            children.Configure(scene);
        }
        var vertices = scene.Vertices.ToArray();
        var timeline = new Md3Timeline(time);
        timeline.Reset(3, scene.Clips[1]);
        timeline.Loop = false;
        var player = new MotionPlayback(scene, scene.Motion!, time);
        void Update()
        {
            player.Tick(children.Running);
            timeline.Tick();
            children.Write(scene, timeline.Sample, scene.InitialBones, vertices);
            player.Update(timeline, new(), -1, vertices, false, children);
        }
        Update();
        timeline.Toggle();
        time.Milliseconds = 200;
        Update();
        Assert.False(timeline.IsRunning);
        Assert.Equal(runningChild, children.Running);
        Assert.Equal(TimeSpan.Zero, Assert.Single(player.Active).Age);
        Assert.True(player.Finishing);
        time.Milliseconds += 100;
        Update();
        player.Suspend(true);
        time.Milliseconds += 3000;
        player.Suspend(false);
        Update();
        Assert.Equal(100, Assert.Single(player.Active).Age.TotalMilliseconds);
        time.Milliseconds += 3000;
        Update();
        Assert.Empty(player.Active);
        Assert.False(player.Finishing);
    }

    [Fact]
    public void QueueCrossingsPreserveClipIdentityAndVisitEveryLapOnlyOnce()
    {
        var time = new ManualTime();
        var timeline = new Md3Timeline(time);
        var a = new AnimationClip("A", 1, 2, 0, 10);
        var b = new AnimationClip("B", 1, 2, -1, -20);
        timeline.SetQueue([a, b], true);
        var previous = timeline.Position;
        timeline.Toggle();
        time.Milliseconds = 600;
        timeline.Tick();
        var crossings = new List<Md3Timeline.Crossing>();
        timeline.Crossings(previous, crossings);
        Assert.Equal(new[] { 1, 2, 2, 1, 1, 2, 2, 1, 1 }, crossings.Select(c => c.Source).Reverse());
        Assert.Equal(new[] { a, a, b, b, a, a, b, b, a }, crossings.Select(c => c.Clip).Reverse());
        crossings.Clear();
        timeline.Crossings(timeline.Position, crossings);
        Assert.Empty(crossings);
    }

    [Fact]
    public void SweptBladeDetectsFastPassesAndWaitsForSeparation()
    {
        var up = new BladeSweep(new(0, 2, 0), new(2, 1, 0), 0);
        var down = new BladeSweep(new(4, -2, 0), new(6, -3, 0), 0);
        var hit = up.Contact(down)!.Value;
        Assert.Equal(.25, hit.Fraction);
        Assert.Null(down.Contact(up));
        Near(new(3, 0, 0), hit.Point);
        var resting = up with { Tip = new(2, 0, 0) };
        Assert.NotNull(up.Contact(resting));
        Assert.Null(resting.Contact(resting));
        Assert.Null(resting.Contact(up));
        Assert.Equal(0, resting.Contact(down)!.Value.Fraction);
        Assert.Null(up.Contact(default));
        Assert.NotNull(up.Contact(resting));
    }

    [Fact]
    public async Task EquippedStaffContactsAreIndependentPerHandAndDisabledBladesCannotFire()
    {
        _profile.AddFile(EffectFixtures.File("saber/saber_cut", Spark));
        _profile.AddFile(new("staff\n{\n saberModel hilt.glm\n numBlades 2\n saberLength 10\n}\n"u8.ToArray(),
            "ext_data/sabers/dual.sab", null, null, 0));
        Save("hilt.glm", Glm("static", Mesh("hilt", default), Tag("*blade1", default), Tag("*blade2", default, 180)));
        var vm = await Open();
        vm.Saber = Assert.Single(vm.SaberNames);
        foreach (string target in new[] { "Right hand", "Left hand" })
        {
            vm.ItemIndex = 0;
            vm.Mount = target;
            vm.EquipSaber();
            await vm.Loading;
        }
        vm.ContactEffect = "spark";
        await vm.Loading;
        var scene = vm.Preview!;
        var player = new MotionPlayback(scene, scene.Motion!);
        var pose = scene.Vertices.ToArray();
        var skeleton = new GlmAnimation.Player(scene.Glm!);
        var time = new ManualTime();
        var timeline = new Md3Timeline(time);
        timeline.Reset(3);
        void Update()
        {
            timeline.Tick();
            skeleton.WriteVertices(timeline.Sample, pose);
            player.Update(timeline, new(), -1, pose, false);
        }
        Update();
        timeline.Toggle();
        time.Milliseconds = 100;
        Update();
        Assert.Equal(4, player.Active.Count);
        Assert.Equal(2, player.Active.Count(b => b.Scene.Effect.Name == "spark"));
        Assert.Equal(2, player.Active.Count(b => b.Scene.Effect.Name == "saber/saber_cut"));
        Assert.All(player.Active, b => Assert.Equal(scene.ToDisplay(default).Y, b.Placement.Translation.Y, .001f));
        timeline.Toggle();
        time.Milliseconds = 200;
        Update();
        Assert.Equal(4, player.Active.Count);
        timeline.Seek(0);
        Update();
        Assert.Empty(player.Active);
        timeline.Toggle();
        time.Milliseconds += 300; // The same pose after a full loop hides both floor crossings.
        Update();
        Assert.Equal(4, player.Active.Count);
        time.Milliseconds += 100;
        Update();
        Assert.Equal(8, player.Active.Count);
        Assert.All(player.Active, burst => Assert.True(burst.Contact));
        var snapped = new MotionPlayback(scene, scene.Motion!);
        snapped.Update(timeline, new(), -1, pose, true);
        time.Milliseconds += 100;
        Update();
        snapped.Update(timeline, new(), -1, pose, true);
        Assert.Empty(snapped.Active);
        vm.FloorContacts = false;
        await vm.Loading;
        Assert.Equal("saber/saber_cut", Assert.Single(vm.Preview!.Motion!.Blades).Scene.Effect.Name);
        vm.ItemIndex = 1;
        vm.ContactEffect = "absent";
        await vm.Loading;
        Assert.Contains("Missing effect", vm.Preview!.Warnings);
        Assert.Null(vm.Preview.Motion);
        vm.ResetBlades();
        vm.Ignited = false;
        await vm.Loading;
        Assert.Null(vm.Preview!.Motion);
    }
}
