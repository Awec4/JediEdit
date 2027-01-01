using System.IO.Compression;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class AssetReferenceTests : TempFolderTests
{
    private readonly MainViewModel _vm = TestApp.CreateViewModel();

    private EntryRowViewModel Row(string name) => _vm.Rows.Single(r => r.Entry.DisplayName.StartsWith(name));

    private async Task<string[]> ReferencesToAsync(string name)
    {
        Assert.True(await _vm.TrySelectRowAsync(Row(name)));
        _vm.ReferencesActive = true;
        await _vm.ReferenceSearch;
        return _vm.ReferenceItems.Select(i => $"{i.Row.Entry.DisplayName}: {i.Fields}").ToArray();
    }

    private static AssetReference[] Parse(string key, string value, string kind, params (string Key, string Value)[] siblings) =>
        AssetReferences.Parse(new FieldTemplate { Field = key, RefKind = kind }, key, value,
            k => siblings.FirstOrDefault(s => s.Key.Equals(k, StringComparison.OrdinalIgnoreCase)).Value).ToArray();

    [Fact]
    public async Task ReferenceNavigation_SelectsEachValueAndRefreshesBeforeMoving()
    {
        const string text = "ClassInfo\r\n{\r\n\tname One\r\n\tsaber1 \"hilt\"\r\n\tsaber2 HILT\r\n}\r\n";
        string path = WriteText("one.mbch", "\uFEFF" + text);
        _vm.Open(WriteText("a.sab", "hilt\n{\n}\n"), path);
        await ReferencesToAsync("hilt");
        var items = _vm.ReferenceItems;
        var matches = Assert.Single(items).Occurrences;
        Assert.Equal(2, matches.Count);
        await _vm.NavigateReferenceAsync(0, matches[0]);
        Assert.Same(items, _vm.ReferenceItems);
        Assert.Equal("hilt", Selected());
        Assert.Contains("1 of 2", _vm.Announcement);
        await _vm.NavigateReferenceAsync(1);
        Assert.Equal("HILT", Selected());
        Assert.Contains("2 of 2", _vm.Announcement);
        Assert.Equal(File.ReadAllBytes(path), _vm.SelectedRow!.Entry.File.ToBytes());
        Assert.False(_vm.HasUnsavedChanges);

        _vm.Editor.Text = "// inserted\r\n" + text;
        await _vm.NavigateReferenceAsync(-1);
        Assert.Equal("hilt", Selected());
        Assert.Equal(_vm.Editor.Text.IndexOf("hilt", StringComparison.Ordinal), _vm.SelectedRawOffset);
        var beforeRefresh = _vm.ReferenceItems;
        bool retained = false;
        _vm.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(MainViewModel.ReferenceSummary) &&
                _vm.ReferenceSummary.StartsWith("Outdated", StringComparison.Ordinal))
                retained = ReferenceEquals(beforeRefresh, _vm.ReferenceItems) &&
                    _vm.ReferencePosition == _vm.ReferenceSummary;
        };
        _vm.ApplyEditorText(text.Replace("HILT", "other"));
        Assert.True(retained);
        await _vm.NavigateReferenceAsync(1);
        Assert.Equal("1 of 1", _vm.ReferencePosition);
        Assert.Equal("hilt", Selected());
        _vm.Editor.Text = text.Replace("hilt", "other").Replace("HILT", "other");
        await _vm.NavigateReferenceAsync(1);
        Assert.Empty(_vm.ReferenceItems);
        Assert.Contains("no longer available", _vm.Announcement);
        await _vm.BackToReferencesAsync();
        Assert.Same(Row("hilt"), _vm.SelectedRow);
        Assert.False(_vm.FollowingReferences);
        Assert.Contains("References to", _vm.Announcement);

        string Selected() => _vm.Editor.Text!.Substring(_vm.SelectedRawOffset, _vm.SelectedRawLength);
    }

    [Fact]
    public async Task ReferenceNavigation_UsesTheOwningAttackAndRejectsStaleResults()
    {
        const string text = "{\n weaponclass gun\n attackDefinition main\n {\n  muzzleEffect test/flash\n }\n" +
            " attackDefinition alt\n {\n  muzzleEffect test/flash\n }\n}\n";
        _vm.Open(WriteText("effects/test/flash.efx", "Particle\n{\n}\n"), WriteText("gun.wpn", text));
        await ReferencesToAsync("flash");
        var matches = Assert.Single(_vm.ReferenceItems).Occurrences;
        Assert.Equal(2, matches.Count);
        var jumps = new List<FieldViewModel?>();
        _vm.ReferenceNavigationRequested += (_, field) => jumps.Add(field);
        foreach (var match in matches)
        {
            await _vm.NavigateReferenceAsync(0, match);
            var block = Assert.IsType<FormBlockViewModel>(_vm.Form!.SelectedTab);
            Assert.Equal(match.Number == 1 ? "Main Attack" : "Alt Attack", block.Title);
            Assert.Same(block.Fields.Single(f => f.Key == "muzzleEffect"), jumps.Last());
        }
        Assert.False(_vm.HasUnsavedChanges);
        _vm.Editor.Text = text.Remove(text.LastIndexOf("test/flash", StringComparison.Ordinal), 10);
        await _vm.NavigateReferenceAsync(0, matches[1]);
        Assert.Contains("no longer available", _vm.Announcement);
        Assert.Equal(2, jumps.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReferenceNavigation_LeavesUnfinishedFormInputAlone(bool rejected)
    {
        const string text = "ClassInfo\n{\n name One\n saber1 hilt\n saber2 hilt\n}\n";
        _vm.Open(WriteText("a.sab", "hilt\n{\n}\n"), WriteText("one.mbch", text));
        await ReferencesToAsync("hilt");
        await _vm.NavigateReferenceAsync(1);
        var form = _vm.Form!;
        var field = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "saber1");
        if (rejected) field.SetInputError("Incomplete");
        else field.Value = "draft";
        await _vm.NavigateReferenceAsync(1);
        await _vm.BackToReferencesAsync();
        Assert.Same(form, _vm.Form);
        Assert.Equal("1 of 2", _vm.ReferencePosition);
        Assert.Equal(rejected, field.IsRejected);
        Assert.Equal(rejected ? "hilt" : "draft", field.Value);
        Assert.Equal(text, _vm.Editor.Text);
        Assert.False(_vm.HasUnsavedChanges);
    }

    [Fact]
    public async Task ReferenceNavigation_WrapsAcrossRowsAndEndsOnIndependentSelection()
    {
        _vm.Open(WriteText("a.sab", "hilt\n{\n}\nother\n{\n}\n"),
            WriteText("one.mbch", "ClassInfo\n{\n\tname One\n\tsaber1 hilt\n}\n"),
            WriteText("two.mbch", "ClassInfo\n{\n\tname Two\n\tsaber1 hilt\n}\n"));
        await ReferencesToAsync("hilt");
        await _vm.NavigateReferenceAsync(-1);
        Assert.Same(Row("two"), _vm.SelectedRow);
        await _vm.NavigateReferenceAsync(1);
        Assert.Same(Row("one"), _vm.SelectedRow);
        Assert.Equal("1 of 2", _vm.ReferencePosition);
        await _vm.TrySelectRowAsync(Row("other"));
        Assert.False(_vm.FollowingReferences);
        Assert.Empty(_vm.ReferenceItems);
        Assert.False(_vm.HasUnsavedChanges);
    }

    [Theory]
    [InlineData(".efx", "playfx [ test /* test */ \"test\" ]")]
    [InlineData(".ent", "{ \"fxfile\" \"test\" \"fxfile\" test }")]
    public void WordReferences_ExcludeQuotesAndComments(string extension, string text)
    {
        var results = ReferenceIndex.Scan(extension, null, JediEdit.Models.Fa.FaParser.Parse(text), null);
        Assert.Equal([text.IndexOf("test", StringComparison.Ordinal), text.LastIndexOf("test", StringComparison.Ordinal)],
            results.Select(r => r.Start));
        Assert.All(results, r => Assert.Equal(4, r.Length));
    }

    [Fact]
    public async Task ReferencesTab_FindsEveryFormatThatNamesTheEntry()
    {
        _vm.Open(
            WriteText("hilts.sab", "hilt_a\n{\n\tname \"A\"\n\tbrokenSaber1 hilt_b\n}\nhilt_b\n{\n\tname \"B\"\n}\n"),
            WriteText("one.mbch", "ClassInfo\n{\n\tname \"One\"\n\tsaber1 HILT_B\n\tsaber2 hilt_b\n}\n"),
            WriteText("two.mbch", "ClassInfo\n{\n\tname \"Second class\"\n\tspawnerNPC guard\n}\n"),
            WriteText("people.npc", "guard\n{\n\tsaber hilt_b\n}\nrider\n{\n\tplayerModel swoop\n\tclass CLASS_VEHICLE\n}\n"),
            WriteText("swoop.veh", "swoop\n{\n\tname swoop\n\tweap1 cannon\n}\n"),
            WriteText("cannon.vwp", "cannon\n{\n\tname cannon\n\tmuzzleFX effects/test/flash.efx\n}\n"),
            WriteText("team.mbtc", "name \"Heroes\"\nClasses\n{\n\tclass1 \"one\"\n}\nSubclassesForClass1\n{\n\tsubclass1 \"Second class\"\n}\n"),
            WriteText("map.siege", "Teams\n{\n\tteam1 Red\n}\nRed\n{\n\tUseTeam \"heroes\"\n}\n"),
            WriteText("effects/test/flash.efx", "Particle\n{\n\tshaders\n\t[\n\t\tgfx/a\n\t\tgfx/spark\n\t]\n}\n"),
            WriteText("effects/test/big.efx", "Emitter\n{\n\t// playfx [ test/other ]\n\tplayfx [ \"test/flash\" ]\n}\n"),
            WriteText("map.ent", "{\n\"classname\" \"NPC_spawner\"\n\"NPC_type\" \"Guard\"\n}\n"),
            WriteText("shaders/x.shader", "gfx/spark\n{\n\t{\n\t\tmap gfx/spark.tga\n\t}\n}\n"));

        Assert.Equal(["one.mbch", "guard", "hilt_a"],
            (await ReferencesToAsync("hilt_b")).Select(s => s.Split(':')[0]));
        Assert.Equal("First Saber, Second Saber", _vm.ReferenceItems[0].Fields);
        Assert.Equal("Referenced by (3)", _vm.ReferenceSummary);
        Assert.Equal(["map.ent", "two.mbch"], (await ReferencesToAsync("guard")).Select(s => s.Split(':')[0]));
        Assert.Equal("NPC_type", _vm.ReferenceItems[0].Fields);
        Assert.StartsWith("rider: ", Assert.Single(await ReferencesToAsync("swoop")));
        Assert.StartsWith("swoop: ", Assert.Single(await ReferencesToAsync("cannon")));
        Assert.StartsWith("team.mbtc: Classes / ", Assert.Single(await ReferencesToAsync("one")));
        Assert.StartsWith("team.mbtc: SubclassesForClass1 / ", Assert.Single(await ReferencesToAsync("two")));
        Assert.StartsWith("map.siege: Red / ", Assert.Single(await ReferencesToAsync("team")));
        Assert.Equal("flash.efx: shaders", Assert.Single(await ReferencesToAsync("gfx/spark")));
        Assert.Equal(["big.efx", "cannon"], (await ReferencesToAsync("flash")).Select(s => s.Split(':')[0]));

        Assert.Empty(await ReferencesToAsync("hilt_a"));
        Assert.Equal("No references found", _vm.ReferenceSummary);
        await _vm.TrySelectRowAsync(Row("map.siege"));
        Assert.False(_vm.ShowReferencesTab);
        Assert.False(_vm.HasUnsavedChanges);
    }

    [Fact]
    public async Task ReferencesTab_FollowsEditsAndReverts()
    {
        _vm.Open(WriteText("a.sab", "hilt\n{\n}\n"), WriteText("one.mbch", "ClassInfo\n{\n\tname One\n\tsaber1 hilt\n}\n"));
        Assert.Single(await ReferencesToAsync("hilt"));

        await _vm.TrySelectRowAsync(Row("one"));
        _vm.ApplyEditorText("ClassInfo\n{\n\tname One\n\tsaber1 other\n}\n");
        Assert.Empty(await ReferencesToAsync("hilt"));

        _vm.RevertAllUnsavedChanges();
        Assert.Single(await ReferencesToAsync("hilt"));

        _vm.ReferencesActive = false;
        Assert.Empty(_vm.ReferenceItems);
    }

    [Fact]
    public async Task GoTo_SelectsTheEntryAndClearsFiltersThatHideIt()
    {
        _vm.Open(WriteText("a.sab", "hilt\n{\n}\nhilt_long\n{\n}\n"),
            WriteText("one.mbch", "ClassInfo\n{\n\tname One\n\tsaber1 hilt_long\n\tcustomveh missing\n}\n"));
        _vm.FilterText = "one";
        await _vm.TrySelectRowAsync(Row("one"));
        var form = _vm.Form!;

        await form.GoToReferenceAsync(Assert.Single(form.ReferencesIn(form.Field("customveh"))));
        Assert.Equal("one.mbch", _vm.SelectedRow!.Entry.DisplayName);
        Assert.Contains("'missing' was not found", _vm.StatusText);

        var saber = form.Field("saber1");
        Assert.True(saber.IsReference && saber.CanGoToReference);
        await form.GoToReferenceAsync(Assert.Single(form.ReferencesIn(saber)));
        Assert.Equal("hilt_long", _vm.SelectedRow!.Entry.BlockPath);
        Assert.False(_vm.HasUnsavedChanges);

        saber.Value = " ";
        Assert.False(saber.CanGoToReference);
        Assert.False(form.Field("maxhealth").IsReference);
    }

    [Fact]
    public async Task GoTo_OpensModelsSkinsSoundsAndImagesInTheAssetBrowser()
    {
        string pk3 = Path.Combine(_dir, "a.pk3");
        using (var zip = ZipFile.Open(pk3, ZipArchiveMode.Create))
        {
            foreach (string name in new[] { "aaa.txt", "models/players/kyle/model.glm", "models/players/kyle/model_red.skin",
                "models/players/kyle/head_a.skin", "models/players/kyle/torso_b.skin", "sound/chars/kyle/misc/pain.mp3",
                "sound/test/fire.mp3", "gfx/icon.jpg", "models/w/gun.md3", "gfx/sky_rt.tga" }) zip.CreateEntry(name);
        }

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadPk3(profile, pk3);
        _vm.SetActiveProfile(profile);
        AssetSource? shown = null;
        _vm.AssetRequested += source => shown = source;

        async Task Check(string expected, AssetReference reference)
        {
            shown = null;
            await _vm.OpenReferenceAsync(reference);
            Assert.Equal(expected, shown?.EntryName);
            var browser = new AssetBrowserViewModel(profile, shown);
            await browser.LoadAsync(default);
            await browser.SelectInitialAsync(default);
            Assert.Equal(expected, browser.Selected!.GamePath);
        }

        await Check("models/players/kyle/model.glm", new("model", "kyle"));
        await Check("models/w/gun.md3", new("modelPath", @"models\w\gun.md3"));
        await Check("models/players/kyle/model_red.skin", new("skin", "red", "kyle"));
        await Check("models/players/kyle/model_red.skin", new("skin", "red", "models/players/kyle/model.glm"));
        await Check("models/players/kyle/torso_b.skin", new("skin", "torso_b", "kyle"));
        await Check("sound/chars/kyle/misc/pain.mp3", new("sound", "kyle"));
        await Check("sound/test/fire.mp3", new("sound", "sound/test/fire.wav"));
        await Check("gfx/icon.jpg", new("shader", "gfx/icon"));
        await Check("gfx/sky_rt.tga", new("image", "gfx/sky_rt"));

        shown = null;
        await _vm.OpenReferenceAsync(new("modelPath", "../bad:path"));
        await _vm.OpenReferenceAsync(new("shader", "gfx/bad.xyz"));
        Assert.Null(shown);
    }

    [Fact]
    public async Task GoTo_UsesTheWinningDefinitionBeforeAnImage()
    {
        _vm.Open(WriteText("shaders/a.shader", "gfx/x\n{\n}\ngfx/x\n{\n\tcull none\n}\n"));
        await _vm.OpenReferenceAsync(new("shader", "GFX/x.tga"));
        Assert.Equal(0, _vm.SelectedRow!.Entry.BlockIndex);
        Assert.False(_vm.SelectedRow.IsShadowed);
    }

    [Fact]
    public void Parse_SplitsValuesByWhatTheFieldMeans()
    {
        Assert.Equal([new("skin", "head_a", "two"), new AssetReference("skin", "torso_b", "two")],
            Parse("skin_2", "head_a|torso_b", "skin", ("model", "one"), ("model_2", "two")));
        Assert.Equal("one", Parse("skin_3", "red", "skin", ("model", "one")).Single().Model);
        Assert.Equal(["gfx/a.tga", "gfx/b"], Parse("animMap", "10 gfx/a.tga \"gfx/b\" $whiteimage", "images").Select(r => r.Name));
        Assert.Equal(["env/far_rt"], Parse("skyparms", "env/far 512 -", "sky").Select(r => r.Name));
        Assert.Empty(Parse("map", "$lightmap", "image"));
        Assert.Empty(Parse("map", "\"\"", "image"));
        Assert.Empty(Parse("skyparms", "\"\" 512 -", "sky"));
        Assert.Empty(Parse("saberstyle", "SS_FAST", "saber_styles"));
        Assert.Empty(Parse("saber1", "none", "saber"));
        Assert.Equal("veh", Parse("playerModel", "swoop", "model", ("class", "CLASS_VEHICLE")).Single().Kind);
        Assert.Equal("model", Parse("playerModel", "kyle", "model", ("class", "CLASS_KYLE")).Single().Kind);
    }

    [Fact]
    public async Task ReferencesTab_KeepsKeysAndValuesOfEntitiesAndEffectsApart()
    {
        _vm.Open(
            WriteText("effects/test/flash.efx", "Particle\n{\n\tshader \"\"\n\tplayfx [ \"\" \"test/other\" ]\n}\n"),
            WriteText("effects/test/other.efx", "Particle\n{\n\tplayfx \"\"\n\timpactfx test/flash\n}\n"),
            WriteText("people.npc", "fxfile\n{\n}\nguard\n{\n}\n"),
            WriteText("map.ent", "{\n\"NPC_type\" \"\" \"fxfile\" \"effects/test/flash.efx\"\n}\n" +
                                 "{\n\"message\" \"NPC_type\" \"guard\" \"1\"\n}\n"));

        Assert.Equal(["map.ent: fxfile", "other.efx: impactfx"],
            (await ReferencesToAsync("flash")).Order(StringComparer.Ordinal));
        Assert.Equal("flash.efx: playfx", Assert.Single(await ReferencesToAsync("other")));
        Assert.Empty(await ReferencesToAsync("fxfile"));
        Assert.Empty(await ReferencesToAsync("guard"));
    }

    [Fact]
    public async Task ReferencesTab_LeavesOutFieldsOfOtherGames()
    {
        var settings = new ProfileSettings { Name = "t", Kind = GameKind.MB2 };
        var profile = new GameProfile(settings);
        new FileService().LoadLooseFiles(profile, [WriteText("effects/test/flash.efx", "Particle\n{\n}\n"),
            WriteText("cannon.vwp", "cannon\n{\n\timpactFXEnhanced test/flash\n}\nblaster\n{\n\tmuzzleFX test/flash\n}\n")]);
        _vm.SetActiveProfile(profile);
        Assert.Equal(["blaster", "cannon"], (await ReferencesToAsync("flash")).Select(s => s.Split(':')[0]));

        // The open tab follows a change of the profile's game, although no file was edited.
        _vm.ApplySettings(new AppSettings(), new ProfileSettings { Id = settings.Id, Name = "t", Kind = GameKind.JA });
        await _vm.ReferenceSearch;
        Assert.Equal("blaster", Assert.Single(_vm.ReferenceItems).Row.Entry.BlockPath);
    }

    [Fact]
    public void Templates_EveryRefFieldNamesAKind()
    {
        static IEnumerable<FieldTemplate> All(IEnumerable<FieldTemplate> fields) =>
            fields.SelectMany(f => All(f.Fields).Prepend(f));
        var fields = TestApp.Templates().Templates
            .SelectMany(t => All(t.Fields.Concat(t.DynamicFields.Select(d => d.Field))))
            .ToArray();
        Assert.Equal(["end0", "end1", "end2", "end3", "roundbegin_target", "roundover_target", "target"],
            fields.Where(f => f.RefKind == "mapTarget").Select(f => f.Field).Order(StringComparer.Ordinal));
        var missing = fields.Where(f => f.RefKind != "mapTarget" && (f.Type.EndsWith("Ref") || f.RefKind is not (null or "file")) &&
                AssetReferences.KindOf(f) == null).Select(f => f.Field);
        Assert.Empty(missing);
    }

    [Fact]
    public async Task ProfileSwitchRemovesPreviousReferences()
    {
        var target = WriteText("hilts.sab", "hilt_a\n{\n name A\n}\n");
        _vm.Open(target, WriteText("guard.npc", "guard\n{\n saber hilt_a\n}\n"));
        Assert.Single(await ReferencesToAsync("hilt_a"));
        _vm.Open(target);
        Assert.Empty(_vm.ReferenceItems);
        Assert.Empty(await ReferencesToAsync("hilt_a"));
    }

    [Fact]
    public async Task SelectionWithoutReferenceTargetsSkipsTheProfileScan()
    {
        var index = new ReferenceIndex(TestApp.Templates());
        int scans = 0;
        index.FileScannedForTests = _ => scans++;
        var source = EffectFixtures.File("test", "Particle;{;shader mark;}");
        Assert.Empty(await index.FindAsync([source], [], null, TestContext.Current.CancellationToken));
        Assert.Equal(0, scans);
    }

    [Fact]
    public async Task CancelingQueuedSearchSkipsEnumerationAndLeavesActiveSearchRunning()
    {
        var index = new ReferenceIndex(TestApp.Templates());
        var file = EffectFixtures.File("test", "Particle;{;shader mark;}");
        AssetReference[] targets = [new("shader", "mark")];
        using var waiting = new CancellationTokenSource();
        Task? queued = null;
        bool enumerated = false;

        IEnumerable<GameFile> QueuedFiles()
        {
            enumerated = true;
            yield return file;
        }

        IEnumerable<GameFile> ActiveFiles()
        {
            // FindAsync holds the gate throughout enumeration, before it schedules any scans.
            queued = index.FindAsync(QueuedFiles(), targets, null, waiting.Token);
            waiting.Cancel();
            yield return file;
        }

        Assert.Single(await index.FindAsync(ActiveFiles(), targets, null, TestContext.Current.CancellationToken));
        Assert.NotNull(queued);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued);
        Assert.False(enumerated);
    }

    [Fact]
    public async Task CanceledSearchKeepsCompletedFilesForRetry()
    {
        var index = new ReferenceIndex(TestApp.Templates());
        var files = Enumerable.Range(0, 100).Select(i => EffectFixtures.File($"fx{i}", "Particle;{;shader mark;}")).ToArray();
        AssetReference[] targets = [new("shader", "mark")];
        using var cancel = new CancellationTokenSource();
        var scans = new System.Collections.Concurrent.ConcurrentBag<GameFile>();
        index.FileScannedForTests = file =>
        {
            scans.Add(file);
            // Cancel from the worker that recorded a result, without blocking the other workers.
            cancel.Cancel();
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => index.FindAsync(files, targets, null, cancel.Token));
        Assert.InRange(scans.Count, 1, files.Length - 1);
        index.FileScannedForTests = scans.Add;
        Assert.Equal(files.Length, (await index.FindAsync(files, targets, null, TestContext.Current.CancellationToken)).Count);
        Assert.Equal(files.Length, scans.Count);
        Assert.Equal(files.Length, scans.Distinct().Count());
        var other = EffectFixtures.File("fx1", "Particle;{;shader other;}");
        Assert.Empty(await index.FindAsync([other], targets, null, TestContext.Current.CancellationToken));
        Assert.Equal(files.Length + 1, scans.Count);
    }
}
