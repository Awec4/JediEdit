using System.Numerics;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed partial class AssetAuthoringTests
{
    private static byte[] Clip() => ModelFixtures.Gla((Quaternion.Identity, Vector3.Zero),
        (ModelFixtures.Turn(90), Vector3.UnitX));

    [Fact]
    public void MeasuresImageAndAnimationAndRetainsTruncatedSizes()
    {
        byte[] png = GameImageDecoder.EncodePng(4, 8, new byte[128]);
        Pack("media.pk3", ("a.png", png), ("b.gla", Clip()), ("c.gla", Clip()[..24]), ("d.png", png[..12]));
        var reports = new StatisticsInventory(_profile, Token).Select().Files.Select(f => AssetStatistics.Measure(f, Token))
            .ToDictionary(r => r.File.Member.GamePath);
        Assert.Equal([4L, 8L, 32L], reports["a.png"].Metrics.Skip(2).Select(m => m.Value));
        Assert.Equal([2L, 1L], reports["b.gla"].Metrics.Skip(2).Select(m => m.Value));
        foreach (var broken in new[] { reports["c.gla"], reports["d.png"] })
        {
            Assert.NotEmpty(broken.Issues);
            Assert.Equal(broken.File.Member.Size, broken.Metrics.First().Value);
            Assert.All(broken.Metrics, m => Assert.Equal(MeasurementUnit.Bytes, m.Unit));
        }
    }

    [Fact]
    public void SoundStatisticsReportDurationAndFormat()
    {
        byte[] wav = SoundSamplesTests.Wav(22_050, 1, 16, SoundSamplesTests.Pcm16(new short[3]));
        byte[] overlong = [.. wav];
        overlong.AsSpan(40, 4).Fill(0x7f);
        string source = Pack("sounds.pk3", ("a.wav", wav), ("b.mp3", SoundSamplesTests.VariableMp3), ("c.wav", wav[..30]),
            ("d.wav", SoundSamplesTests.Wav(8_000, 1, 16, [])), ("e.mp3", new byte[500]), ("f.wav", overlong));
        byte[] before = File.ReadAllBytes(source);
        var selection = new StatisticsInventory(_profile, Token).Select();
        var reports = selection.Files.ToDictionary(f => f.Member.GamePath, f => AssetStatistics.Measure(f, Token));
        decimal[] Sound(string name) => reports[name].Metrics.Where(m => m.Unit != MeasurementUnit.Bytes).Select(m => m.Value).ToArray();
        Assert.Equal([1m, 22_050m, 0.000136m], Sound("a.wav"));
        Assert.Equal([2m, 44_100m, 0.25m], Sound("b.mp3"));
        Assert.Equal([1m, 22_050m, 0.000136m], Sound("f.wav"));
        Assert.Equal([MeasurementUnit.Channels, MeasurementUnit.Hertz, MeasurementUnit.Seconds],
            reports["b.mp3"].Metrics.TakeLast(3).Select(m => m.Unit));
        // Files without audio keep their size and never get a made-up duration.
        Assert.Empty(Sound("c.wav"));
        Assert.Empty(Sound("e.mp3"));
        foreach (string name in new[] { "c.wav", "d.wav", "e.mp3" })
        {
            Assert.NotEmpty(reports[name].Issues);
            Assert.DoesNotContain(reports[name].Metrics, m => m.Name == "duration");
            Assert.Equal(reports[name].File.Member.Size, reports[name].Metrics[0].Value);
        }

        var valid = selection with { Files = selection.Files.Where(f => f.Member.GamePath is "a.wav" or "b.mp3").ToArray() };
        var run = AssetStatistics.Run(_profile, valid, "sounds", [], new("", 95, 1), Token);
        string path = Path.Combine(_dir, "sounds.json");
        StatisticsBaseline.Create("Sounds", GameKind.JA, "1", run).Save(path);
        Assert.Contains(StatisticsBaseline.Load(path).Rows, r => r is { Kind: "population", Metric: "duration", Summary.Median: 0.25m });
        Assert.Equal(before, File.ReadAllBytes(source));
    }

    [Fact]
    public void RanksEachLevelAndComparesToHighestDetailOnly()
    {
        var levels = AssetStatistics.Measure(new(Loose("a.glm", ModelFixtures.TwoLevels()), true), Token);
        Assert.Equal([0, 1, 2, 0, 2, 1], levels.Surfaces.Select(s => s.Index));
        Assert.Equal([0, 0, 0, 1, 1, 1], levels.Surfaces.Select(s => s.Level));
        Assert.Equal(0m, Assert.Single(levels.Savings).VerticesPercent);
        Assert.Equal(100m / 3m, levels.Savings[0].TrianglesPercent);
        var single = AssetStatistics.Measure(new(Loose("a.md3", Md3ReaderTests.Fixture()), true), Token);
        Assert.Empty(single.Savings);
        Assert.Equal(60m, AssetStatistics.Savings(100, 40));
        Assert.Equal(-50m, AssetStatistics.Savings(100, 150));
        Assert.Null(AssetStatistics.Savings(0, 0));
    }

    [Fact]
    public void PeerRanksExcludeAllCandidatesOtherRolesMissingMetricsAndLowerLevels()
    {
        var member = Loose("a.glm", []);
        AssetMeasurements Sample(int i, int triangles, string role = "player") =>
            new(new(member with { Source = $"peer{i}.glm" }, true),
                [new("triangles", MeasurementUnit.Triangles, triangles, MeasurementScope.Level, 0),
                 new("vertices", MeasurementUnit.Vertices, 0, MeasurementScope.Level, 0),
                 new("triangles", MeasurementUnit.Triangles, 999, MeasurementScope.Level, 1)], []) { Role = role };
        var candidates = new[] { Sample(21, 19), Sample(22, 20) };
        AssetMeasurements[] peers = [.. Enumerable.Range(1, 20).Select(i => Sample(i, i)), .. candidates,
            Sample(23, 900, "weapon"), Sample(24, 999) with { Metrics = [] }, Sample(1, 300)];
        var result = AssetStatistics.Compare(peers, candidates);
        Assert.Equal(new PeerSummary(20, 10.5m, 18, 19, 20, 19), result[0].Metrics[0].Summary);
        Assert.Equal(ComparisonResult.WithinGuideline, result[0].Result);
        Assert.Equal(ComparisonResult.AboveGuideline, result[1].Result);
        Assert.Equal(2, result[1].Metrics.Count);
        Assert.Equal(ComparisonResult.WithinGuideline, result[1].Metrics[1].Result);
        Assert.Equal(0, result[1].Metrics[1].Summary!.Maximum);
        Assert.Equal(ComparisonResult.Inconclusive, AssetStatistics.Compare(peers[..19], candidates)[0].Result);
        Assert.Equal(ComparisonResult.AboveGuideline, AssetStatistics.Compare(peers[..19], candidates, 19, 90)[0].Result);
        Assert.Null(AssetStatistics.Compare([], candidates)[0].Metrics[0].Summary);
        var partial = AssetStatistics.Compare(peers, candidates, coverageIssues: ["Missing package"])[1];
        Assert.Equal(ComparisonResult.Inconclusive, partial.Result);
        Assert.Equal(20, partial.Metrics[0].Summary!.Count);
        Assert.Equal(3, AssetStatistics.Compare(peers, candidates, allLevels: true)[0].Metrics.Count);
    }

    [Fact]
    public void PackageTotalsCountOnlyUniqueVisibleTextureWinnersAndExcludePartialPeers()
    {
        byte[] mesh = ModelFixtures.Glm("models/test/rig", ModelFixtures.Mesh("body", default),
            ModelFixtures.Mesh("beard", Vector3.UnitX), ModelFixtures.Mesh("helmet", Vector3.UnitZ));
        byte[] skin = "body,gfx/shared\nbeard,gfx/shared\nhelmet,*off\n"u8.ToArray();
        Pack("a.pk3", ("models/player.glm", mesh), ("models/test.skin", skin),
            ("models/bad.skin", "body,gfx/lost\nbeard,gfx/shared\nhelmet,*off\n"u8.ToArray()),
            ("shaders/test.shader", "gfx/lost\n{\n {\n map gfx/missing.png\n }\n}\n"u8.ToArray()),
            ("gfx/shared.png", [0]));
        byte[] image = GameImageDecoder.EncodePng(4, 8, new byte[128]);
        string winner = Pack("z.pk3", ("gfx/shared.png", image));
        var file = new StatisticsInventory(_profile, Token).Select().Files.Single(f => f.Member.GamePath.EndsWith(".glm"));
        var full = AssetStatistics.MeasurePackage(_profile, file, "models/test.skin", Token);
        Assert.Empty(full.Issues);
        Assert.Equal(3, full.Package!.Files.Count);
        Assert.Contains(full.Package.Files, m => m.Source == winner);
        Assert.Equal(mesh.Length + skin.Length + image.Length, full.Package.TotalBytes);
        var partial = AssetStatistics.MeasurePackage(_profile, file, "models/bad.skin", Token);
        Assert.False(partial.Package!.Complete);
        Assert.Contains(partial.Package.Unresolved, path => path.Contains("gfx/missing"));
        var candidate = full with { File = new(file.Member with { Source = "other.pk3" }, true) };
        var comparison = AssetStatistics.Compare([partial], [candidate], minimum: 1).Single();
        Assert.Null(Assert.Single(comparison.Metrics, m => m.Metric.Scope == MeasurementScope.Package).Summary);
    }

    [Fact]
    public async Task UsageExplainsDerivedVoicesModuleFormatsExclusionsAndUnmatchedPaths()
    {
        _profile.Settings.Kind = GameKind.SWGL;
        Pack("usage.pk3", ("scripts/scene.ibi", "sound/chars/jaden_male/line.wav\0"u8.ToArray()),
            ("sound/chr_f/jaden_fmle/line.mp3", []), ("custom.dll", "gfx/icon%i\0"u8.ToArray()),
            ("gfx/icon2.png", []), ("other/icon2.png", []), ("ext_data/a.itm", []),
            ("effects/blaster/droid_impact.efx", []));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        await browser.FindUnusedAsync(Token);
        Assert.Contains(browser.Rows, r => r.GamePath == "other/icon2.png");
        browser.UnusedOnly = false;
        AssetExplanation Explain(string path) => browser.ExplainUsage(browser.Rows.Single(r => r.GamePath == path));
        string voice = Assert.Single(Explain("sound/chr_f/jaden_fmle/line.mp3").Uses);
        Assert.Contains("usage.pk3", voice);
        Assert.Contains("scripts/scene.ibi", voice);
        Assert.Contains("sound/chars/jaden_male/line.wav", voice);
        Assert.Contains("sound/chars/jaden_fmle/line → sound/chr_f/jaden_fmle/line", voice);
        string registration = Assert.Single(Explain("gfx/icon2.png").Uses);
        Assert.Contains("custom.dll", registration);
        Assert.Contains("gfx/icon%i", registration);
        Assert.Empty(Explain("other/icon2.png").Uses);
        Assert.Contains(Explain("effects/blaster/droid_impact.efx").Uses, use => use.Contains("Built-in OpenJK"));
        var excluded = Explain("ext_data/a.itm");
        Assert.Empty(excluded.Uses);
        Assert.Single(excluded.Exclusions);
    }

    [Fact]
    public async Task RenameChecksEachOccurrenceAndKeepsTextUndoIndependent()
    {
        byte[] original = "blade\r\n{\r\n  soundOn \"sound\\a\\on.wav\"\r\n soundOn sound/a/on.wav\r\n soundLoop sound/b/on.wav\r\n}\r\n"u8.ToArray();
        string source = Pack("rename.pk3", ("a.sab", original), ("sound/a/on.wav", []), ("sound/b/on.wav", []));
        Pack("external.pk3", ("b.sab", original));
        var browser = new AssetBrowserViewModel(_profile, templates: TestApp.Templates());
        await browser.LoadAsync(Token);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "sound/a/on.wav");
        browser.RenameOrMove("sound/new/start.wav");
        var review = await browser.ReviewReferencesAsync(Token);
        Assert.Equal(4, review.Items.Count);
        Assert.All(review.Items.Where(i => i.Hit.Source.Source != source), i => Assert.False(i.Editable));
        var selected = review.Items.First(i => i.Editable);
        selected.Accepted = true;
        var file = selected.Hit.File;
        var before = file.CurrentText;
        browser.ApplyReferences(review);
        Assert.Equal(before.Replace(@"sound\a\on.wav", @"sound\new\start.wav"), file.CurrentText);
        Assert.False(_profile.Files.Single(f => f.EntryPath == "b.sab").HasPendingEdits);
        Assert.Equal(2, browser.Review(Path.Combine(_dir, "new.pk3")).Saved.Rows.Count);
        Assert.True(browser.CanUndoReferences);
        Assert.Throws<InvalidOperationException>(() => browser.ApplyReferences(review));
        browser.Revert();
        Assert.Contains("remain", browser.Status);
        Assert.True(file.HasPendingEdits);
        browser.UndoReferences();
        Assert.False(file.HasPendingEdits);
        Assert.Equal(original, file.ToBytes());
    }

    [Fact]
    public async Task RenameRechecksWinnersAndRevisionsBeforeChangingAnyFile()
    {
        var text = "blade\n{\n soundOn sound/a/on.wav\n}\n"u8.ToArray();
        Pack("a.pk3", ("a.sab", text), ("b.sab", text), ("sound/a/on.wav", []));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "sound/a/on.wav");
        browser.RenameOrMove("sound/a/moved.wav");
        var review = await browser.ReviewReferencesAsync(Token);
        foreach (var item in review.Items) item.Accepted = true;
        var changed = review.Items.Last().Hit.File;
        changed.ReplaceDocument(changed.ParseText(changed.CurrentText + "// modified\n"));
        Assert.Throws<InvalidOperationException>(() => browser.ApplyReferences(review));
        Assert.False(review.Items[0].Hit.File.HasPendingEdits);
        review = await browser.ReviewReferencesAsync(Token);
        foreach (var item in review.Items) item.Accepted = true;
        Pack("z.pk3", ("sound/a/on.wav", []));
        Assert.Throws<InvalidOperationException>(() => browser.ApplyReferences(review));
        Assert.False(review.Items[0].Hit.File.HasPendingEdits);
    }

    [Fact]
    public async Task PositionsStayLocalToSelectedIndicesLevelAndRevisionAcrossTwoPoses()
    {
        byte[] original = ModelFixtures.TwoLevels();
        var model = GlmReader.Read(original, Token);
        var beard = model.Surfaces[0];
        int start = beard.VertexOffset + 12;
        original.AsSpan(start, 12).CopyTo(original.AsSpan(start + 32));
        Pack("p.pk3", ("models/player.glm", original), ("models/test/rig.gla", Clip()));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        var row = browser.Selected = browser.Rows.Single(r => r.GamePath.EndsWith(".glm"));
        var editor = await browser.EditPositionsAsync(Token);
        Assert.Null(editor.Warning);
        Assert.Equal(1, editor.LastFrame);
        editor.Pick(0);
        Assert.Equal("0, 1, 2", editor.Indices);
        editor.Indices = "0";
        editor.Move(Vector3.UnitX);
        editor.Level = 1;
        Assert.Equal(0, editor.Level);
        foreach (int frame in new[] { 0, 1 })
        {
            editor.Frame = frame;
            var bones = editor.Preview!.InitialBones!;
            var moved = editor.Preview.GlmMesh!.Surfaces[0];
            Assert.Equal(Vector3.Zero, moved.Vertices[1].Position);
            Assert.Equal(Vector3.Transform(Vector3.UnitX, bones[0]), SkeletalPose.Skin(moved, 0, bones).Position);
        }
        editor.Stage();
        byte[] Read() => SaveService.ReadMember(row.Member, row.Change?.Payload, AssetResolver.MaxAssetBytes, Token);
        byte[] expected = (byte[])original.Clone();
        BitConverter.GetBytes(1f).CopyTo(expected, start);
        Assert.Equal(expected, Read());
        browser.UndoAsset();
        Assert.Equal(original, Read());
        browser.RedoAsset();
        var edit = new GlmPositionEdit(row.GamePath, Read(), Token);
        edit.SelectLevel(1);
        var bolt = Assert.Single(edit.Mesh.Surfaces, s => s.IsBolt);
        Assert.Equal("*r_hand", bolt.Name);
        var before = edit.Bytes.ToArray();
        var error = Assert.Throws<InvalidOperationException>(() =>
            edit.Move(edit.Mesh.Surfaces.IndexOf(bolt), [0], Vector3.UnitY));
        Assert.Contains("Bolt surfaces", error.Message);
        Assert.Equal(before, edit.Bytes);
        Assert.Throws<InvalidOperationException>(() => edit.Move(0, [0, 10], Vector3.UnitY));
        Assert.False(edit.Changed);
        edit.Move(0, [0, 1], Vector3.UnitY);
        Assert.Equal(1, edit.Mesh.Surfaces[0].Vertices[1].Position.Y);
        edit.Reset();
        Assert.Equal(expected, edit.Bytes);
    }

    [Fact]
    public async Task MapPickerPrefersEntityFileGroupsTargetsAndLeavesSiegeBytesUntouched()
    {
        var original = "roundbegin_target \"unknown | Do | other\"\r\n"u8.ToArray();
        Pack("a.pk3", ("maps/test.siege", original), ("maps/test.bsp", Map()),
            ("maps/test.ent", "{ targetname Door classname gate } { targetname door classname switch } { targetname \"\" }"u8.ToArray()));
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(_profile);
        await vm.TrySelectRowAsync(vm.Rows.First(r => r.Entry.File.Extension == ".siege"));
        await vm.MapTargetsLoaded;
        var field = vm.Form!.AllTabs.SelectMany(t => t.TabFields).OfType<RefFieldViewModel>()
            .First(f => f.FieldTemplate.RefKind == "mapTarget");
        Assert.Equal("Door", Assert.Single(field.Suggestions));
        Assert.Contains("2 · gate, switch", field.Targets!.Labels["door"]);
        Assert.Contains("test.ent", field.Targets.Hint);
        Assert.Null(AssetReferences.KindOf(field.FieldTemplate));
        Assert.Equal("unknown | Door | other", MapTargets.Complete("unknown | Do | other", 12, "Door"));
        var siege = _profile.Files.Single(f => f.Extension == ".siege");
        Assert.False(siege.HasPendingEdits);
        Assert.Equal(original, siege.ToBytes());
        Assert.Same(field.Targets, _profile.MapTargets.Read(_profile, siege.EntryPath, Token));
    }

    [Fact]
    public void MapPickerChecksLoosePriorityFallbackMissingCorruptAndChangedSources()
    {
        var lump = "{ targetname fallback }\0"u8.ToArray();
        var bsp = Map(length: lump.Length);
        lump.CopyTo(bsp, 160);
        Pack("base/a.pk3", ("maps/a.bsp", bsp), ("maps/b.bsp", Map(1)), ("maps/c.bsp", Map()[..12]),
            ("maps/d.ent", "{ targetname archive }"u8.ToArray()));
        Pack("base/b.pk3", ("maps/truncated.ent", "{ targetname ok } { targetname lost"u8.ToArray()));
        Assert.Throws<InvalidDataException>(() => Read("truncated"));
        string path = WriteText("MBII/maps/d.ent", "{ targetname loose }");
        _profile.RegisterLooseAsset(path);
        MapTargets Read(string name) => _profile.MapTargets.Read(_profile, name + ".siege", Token);
        Assert.Contains("fallback", Read("a").Labels.Keys);
        Assert.Contains("loose", Read("d").Labels.Keys);
        Assert.Throws<InvalidDataException>(() => Read("b"));
        Assert.Throws<EndOfStreamException>(() => Read("c"));
        Assert.Contains("No map", Read("missing").Hint);
        File.AppendAllText(path, " ");
        _profile.MapTargets.AfterReadForTests = () => File.AppendAllText(path, " ");
        Assert.Throws<IOException>(() => Read("d"));
    }
}
