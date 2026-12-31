using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class ClassRandomizerTests : TempFolderTests
{
    private const string Source = "ClassInfo\r\n{\r\n name Test\r\n maxhealth 100 // keep\r\n maxarmor 25\r\n" +
        " forcepool 80\r\n forcepowers \"fp_push | FP_PULL,2\"\r\n custom unknown\r\n}\r\n";

    private static RandomField Choose(ClassRandomizer draft, string key, string min, string max)
    {
        var row = draft.Fields.Single(f => f.Field.Key == key);
        row.Selected = true;
        row.Minimum = min;
        row.Maximum = max;
        return row;
    }

    [Fact]
    public async Task SeedRepeatsAndOnlySelectedFieldsReachRawTextAndRebuiltForm()
    {
        var vm = TestApp.CreateViewModel();
        var file = vm.Open(WriteText("one.mbch", Source)).Files.Single();
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var draft = vm.Form!.CreateRandomizer();
        Assert.Equal(4, draft.Fields.Count);
        draft.Seed = "42";
        draft.Cap = "999";
        Choose(draft, "maxhealth", "101", "150");
        draft.Preview();
        Assert.True(draft.CanApply, draft.Result);
        string preview = draft.Result;
        draft.TryAgain();
        Assert.Equal("43", draft.Seed);
        draft.Seed = "42";
        Assert.False(draft.CanApply);
        draft.Preview();
        Assert.Equal(preview, draft.Result);
        Assert.True(draft.Apply(), draft.Result);
        string health = vm.Form.Field("maxhealth").Value;
        Assert.Contains("100 → " + health, preview);
        Assert.Equal(Source.Replace("100", health), vm.Editor.Text);
        Assert.Equal(vm.Editor.Text, file.Document.Serialize());
        Assert.False(draft.Apply());
    }

    [Fact]
    public void ImpossibleCapAndStaleRevisionLeaveClassAlone()
    {
        var profile = TestApp.LoadLoose(WriteText("one.mbch", Source), WriteText("two.mbch", Source.Replace("100", "180")));
        var file = profile.Files.First(f => f.FileName == "one.mbch");
        var draft = TestApp.CreateForm(profile, file).CreateRandomizer();
        var health = draft.Fields.Single(f => f.Field.Key == "maxhealth");
        Assert.Equal("100", health.Minimum);
        Assert.Equal("180", health.Maximum);
        health.Selected = true;
        draft.Cap = "1";
        int revision = file.Revision;
        draft.Preview();
        Assert.Contains("100 attempts", draft.Result);
        Assert.False(draft.Apply());
        Assert.Equal(revision, file.Revision);
        health.Minimum = "150";
        draft.Cap = "999";
        draft.Preview();
        Assert.True(draft.CanApply);
        file.ReplaceDocument(file.ParseText(Source.Replace("Test", "New")));
        Assert.False(draft.Apply());
        Assert.Contains("changed", draft.Result);
        Assert.Equal(Source.Replace("Test", "New"), file.Document.Serialize());
    }

    [Fact]
    public void PowersUseDistinctTokensAndRespectStandaloneAndLevelLimits()
    {
        var profile = TestApp.LoadLoose(WriteText("one.mbch", Source));
        var file = profile.Files.Single();
        var form = TestApp.CreateForm(profile, file);
        var draft = form.CreateRandomizer();
        var count = Choose(draft, "forcepowers", "1", "1");
        draft.Cap = "999";
        draft.AllowAll = true;
        draft.Seed = "0";
        for (int i = 0; i < 200 && !draft.Result.Contains("→ FP_ALL"); i++) draft.TryAgain();
        Assert.EndsWith("→ FP_ALL", draft.Result);
        count.Minimum = count.Maximum = "3";
        draft.LevelMax = "4";
        draft.Preview();
        Assert.False(draft.CanApply);
        draft.LevelMin = draft.LevelMax = "2";
        draft.Preview();
        Assert.True(draft.Apply(), draft.Result);
        string[] powers = form.Field("forcepowers").Value.Split('|');
        Assert.Equal(3, powers.Distinct().Count());
        Assert.All(powers, p => Assert.EndsWith(",2", p));
        Assert.DoesNotContain("FP_ALL", powers);
    }

    [Fact]
    public void ActiveWeightsControlTheCapAndAreRecheckedBeforeCommit()
    {
        var profile = TestApp.LoadLoose(WriteText("one.mbch", Source));
        var file = profile.Files.Single();
        var templates = TestApp.Templates();
        var power = new PowerProfile();
        power.Components["maxarmor"].Weight = 10;
        var form = new EntryFormViewModel(file, templates.FindForFile("one.mbch")!, templates.Enums,
            profile.Assets, () => { }, profile: profile, power: power);
        var draft = form.CreateRandomizer();
        Choose(draft, "maxarmor", "26", "26");
        var current = Assert.IsType<int>(draft.CurrentScore);
        draft.Cap = (current + 9).ToString();
        draft.Preview();
        Assert.False(draft.CanApply);
        draft.Cap = (current + 10).ToString();
        draft.Preview();
        Assert.True(draft.CanApply);
        power.Components["maxarmor"].Weight = 11;
        Assert.False(draft.Apply());
        Assert.Equal(Source, file.Document.Serialize());
    }
}
