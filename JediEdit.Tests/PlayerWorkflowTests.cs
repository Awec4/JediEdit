using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Text.Json;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;
using static JediEdit.Tests.ModelFixtures;

namespace JediEdit.Tests;

public sealed class PlayerWorkflowTests : TempFolderTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private void Save(string path, byte[] data)
    {
        string target = Path.Combine(_dir, path);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllBytes(target + ".tmp", data);
        File.Move(target + ".tmp", target, true);
    }

    [Fact]
    public async Task SlotFollowsClassAliasesSkinPortraitAndBothHandsWithoutChangingTeam()
    {
        var profile = new GameProfile(new() { Kind = GameKind.MB2, GameDirectory = _dir });
        GameFile Add(string name, string text)
        {
            var file = new GameFile(Encoding.UTF8.GetBytes(text), name, null, null, 0);
            profile.AddFile(file);
            return file;
        }
        const string team = "Classes\n{\n Class1 scout\n Class2 guard\n}\nSubclassesForClass2\n{\n Subclass1 missing\n}\n";
        var file = Add("team.mbtc", team);
        Add("first.mbch","ClassInfo\n{\n name scout\n model hero\n skin blue\n saber1 test\n saber2 test\n}\n");
        Add("guard.mbch","ClassInfo\n{\n name second\n model hero\n skin lost\n saber1 other\n uishader custom\n}\n");
        Add("ext_data/sabers/sample.sab","test\n{\n saberModel hilt.glm\n}\n");
        Save("models/players/hero/model.glm",Glm("rig",Mesh("coat",default),Tag("*r_hand",Vector3.UnitX),Tag("*l_hand",-Vector3.UnitX)));
        Save("rig.gla",Gla((Turn(0),default)));
        Save("models/players/hero/model_blue.skin","coat,cloth\n"u8.ToArray());
        Save("models/players/hero/icon_blue.tga",[0,0,2,0,0,0,0,0,0,0,0,0,1,0,1,0,24,32,0,0,255]);
        Save("hilt.glm",Glm("static",Mesh("handle",default),Tag("*grip",Vector3.UnitX)));
        var vm = new ModelPreviewViewModel();
        vm.SetContext(profile,new GameEntry(file),active:true);
        await vm.Loading;
        Assert.Equal(3,vm.Variants.Length);
        Assert.Equal("models/players/hero/model.glm", vm.Path);
        Assert.Contains("icon_blue",vm.TeamReport);
        Assert.DoesNotContain("Missing",vm.TeamReport);
        Assert.Equal("cloth",vm.Preview!.Surfaces[0].Shader);
        var scene = vm.Preview;
        Assert.Equal(2,scene.Items.Length);
        var playback = new AttachmentPlayback();
        playback.Configure(scene);
        playback.Write(scene,default,scene.InitialBones,scene.Vertices.ToArray());
        string grips = playback.Grips("*grip");
        Assert.Equal(2,grips.Split(Environment.NewLine).Length);
        Assert.DoesNotContain("Missing",grips);
        Assert.Contains("Missing",playback.Grips("*unknown"));
        vm.Variant = vm.Variants[1];
        await vm.Loading;
        Assert.Equal("models/players/hero/model.glm", vm.Path);
        Assert.Contains("Missing skin",vm.TeamReport);
        Assert.Contains("Unresolved saber other",vm.TeamReport);
        Assert.Contains("custom",vm.TeamReport);
        Assert.Empty(vm.Preview!.Items);
        vm.Variant = vm.Variants[2];
        await vm.Loading;
        Assert.Null(vm.Preview);
        Assert.Contains("Unresolved class",vm.TeamReport);
        var second = Add("other.mbtc","Classes\n{\n Class1 guard\n}\n");
        vm.SetContext(profile,new GameEntry(second));
        await vm.Loading;
        Assert.Contains("guard",vm.TeamReport);
        vm.SetContext(profile,null);
        Assert.False(vm.HasTeam);
        Assert.Equal(team,file.CurrentText);
        Assert.All(profile.Files,f => Assert.False(f.HasPendingEdits));
    }

    [Fact]
    public async Task WatchedReloadKeepsLastPoseAndUnsavedEditorThroughFailureAndSwitch()
    {
        var profile = new GameProfile(new() { GameDirectory = _dir });
        var document = new GameFile("a 1\n"u8.ToArray(),"a.cfg",null,null,0);
        profile.AddFile(document);
        Save("actor.glm",Glm("rig",Mesh("before",default)));
        Save("rig.gla",Gla((Turn(0),default),(Turn(90),default)));
        var vm = new ModelPreviewViewModel();
        vm.SetContext(profile,null,active:true);
        vm.Path = "actor.glm";
        await vm.Loading;
        var original = vm.Preview;
        Assert.NotNull(original);
        vm.PoseIndex = 3;
        vm.Frame = 1;
        vm.WatchAssets = true;
        try
        {
            Save("actor.glm",[0]);
            vm.WatchChanged();
            await vm.Loading;
            Assert.Same(original,vm.Preview);
            Assert.Contains("Cannot preview",vm.Status);
            document.ReplaceDocument(document.ParseText("a 2\n"));
            Save("actor.glm",Glm("rig",Mesh("after",default)));
            vm.WatchChanged();
            Assert.True(vm.WatchConflict);
            vm.KeepPreview();
            Assert.Same(original,vm.Preview);
            vm.WatchChanged();
            vm.ReloadWatched();
            await vm.Loading;
            Assert.Equal("after",vm.Preview!.Surfaces[0].Name);
            Assert.Equal(1,vm.Frame);
            Assert.Equal("a 2\n",document.CurrentText);
            Assert.True(document.HasPendingEdits);
            vm.SetContext(new GameProfile(new()),null);
            Assert.False(vm.WatchAssets);
            Assert.False(vm.WatchConflict);
            Assert.Null(vm.Preview);
        }
        finally { vm.WatchAssets = false; }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChangingRendererDuringWatchedReloadKeepsNewAnimationAndRenderer(bool pendingEdits)
    {
        var profile = new GameProfile(new() { GameDirectory = _dir });
        Save("actor.glm", Glm("rig", Mesh("body", default)));
        Save("rig.gla", Gla((Turn(0), default), (Turn(90), default)));
        var vm = new ModelPreviewViewModel { PendingEditorChanges = () => pendingEdits };
        vm.SetContext(profile, null, active: true);
        vm.Path = "actor.glm";
        await vm.Loading;
        Assert.Equal(2, vm.Preview!.FrameCount);
        Assert.False(vm.Preview.IsLit);
        Save("rig.gla", Gla((Turn(0), default), (Turn(45), default), (Turn(90), default)));
        vm.WatchAssets = true;
        try
        {
            vm.WatchChanged();
            Assert.Equal(pendingEdits, vm.WatchConflict);
            if (pendingEdits) vm.ReloadWatched();
            var reload = vm.Loading;
            vm.Target = GameRenderer.Rend2;
            await Task.WhenAll(reload, vm.Loading);
            Assert.False(vm.WatchConflict);
            Assert.Equal(3, vm.Preview!.FrameCount);
            Assert.True(vm.Preview.IsLit);
        }
        finally { vm.WatchAssets = false; }
    }

    [Fact]
    public async Task ReloadEndingDuringATextureReloadKeepsTheNewModel()
    {
        var profile = new GameProfile(new() { GameDirectory = _dir });
        Save("actor.glm", Glm("rig", Mesh("body", default)));
        Save("rig.gla", Gla((Turn(0), default), (Turn(90), default)));
        var vm = new ModelPreviewViewModel();
        vm.SetContext(profile, null, active: true);
        vm.Path = "actor.glm";
        await vm.Loading;
        Assert.Equal(2, vm.Preview!.FrameCount);
        Save("rig.gla", Gla((Turn(0), default), (Turn(45), default), (Turn(90), default)));
        vm.WatchAssets = true;
        // Holding the texture cache stops ReloadTextures between its scene check and the material load.
        object gate = typeof(TextureLoader).GetField("_gate",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(profile.Textures)!;
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var holder = new Thread(() => { lock (gate) { held.Set(); release.Wait(); } }) { IsBackground = true };
        var textures = new Thread(vm.ReloadTextures) { IsBackground = true };
        try
        {
            holder.Start();
            held.Wait(Token);
            textures.Start();
            Assert.True(SpinWait.SpinUntil(() => textures.ThreadState.HasFlag(ThreadState.WaitSleepJoin), TimeSpan.FromSeconds(10)));
            vm.WatchChanged();
            await vm.Loading.WaitAsync(TimeSpan.FromSeconds(30), Token);
            Assert.Equal(3, vm.Preview!.FrameCount);
            release.Set();
            Assert.True(textures.Join(TimeSpan.FromSeconds(10)));
            await vm.Loading;
            Assert.Equal(3, vm.Preview!.FrameCount);
        }
        finally
        {
            release.Set();
            vm.WatchAssets = false;
        }
    }

    [Fact]
    public async Task ActiveClipFileDrivesTheQueueAndWatchedTextureReplacementsPreserveIt()
    {
        var profile = new GameProfile(new() { GameDirectory = _dir });
        Save("actor.glm",Glm("rig",Mesh("coat",default)));
        Save("rig.gla",Gla((Turn(0),default),(Turn(90),default)));
        Save("animation.cfg","BOTH_RUN1 1 1 0 15\nUNRELATED 0 2 0 10\nBOTH_STAND1 0 1 0 12\n"u8.ToArray());
        Save("model_helmet.skin","coat,cloth\n"u8.ToArray());
        void Cloth(byte red) => Save("cloth.tga",[0,0,2,0,0,0,0,0,0,0,0,0,1,0,1,0,24,32,0,0,red]);
        Cloth(120);
        var vm = new ModelPreviewViewModel();
        vm.SetContext(profile,null,active:true);
        vm.Path = "actor.glm";
        await vm.Loading;
        vm.Skin = "model_helmet.skin";
        await vm.Loading;
        Assert.Equal("icon_helmet.png", PlayerImages.PortraitName(vm.Preview!));
        vm.QueueTestClips();
        Assert.True(vm.PrimaryTrack.Active);
        Assert.Equal(new[] { 0,1 }, vm.PrimaryTrack.Queue.Select(c => c.Start));
        Assert.Contains("BOTH_WALK1 · unavailable",vm.TestClips);
        vm.WatchAssets = true;
        try
        {
            Cloth(210);
            vm.WatchChanged();
            await vm.Loading;
            var valid = vm.Preview!;
            Assert.Equal(210,valid.Atlas(0,default)!.Image.Rgba.Span[0]);
            Assert.True(vm.PrimaryTrack.Active);
            Assert.Equal("model_helmet.skin",vm.Skin);
            Save("cloth.tga",[1]);
            vm.WatchChanged();
            await vm.Loading;
            Assert.Same(valid,vm.Preview);
            Assert.True(vm.WatchConflict);
            vm.KeepPreview();
            Assert.False(vm.WatchConflict);
            Assert.Same(valid, vm.Preview);
            vm.WatchChanged();
            await vm.Loading;
            vm.ReloadWatched();
            await vm.Loading;
            Assert.False(vm.WatchConflict);
            Assert.NotSame(valid, vm.Preview);
            Assert.True(vm.Preview!.Atlas(0, default)!.Missing);
        }
        finally { vm.WatchAssets = false; }
    }

    [Fact]
    public async Task AtomicReplacementsCoalesceAndFreshArchiveInventoryFallsBackToPreviousWinner()
    {
        string path = Path.Combine(_dir,"actor.glm");
        var changed = new TaskCompletionSource<string[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        using (var watcher = new PlayerWatch([_dir],[],paths => changed.TrySetResult(paths)))
        {
            Save("actor.glm",[0]);
            Save("actor.glm",[1]);
            Assert.Equal(path,Assert.Single(await changed.Task.WaitAsync(TimeSpan.FromSeconds(5),Token)));
        }
        string Archive(string name, bool include)
        {
            var target = Path.Combine(_dir,name);
            using (var zip = ZipFile.Open(target + ".new",ZipArchiveMode.Create))
            {
                if (include)
                {
                    using var entry = zip.CreateEntry("part.glm").Open();
                    entry.Write(Glm("rig",Mesh(name,default)));
                }
            }
            File.Move(target + ".new", target, true);
            return target;
        }
        string a = Archive("a.pk3",true), z = Archive("z.pk3",true);
        var profile = new GameProfile(new() { Pk3Paths = { a,z } });
        async Task<string?> Winner() => new AssetResolver(await PlayerWatch.SnapshotAsync(profile,Token)).Resolve("part.glm")?.ArchivePath;
        Assert.Equal(z,await Winner());
        Archive("z.pk3",false);
        Assert.Equal(a,await Winner());
    }

    [Fact]
    public async Task WatchSnapshotsReuseTheLiveShaderIndexWithoutAddingSubscriptions()
    {
        var profile = new GameProfile(new());
        var shader = new GameFile("body { { map $whiteimage } }"u8.ToArray(), "shaders/demo.shader",
            null, Path.Combine(_dir, "demo.shader"), 0);
        profile.AddFile(shader);
        for (int i = 0; i < 4; i++)
        {
            var copy = await PlayerWatch.SnapshotAsync(profile, Token);
            Assert.Same(profile.Shaders, copy.Shaders);
            Assert.NotNull(copy.Shaders.Resolve("body"));
            Assert.NotSame(profile.Textures, copy.Textures);
            Assert.NotSame(profile.Assets, copy.Assets);
        }
        var current = await PlayerWatch.SnapshotAsync(profile, Token);
        var renamed = new GameFile("coat { { map $whiteimage } }"u8.ToArray(), shader.EntryPath, null, shader.LoosePath, 0);
        shader.ReplaceDocument(renamed.Document);
        Assert.Null(current.Shaders.Resolve("body"));
        Assert.NotNull(current.Shaders.Resolve("coat"));
    }

    [Fact]
    public async Task WatchedArchiveKeepsDiagnosticsWithDisplayedSceneAfterWatchStops()
    {
        string path = Path.Combine(_dir, "actor.pk3");
        void Pack(string texture)
        {
            using (var zip = ZipFile.Open(path + ".new", ZipArchiveMode.Create))
            {
                void Add(string name, byte[] data)
                {
                    using var stream = zip.CreateEntry(name).Open();
                    stream.Write(data);
                }
                Add("model.glm", Glm("rig", Mesh("body", default)));
                Add("rig.gla", Gla((Turn(0), default)));
                Add("model_default.skin", Encoding.UTF8.GetBytes($"body,{texture}\n"));
                Add(texture + ".tga", [0,0,2,0,0,0,0,0,0,0,0,0,1,0,1,0,24,32,0,0,120]);
                Add(texture + ".glm", Glm("rig", Mesh("body", default)));
            }
            File.Move(path + ".new", path, true);
        }
        Pack("before");
        var profile = new GameProfile(new());
        new FileService().LoadPk3(profile, path);
        var vm = new ModelPreviewViewModel();
        vm.SetContext(profile, null, active: true);
        vm.Path = "model.glm";
        await vm.Loading;
        vm.WatchAssets = true;
        try
        {
            vm.WatchChanged();
            await vm.Loading;
            vm.Active = false;
            Pack("intermediate");
            vm.Active = true;
            await vm.Loading;
            Assert.Contains("intermediate.glm", vm.Paths);
            vm.SetContext(profile, null, active: false);
            Pack("after");
            vm.SetContext(profile, null, active: true);
            await vm.Loading;
            Assert.Contains("after.glm", vm.Paths);
            Assert.DoesNotContain("intermediate.glm", vm.Paths);
            vm.SelectedNode = vm.Nodes[0];
            Assert.Contains("after.tga", vm.SurfaceDetails);
            Assert.DoesNotContain("missing", vm.SurfaceDetails);
            await vm.ValidateSkinAsync();
            Assert.Contains("0 issues", vm.SkinReport);
        }
        finally { vm.WatchAssets = false; }
        Assert.Contains("before.glm", vm.Paths);
        Assert.DoesNotContain("after.glm", vm.Paths);
        Assert.Contains("after.tga", vm.SurfaceDetails);
        await vm.ValidateSkinAsync();
        Assert.Contains("0 issues", vm.SkinReport);
        await vm.InspectPackageAsync();
        Assert.DoesNotContain("missing texture after", vm.PackageReport);
        var reports = (vm.PackageReport, vm.SkinReport);
        Assert.NotEmpty(reports.PackageReport);
        vm.Target = GameRenderer.Rend2;
        await vm.Loading;
        Assert.Equal(reports, (vm.PackageReport, vm.SkinReport));
        Assert.Contains("after.tga", vm.SurfaceDetails);
        Assert.False(vm.Preview!.Atlas(0, default)!.Missing);

        vm.Path = "after.glm";
        await vm.Loading;
        Assert.Null(vm.Preview);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MovingPopulatedDirectoryAcrossWatchBoundaryReloads(bool inbound)
    {
        var root = Directory.CreateDirectory(Path.Combine(_dir, "game")).FullName;
        string inside = Path.Combine(root, "player"), outside = Path.Combine(_dir, "player");
        string source = inbound ? outside : inside;
        Directory.CreateDirectory(source);
        File.WriteAllBytes(Path.Combine(source, "actor.glm"), Glm("rig", Mesh("body", default)));
        var changed = new TaskCompletionSource<string[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watcher = new PlayerWatch([root], [], paths => changed.TrySetResult(paths));
        Directory.Move(source, inbound ? inside : outside);
        Assert.Contains(inside, await changed.Task.WaitAsync(TimeSpan.FromSeconds(5), Token));
    }

    [Fact]
    public async Task DirectoryRenameRetriesFailedNotificationAndStopsOnDisposal()
    {
        var old = Directory.CreateDirectory(Path.Combine(_dir, "old")).FullName;
        string target = Path.Combine(_dir, "new");
        var delivered = new TaskCompletionSource<string[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        using var watcher = new PlayerWatch([_dir], [], paths =>
        {
            if (Interlocked.Increment(ref calls) == 1) throw new IOException("temporary failure");
            delivered.TrySetResult(paths);
        });
        Directory.Move(old, target);
        Assert.Contains(target, await delivered.Task.WaitAsync(TimeSpan.FromSeconds(5), Token));
        watcher.Queue("late.glm");
        watcher.Dispose();
        watcher.Queue("ignored.glm");
        await Task.Delay(400, Token);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task AsyncChecksPublishErrorsAndClearThemWhenTheSceneChanges()
    {
        var model = GlmReader.Read(Glm("../invalid", Mesh("body", default)), Token);
        var scene = ModelPreviewScene.Create(model, Token);
        var vm = new ModelPreviewViewModel((_, _, _) => Task.FromResult(scene with { Vertices = default }));
        vm.SetContext(new GameProfile(new()), null, active: true);
        vm.Path = "actor.glm";
        await vm.Loading;
        await vm.InspectPackageAsync();
        Assert.Contains("Cannot check package", vm.PackageReport);
        vm.ShowCracks = true;
        await vm.EdgeCheck;
        Assert.Contains("Cannot check edges", vm.Status);
        vm.Path = "";
        Assert.Empty(vm.PackageReport);
    }

    [Fact]
    public async Task SliderBurstReloadsOnceAndChangingModelsRemovesHandBeforeNotification()
    {
        int calls = 0;
        var scene = ModelPreviewScene.Create(GlmReader.Read(Glm("rig", Mesh("body", default)), Token), Token);
        var vm = new ModelPreviewViewModel((_, _, _) => { calls++; return Task.FromResult(scene); });
        vm.SetContext(new GameProfile(new()), null, active: true);
        vm.Path = "body.glm";
        vm.EquipmentPath = "saber.glm";
        vm.ItemIndex = 1;
        int before = calls;
        vm.BladeLength = 115;
        vm.BladeRed = 7;
        vm.BladeBlue = 84;
        Assert.Equal(before, calls);
        await vm.Loading;
        Assert.Equal(before + 1, calls);
        Assert.Equal(115, vm.BladeLength, .01);
        ModelPreviewViewModel.ItemChoice[]? notified = null;
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.ItemNames)) notified = vm.ItemNames; };
        vm.Path = "other.glm";
        Assert.Equal("Body", Assert.Single(notified!).Label);
        Assert.Equal(0, vm.ActiveItem!.Index);
    }

    [Theory]
    [InlineData("false")]
    [InlineData("0")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("\"\"")]
    public void OnlyAnOmittedStatusCanInferAPass(string status)
    {
        var checks = new[] { "spawn", "respawn", "movement", "weapon use", "damage", "death", "distance", "team changes" }
            .Select(pose => new { build = "sample", variant = "helmet", pose, expected = "ok", observed = "ok", evidence = "frame" });
        var json = JsonSerializer.Serialize(new
        {
            character = "ranger", target_build = "sample", integration = "standalone", reference_player = "base",
            assumptions = new[] { "boots" }, tool_versions = new[] { "editor" }, variants = new[] { "helmet" },
            inputs = new[] { new { file = "input", source = "original", allowed_use = "edit", visible_details = "hood" } },
            last_verified_stage = "movement", next_action = "finish", checks
        });
        Assert.True(PlayerNotes.Check(json).Complete);
        var invalid = json.Replace("\"pose\":\"spawn\"", $"\"pose\":\"spawn\",\"status\":{status}");
        var note = PlayerNotes.Check(invalid);
        Assert.False(note.Complete);
        Assert.NotEqual("passed", note.Matrix.Single(c => c.Pose == "spawn").Status);
        Assert.Contains(note.Problems, problem => problem.Contains("status"));
        using var output = new StringWriter();
        Assert.Equal(1, CommandLine.Run(["--player-notes", WriteText("run.json", invalid)], output));
    }

    [Fact]
    public void JsonNotesRejectWrongKindsDuplicatesAndOversizedBatches()
    {
        const string json = """{"character":"ranger","target_build":2026,"variants":[false,{}],"inputs":[{"file":1}],"checks":[true]}""";
        var note = PlayerNotes.Check(json);
        Assert.Contains("Missing target_build.", note.Problems);
        Assert.Contains("Missing or duplicate variant.", note.Problems);
        Assert.Contains("Missing input file.", note.Problems);
        Assert.Contains("Invalid check record.", note.Problems);
        Assert.Throws<InvalidDataException>(() => PlayerNotes.Check("""{"character":"a","character":"b"}"""));
        Assert.Throws<InvalidDataException>(() => PlayerNotes.Check("character: a\ncharacter: b"));
        Assert.Throws<InvalidDataException>(() => PlayerNotes.Check("inputs:\n  - file: a\n    file: b"));
        Assert.Throws<InvalidDataException>(() => PlayerNotes.Check(JsonSerializer.Serialize(new { variants = new int[65] })));
        var path = Path.Combine(_dir, "notes.json");
        File.WriteAllText(path, json, Encoding.Unicode);
        using var output = new StringWriter();
        Assert.Equal(1, CommandLine.Run(["--player-notes", path], output));
        Assert.Contains("Missing target_build.", output.ToString());
        Assert.Equal(2, CommandLine.Run(["--player-notes", .. Enumerable.Repeat(path, 33)], output));
        Assert.Contains("32 run notes", output.ToString());
        File.WriteAllText(path, JsonSerializer.Serialize(new { character = new string('a', 900000) }));
        Assert.Equal(2, CommandLine.Run(["--player-notes", .. Enumerable.Repeat(path, 5)], output));
        Assert.Contains("4 MiB", output.ToString());
    }

    [Fact]
    public void PreviewAllowsGlmPaddingButValidationRejectsItAndOverlappingGlaRanges()
    {
        byte[] padded = [.. Glm("rig", Mesh("body", default)), 0, 0];
        Assert.Contains(GlmReader.Read(padded, Token).Warnings, w => w.Contains("trailing"));
        Assert.Throws<InvalidDataException>(() => ModelValidation.ReadMesh("test.glm", padded, 0, Token));
        var rig = Gla((Turn(0), default));
        rig.AsSpan(92, 4).CopyTo(rig.AsSpan(80));
        Assert.Throws<InvalidDataException>(() => GlaReader.Read(rig, Token));
    }

    [Theory]
    [InlineData("\"team #1\"", "\"team #2\"")]
    [InlineData("'team #1'", "'team #2'")]
    public void QuotedYamlHashesCannotTurnAMismatchIntoAPass(string expected, string observed)
    {
        var note = PlayerNotes.Check($"""
            target_build: sample
            integration: standalone
            variants: [helmet]
            checks:
              - build: sample
                variant: helmet
                pose: spawn
                expected: {expected} # planned team
                observed: {observed} # actual team
                evidence: frame.png # screenshot
            """);
        var check = Assert.Single(note.Matrix, item => item.Pose == "spawn");
        Assert.Equal("review", check.Status);
        Assert.Equal("team #1", check.Expected);
        Assert.Equal("team #2", check.Observed);
        Assert.Equal("frame.png", check.Evidence);
    }

    [Fact]
    public async Task WatchedBoltRemovalRequiresAcceptanceAndUnreadableDataCannotReplaceTheScene()
    {
        var profile = new GameProfile(new() { GameDirectory = _dir });
        Save("actor.glm", Glm("rig", Mesh("body", default), Tag("*r_hand", default)));
        Save("rig.gla", Gla((Turn(0), default)));
        var vm = new ModelPreviewViewModel();
        vm.SetContext(profile, null, active: true);
        vm.Path = "actor.glm";
        await vm.Loading;
        var before = vm.Preview;
        vm.WatchAssets = true;
        try
        {
            vm.Active = false;
            Save("actor.glm", Glm("rig", Mesh("body", default)));
            vm.Active = true;
            await vm.Loading;
            Assert.True(vm.WatchConflict);
            Assert.Same(before, vm.Preview);
            vm.ReloadWatched();
            await vm.Loading;
            Assert.False(vm.WatchConflict);
            var accepted = vm.Preview;
            Assert.NotSame(before, accepted);
            Assert.Single(accepted!.GlmMesh!.Surfaces);
            Save("actor.glm", [0]);
            vm.ReloadWatched();
            await vm.Loading;
            Assert.Same(accepted, vm.Preview);
            Assert.Contains("Cannot preview", vm.Status);
        }
        finally { vm.WatchAssets = false; }
    }

    [Fact]
    public async Task WatchResumeWithoutSelectionRefreshesLooseChoicesAndNotifiesItemSkins()
    {
        var profile = new GameProfile(new() { GameDirectory = _dir });
        var vm = new ModelPreviewViewModel();
        vm.SetContext(profile, null, active: true);
        vm.WatchAssets = true;
        try
        {
            vm.Active = false;
            Save("models/new.glm", Glm("unused", Mesh("body", default)));
            Save("models/new.skin", "body,new\n"u8.ToArray());
            bool notified = false;
            vm.PropertyChanged += (_, e) => notified |= e.PropertyName == nameof(vm.ItemSkins) && vm.ItemSkins.Contains("models/new.skin");
            vm.Active = true;
            await vm.Loading;
            Assert.Contains("models/new.glm", vm.Paths);
            Assert.True(notified);
            Assert.Empty(profile.Assets.GetModelPaths());
        }
        finally { vm.WatchAssets = false; }
    }

    [Fact]
    public async Task SameMeshVariantDropsPartsAndLooseReportsStayInTheModelFolder()
    {
        var profile = new GameProfile(new() { GameDirectory = _dir });
        const string dir = "models/players/demo/";
        void Add(string name, byte[] bytes)
        {
            Save(name, bytes);
            profile.RegisterLooseAsset(Path.Combine(_dir, name));
        }
        Add(dir + "model.glm", Glm(dir + "rig", Mesh("body", default)));
        Add(dir + "rig.gla", Gla((Turn(0), default)));
        foreach (string color in new[] { "blue", "red", "custom" })
            Add(dir + $"model_{color}.skin", Encoding.UTF8.GetBytes($"body,{color}\n"));
        Add(dir + "extra/unrelated.skin", "wrong,unrelated\n"u8.ToArray());
        var file = new GameFile("ClassInfo\n{\n model demo\n skin blue\n skin_1 red\n}\n"u8.ToArray(),"demo.mbch",null,null,0);
        var vm = new ModelPreviewViewModel();
        vm.SetContext(profile, new GameEntry(file), active: true);
        await vm.Loading;
        Assert.Contains(dir + "model.glm", vm.Paths);
        Assert.Contains(dir + "model_custom.skin", vm.ItemSkins);
        vm.HeadSkin = dir + "model_custom.skin";
        vm.ApplyParts();
        await vm.Loading;
        Assert.Equal("custom", vm.Preview!.Surfaces[0].Shader);
        vm.Variant = vm.Variants[1];
        await vm.Loading;
        Assert.Equal("red", vm.Preview!.Surfaces[0].Shader);
        Assert.Empty(vm.HeadSkin);
        await vm.ValidateSkinsAsync();
        Assert.Contains("3 skin selections", vm.SkinReport);
        await vm.InspectPackageAsync();
        Assert.Contains("model_blue.skin", vm.PackageReport);
        Assert.DoesNotContain("unrelated", vm.PackageReport);
        var report = PlayerReport.Read(profile, AssetMember.Loose(Path.Combine(_dir, vm.Path), 0), false, Token);
        Assert.Equal(4, report.Skins.Count);
        Assert.Contains(report.Skins, s => s.Skin == dir + "model_red.skin");
        Add("root.glm", Glm(dir + "rig", Mesh("body", default)));
        var root = PlayerReport.Read(profile, AssetMember.Loose(Path.Combine(_dir, "root.glm"), 0), false, Token);
        Assert.Equal(SkinResolver.Embedded, Assert.Single(root.Skins).Skin);
        Assert.DoesNotContain(root.Issues, i => i.Code == "portrait.missing");
    }

    [Fact]
    public void RunNoteSeparatesBuildsModesAndVariantsAndFlagsMissingEvidence()
    {
        const string header = """
            character: ranger
            target_build: sample
            integration: standalone player
            reference_player: base
            variants: [helmet]
            inputs:
              - file: example
                source: original
                allowed_use: edit
                visible_details: hood
            assumptions: [boots]
            tool_versions: [tool 1]
            last_verified_stage: movement
            next_action: check class
            checks:
            """;
        string text = header + string.Concat(new[] { "spawn","respawn","movement","weapon use","damage","death","distance","team changes" }
            .Select(pose => $"\n  - build: sample\n    variant: helmet\n    pose: {pose}\n    integration: standalone\n    expected: ok\n    observed: ok\n    evidence: frame"));
        var passed = WriteText("standalone.yaml",text);
        Assert.True(PlayerNotes.Check(text).Complete);
        Assert.True(PlayerNotes.Check(text.Replace("assumptions: [boots]", "assumptions:\n  - note: boots are optional")).Complete);
        Assert.Equal("ranger", PlayerNotes.Check("\uFEFF\t\f\v{ \"character\": \"ranger\" }").Character);
        var fa = WriteText("class.yaml",text.Replace("standalone player","FA class").Replace("[helmet]","[helmet, hood]"));
        using var output = new StringWriter();
        Assert.Equal(1,CommandLine.Run(["--player-notes",passed,fa],output));
        var runs = JsonDocument.Parse(output.ToString()).RootElement.GetProperty("runs");
        Assert.True(runs[0].GetProperty("complete").GetBoolean());
        var matrix = runs[1].GetProperty("matrix");
        Assert.Equal(16,matrix.GetArrayLength());
        Assert.All(matrix.EnumerateArray(),item => Assert.Equal("untested",item.GetProperty("status").GetString()));
        Assert.All(PlayerNotes.Check(text.Replace("target_build: sample","target_build: later")).Matrix,
            item => Assert.Equal("untested",item.Status));
        Assert.Contains(PlayerNotes.Check(text.Replace("evidence: frame","evidence:")).Problems,p => p.Contains("evidence"));
        Assert.False(PlayerNotes.Check(text.Replace("evidence: frame","status: skipped")).Complete);
        Assert.Contains("before rigging",PlayerNotes.Check(text.Replace("target_build: sample","target_build: unknown")
            .Replace("next_action: check class","next_action:")).NextAction);
    }
}
