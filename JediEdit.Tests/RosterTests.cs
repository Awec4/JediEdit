using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class RosterTests : TempFolderTests
{
    private const string Team = "name \"red\"\r\nClasses\r\n{\r\n class1 \"old\"\r\n class6 \"keep\" // untouched\r\n}\r\n" +
        "SubclassesForClass1\r\n{\r\n Subclass1 \"other\"\r\n}\r\n";
    private const string Source = "ClassInfo\n{\n name old\n maxhealth 100\n weapons WP_BLASTER\n unknown keep\n}\n";

    private async Task<(MainViewModel Main, RosterDraft Draft)> Siege(string team, string source = Source)
    {
        var vm = TestApp.CreateViewModel(confirm: (_, _) => Task.FromResult(true));
        vm.Open(WriteText("red.team", team), WriteText("base.scl", source.Replace("name old", "name old\n uishader icons/test")));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.Extension == ".team"));
        Assert.True(vm.Form!.ShowRoster);
        var draft = vm.CreateRoster();
        Assert.Equal(16, draft.Slots.Length);
        Assert.All(draft.Presets, p => Assert.Equal("scl", p.Value.Format));
        return (vm, draft);
    }

    [Fact]
    public async Task SiegeReopensLastSlotAndRetainsOtherClasses()
    {
        string team = "name red\nClasses\n{\n" +
            string.Concat(Enumerable.Range(1, 15).Select(i => $" class{i} old\n")) + "}\n";
        var (main, draft) = await Siege(team);
        var slot = draft.Slots[15];
        slot.Source = draft.Sources[1];
        slot.Name = "Last class";
        draft.Preview();
        Assert.True(draft.CanCreate, draft.Result);
        Assert.True(await draft.CreateAsync(), draft.Result);
        var reopened = main.SelectedRow!.Entry.File;
        Assert.Equal(".team", reopened.Extension);
        Assert.Contains("class15 old", reopened.CurrentText);
        Assert.Contains("class16", reopened.CurrentText);
        Assert.Contains("\"Last class\"", reopened.CurrentText);
        Assert.Contains(main.Rows, r => r.Entry.File.FileName == slot.Filename && r.Entry.File.CurrentText.Contains("Last class"));
        Assert.Equal(team, File.ReadAllText(Path.Combine(_dir, "red.team")));
    }

    [Theory]
    [InlineData(" class17 old\n")]
    [InlineData(" class0 old\n")]
    public async Task SiegeRejectsInvalidSlots(string link)
    {
        var (_, draft) = await Siege("name red\nClasses\n{\n" + link + "}\n");
        draft.Preview();
        Assert.False(draft.CanCreate);
        Assert.Contains("1–16", draft.Result);
    }

    [Fact]
    public async Task SiegeRejectsGapsConflictsCapsStaleInputsAndPartialPublication()
    {
        var (vm, draft) = await Siege("name red\nClasses\n{\n}\n");
        var slot = draft.Slots[1];
        slot.Include = true;
        draft.Slots[0].Include = false;
        draft.Preview();
        Assert.False(draft.CanCreate);
        draft.Slots[0].Include = true;
        slot.Filename = "base.scl";
        draft.Preview();
        Assert.False(draft.CanCreate);
        slot.Filename = "second.scl";
        slot.Cap = "0";
        draft.Preview();
        Assert.False(draft.CanCreate);
        slot.Cap = "";
        draft.Preview();
        Assert.True(draft.CanCreate, draft.Result);
        vm.Settings.ForFormat("scl").Components["maxhealth"].Weight++;
        Assert.False(await draft.CreateAsync());
        draft.Preview();
        int writes = 0;
        Assert.False(await draft.CreateAsync((path, bytes) =>
        {
            if (++writes == 2) throw new IOException("disk full");
            SaveService.WriteNewCopy(path, bytes);
        }));
        Assert.Equal(2, writes);
        Assert.Empty(Directory.GetDirectories(_dir));
    }

    [Theory]
    [InlineData(2048)]
    [InlineData(4096)]
    public async Task SiegeChecksExactEncodedOutputLimit(int limit)
    {
        const string team = "name red\nClasses\n{\n}\n";
        var (_, draft) = await Siege(team);
        draft.Slots[0].Source = draft.Sources[1];
        draft.Preview();
        Assert.True(draft.CanCreate, draft.Result);
        int padding = limit - draft.Files[limit == 2048 ? 1 : 0].ToBytes().Length;
        string comment = "//".PadRight(padding, 'x');
        (_, draft) = await Siege(limit == 2048 ? team + comment : team, limit == 4096 ? Source + comment : Source);
        draft.Slots[0].Source = draft.Sources[1];
        draft.Preview();
        Assert.False(draft.CanCreate, draft.Result);
        Assert.Contains(limit.ToString(), draft.Result);
    }

    private async Task<(MainViewModel Main, RosterDraft Draft)> Start()
    {
        var vm = TestApp.CreateViewModel(confirm: (_, _) => Task.FromResult(true));
        vm.Open(WriteText("red.mbtc", Team), WriteText("base.mbch", Source));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.Extension == ".mbtc"));
        var draft = vm.CreateRoster();
        var first = draft.Slots[0];
        first.Include = true;
        first.Source = draft.Sources[1];
        first.Preset = draft.Presets.Single(p => p.Label == "Tank");
        draft.Slots[1].Include = true;
        draft.Repeat(first);
        Assert.Same(first.Preset, draft.Slots[1].Preset);
        draft.Slots[1].Preset = draft.Presets.Single(p => p.Label == "Marksman");
        return (vm, draft);
    }

    [Fact]
    public async Task IndependentRollsReopenWithoutChangingSources()
    {
        var (vm, draft) = await Start();
        draft.Preview();
        Assert.True(draft.CanCreate, draft.Result);
        string other = draft.Files[1].CurrentText;
        string preview = draft.Result;
        draft.Preview();
        Assert.Equal(preview, draft.Result);
        draft.Reroll(draft.Slots[0]);
        Assert.True(draft.CanCreate, draft.Result);
        Assert.Equal(other, draft.Files[1].CurrentText);
        Assert.NotEqual(preview, draft.Result);
        Assert.Contains("unknown keep", draft.Files[0].CurrentText);
        Assert.True(await draft.CreateAsync(), draft.Result);
        var team = vm.SelectedRow!.Entry.File;
        Assert.Equal(draft.Folder + ".mbtc", team.FileName);
        Assert.Contains("class1 \"" + draft.Slots[0].Name + "\"", team.CurrentText);
        Assert.Contains("class2", team.CurrentText);
        Assert.Contains("class6 \"keep\" // untouched\r\n", team.CurrentText);
        Assert.Contains("Subclass1 \"other\"", team.CurrentText);
        foreach (var file in draft.Files) Assert.Equal(file.ToBytes(), File.ReadAllBytes(file.LoosePath!));
        Assert.Equal(Team, File.ReadAllText(Path.Combine(_dir, "red.mbtc")));
        Assert.Equal(Source, File.ReadAllText(Path.Combine(_dir, "base.mbch")));
    }

    [Fact]
    public async Task RejectsConflictsCapsAndStaleInputsBeforeWriting()
    {
        var (_, draft) = await Start();
        var slot = draft.Slots[0];
        foreach (var bad in new[] { "../x.mbch", "OLD.mbch", "base.mbch", "con.mbch", draft.Slots[1].Filename })
        {
            slot.Filename = bad;
            draft.Preview();
            Assert.False(draft.CanCreate);
        }
        slot.Filename = "unique.mbch";
        slot.Cap = "-1";
        draft.Preview();
        Assert.False(draft.CanCreate);
        Assert.Contains("cap", draft.Result);
        slot.Cap = "";
        draft.Preview();
        Assert.True(draft.CanCreate, draft.Result);
        slot.Source.File.MarkEdited();
        Assert.False(await draft.CreateAsync());
        Assert.Contains("changed", draft.Result);
        Assert.Empty(Directory.GetDirectories(_dir));
    }

    [Fact]
    public async Task ChecksEncodingRetainedPowerAndLateDestinationCollision()
    {
        var (main, draft) = await Start();
        draft.Slots[0].Include = false;
        draft.Slots[1].Name = "bad\u2603";
        draft.Preview();
        Assert.False(draft.CanCreate);
        Assert.Contains("Nothing was saved", draft.Result);
        draft.Slots[1].Name = "new name";
        draft.Preview();
        Assert.True(draft.CanCreate, draft.Result);
        Assert.Contains("old (kept)", draft.Result);
        Assert.Contains("1 unresolved", draft.Result);
        main.Power.Components["maxhealth"].Weight++;
        Assert.False(await draft.CreateAsync());
        draft.Preview();
        Assert.True(draft.CanCreate, draft.Result);
        string path = Directory.CreateDirectory(Path.Combine(_dir, draft.Folder)).FullName;
        File.WriteAllText(Path.Combine(path, "existing"), "keep");
        Assert.False(await draft.CreateAsync());
        Assert.Equal("keep", File.ReadAllText(Assert.Single(Directory.GetFiles(path))));
    }

    [Fact]
    public async Task CleanupHandlesPartialDirectoriesAndPreservesTheWriteError()
    {
        Assert.ThrowsAny<ArgumentException>(() => RosterWriter.ValidateStem(null!));
        var (_, draft) = await Start();
        draft.Preview();
        Assert.True(draft.CanCreate, draft.Result);
        Assert.False(await draft.CreateAsync((path, _) =>
        {
            Directory.CreateDirectory(path);
            throw new IOException("failed while staging");
        }));
        Assert.Equal("failed while staging", draft.Result);
        Assert.Empty(Directory.GetDirectories(_dir));
    }

    [Fact]
    public async Task CancelOrSecondWriteFailureLeavesNoOutput()
    {
        var (_, draft) = await Start();
        draft.Preview();
        Assert.True(draft.CanCreate, draft.Result);
        Assert.Empty(Directory.GetDirectories(_dir));
        int writes = 0;
        Assert.False(await draft.CreateAsync((path, bytes) =>
        {
            if (++writes == 2) throw new IOException("disk full");
            SaveService.WriteNewCopy(path, bytes);
        }));
        Assert.Equal(2, writes);
        Assert.Contains("disk full", draft.Result);
        Assert.Empty(Directory.GetDirectories(_dir));
        Assert.Equal(Team, File.ReadAllText(Path.Combine(_dir, "red.mbtc")));
    }
}
