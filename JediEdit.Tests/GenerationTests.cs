using System.Globalization;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class GenerationTests : TempFolderTests
{
    private (GameFile File, ClassRandomizer Draft) Open(string ext, string text, int? index = null, bool saber = false)
    {
        var profile = TestApp.LoadLoose(WriteText("example." + ext, text));
        if (saber) profile.Assets.Add(AssetKind.Saber, "hilt");
        var file = profile.Files.Single();
        var block = index.HasValue ? file.Document.Tokens.OfType<FaBlockToken>().ElementAt(index.Value) : null;
        var draft = TestApp.CreateForm(profile, file, block).CreateRandomizer();
        draft.Seed = "42";
        if (ext != "wpn") draft.Cap = "9999";
        return (file, draft);
    }

    private static RandomField Set(ClassRandomizer draft, string key, string value)
    {
        var row = draft.AllFields.Single(f => f.Key == key);
        row.Selected = true;
        row.Minimum = row.Maximum = value;
        return row;
    }

    [Theory]
    [InlineData("0")]
    [InlineData("5")]
    public void SiegePreservesDefaultsAndHonorsLevelBounds(string level)
    {
        var (file, draft) = Open("scl", "ClassInfo\n{\n name siege\n weapons WP_SABER\n forcepowers FP_ALL\n}\n");
        Assert.True(draft.HasScore);
        foreach (string key in new[] { "saberstyle", "classflags", "weapons" }) Set(draft, key, "1");
        Set(draft, "forcepowers", "1");
        draft.LevelMin = draft.LevelMax = level;
        draft.Preview();
        Assert.True(draft.Apply(), draft.Result);
        Assert.Contains("," + level, file.EditedText);
        Assert.DoesNotContain("maxhealth", file.EditedText);
    }

    [Fact]
    public void SiegeCanGrantAllAloneAndRejectsInvalidLevels()
    {
        var (file, draft) = Open("scl", "ClassInfo\n{\n weapons WP_SABER\n forcepowers 0\n}\n");
        Set(draft, "forcepowers", "1");
        draft.LevelMax = "6";
        draft.Preview();
        Assert.False(draft.CanApply);
        draft.LevelMax = "5";
        draft.AllowAll = true;
        for (int i = 0; i < 200 && !draft.Result.EndsWith("FP_ALL", StringComparison.Ordinal); i++) draft.TryAgain();
        Assert.True(draft.Apply(), draft.Result);
        Assert.Contains("forcepowers FP_ALL", file.CurrentText);
    }

    [Fact]
    public void SiegeRejectsExactly4096AndImpossibleHealth()
    {
        string source = "ClassInfo\n{\n weapons WP_SABER\n maxhealth 100\n starthealth 90\n forcepowers 1\n}\n//";
        var (file, draft) = Open("scl", source.PadRight(4096, 'x'));
        var row = Set(draft, "maxhealth", "80");
        draft.Preview();
        Assert.Contains("maxima", draft.Result);
        row.Minimum = row.Maximum = "120";
        draft.Preview();
        Assert.Contains("4096", draft.Result);
        Assert.False(draft.Apply());
        Assert.Null(file.EditedText);
        (file, draft) = Open("scl", source.PadRight(4095, 'x'));
        Set(draft, "forcepowers", "0");
        draft.Preview();
        Assert.True(draft.Apply(), draft.Result);
        Assert.Contains("forcepowers 0", file.EditedText);
    }

    [Fact]
    public void NpcEditsOnlyChosenBlockAndRequiresEquipment()
    {
        string text = "A\r\n{\r\n health 101 // keep\r\n}\r\nB\r\n{\r\n health 90\r\n snd abc\r\n}\r\n";
        var (file, draft) = Open("npc", text, 1);
        var saber = Set(draft, "saber", "0");
        draft.Preview();
        Assert.Contains("sabers", draft.Result);
        saber.Selected = false;
        Set(draft, "health", "120");
        draft.Preview();
        Assert.True(draft.Apply(), draft.Result);
        Assert.Equal(text.Replace("90", "120"), file.EditedText);
        (file, draft) = Open("npc", text, 1, true);
        Set(draft, "saber", "0");
        draft.Preview();
        Assert.True(draft.Apply(), draft.Result);
        Assert.Contains("hilt", file.EditedText);
    }

    [Fact]
    public void SwglNpcUsesLoadedWeaponClassesAndRejectsIncompatibleMovementAndSabers()
    {
        var profile = new GameProfile(new ProfileSettings { Name = "SWGL", Kind = GameKind.SWGL });
        new FileService().LoadLooseFiles(profile, [WriteText("test.npc",
            "A\n{\n runSpeed 100\n weapon WP_BLASTER\n weapon WP_THERMAL\n}\n"),
            WriteText("laser.wpn", "{\n weaponclass weapon_laser\n}\n")]);
        profile.Assets.Add(AssetKind.Saber, "hilt");
        var file = profile.Files.Single(f => f.Extension == ".npc");
        var draft = TestApp.CreateForm(profile, file, file.Document.FindBlock("A")).CreateRandomizer();
        var walk = Set(draft, "walkSpeed", "101");
        draft.Preview();
        Assert.False(draft.Apply());
        walk.Selected = false;
        var second = Set(draft, "saber2", "0");
        draft.Preview();
        Assert.False(draft.Apply());
        Assert.Null(file.EditedText);
        second.Selected = false;
        var weapon = Set(draft, "weapon", "0");
        Assert.Equal(["weapon_laser"], weapon.Choices);
        draft.Preview();
        Assert.True(draft.Apply(), draft.Result);
        var block = file.ParseText(file.CurrentText).FindBlock("A")!;
        Assert.Equal(["weapon_laser"], block.Children.OfType<FaKeyValueToken>().Where(t => t.Key == "weapon").Select(t => t.Value));
    }

    [Fact]
    public void RejectedEquipmentDoesNotCommitOtherFieldsOrChangeHistory()
    {
        var profile = TestApp.LoadLoose(WriteText("test.npc", "unit\n{\n health 75\n}\n"));
        profile.Assets.Add(AssetKind.Saber, "invalid\"name");
        var file = profile.Files.Single();
        var form = TestApp.CreateForm(profile, file, file.Document.FindBlock("unit"));
        var draft = form.CreateRandomizer();
        Set(draft, "health", "120");
        Set(draft, "saber", "0");
        draft.Preview();
        Assert.True(draft.CanApply, draft.Result);
        int revision = file.Revision;
        Assert.False(draft.Apply());
        Assert.False(form.HasPendingEdits);
        Assert.Equal(revision, file.Revision);
        Assert.Null(file.EditedText);
        Assert.Equal("75", form.Field("health").Value);
    }

    [Fact]
    public void BotCreatesMissingWeightBlockOnlyOnApply()
    {
        var (file, draft) = Open("jkb", "GeneralBotInfo\n{\n reflex 100\n}\n");
        Set(draft, "WP_SABER", "7");
        draft.Preview();
        Assert.Null(file.EditedText);
        Assert.Null(file.Document.FindBlock("BotWeaponWeights"));
        Assert.True(draft.Apply(), draft.Result);
        Assert.Contains("WP_SABER", file.EditedText);
        Assert.NotNull(file.ParseText(file.CurrentText).FindBlock("BotWeaponWeights"));
    }

    [Theory]
    [InlineData("0", "1")]
    [InlineData("7", "2")]
    public void BotForceAndWeightRespectOtherGroups(string rank, string side)
    {
        const string suffix = "EmotionalAttachment\n{\n friend 1\n}\nChatGreeting\n{\n hello there\n}\n";
        var (file, draft) = Open("jkb", "GeneralBotInfo\n{\n accuracy 3.40\n camper 0\n}\nBotWeaponWeights\n{\n WP_SABER 2\n}\n" + suffix);
        Set(draft, "forceinfo", rank);
        Set(draft, "WP_SABER", "9");
        draft.Side = "3";
        draft.Preview();
        Assert.False(draft.CanApply);
        draft.Side = side;
        draft.Preview();
        Assert.True(draft.Apply(), draft.Result);
        string packed = file.Document.FindBlock("GeneralBotInfo")!.Children.OfType<FaKeyValueToken>().Single(t => t.Key == "forceinfo").Value;
        Assert.StartsWith($"{rank}-{side}-", packed);
        Assert.Empty(ForceInfo.Validate(packed));
        Assert.Contains("accuracy 3.40\n camper 0", file.EditedText);
        Assert.Contains("WP_SABER 9", file.EditedText);
        Assert.EndsWith(suffix, file.EditedText);
    }

    [Theory]
    [InlineData("veh", "car\n{\n armor 110\n malfunctionArmorLevel 50\n model x\n}\n", "armor", "40", "150", "110")]
    [InlineData("wpn", "{\n weaponclass abc\n baseweapon other\n ammolowcount 10\n}\n", "ammolowcount", "201", "20", "10")]
    public void PrototypesRejectConflictsAndReplaceOnlyOptedInValue(string ext, string source, string key, string bad, string good, string old)
    {
        var (file, draft) = Open(ext, source, 0);
        var row = Set(draft, key, bad);
        draft.Preview();
        Assert.False(draft.Apply());
        row.Minimum = row.Maximum = good;
        draft.Preview();
        Assert.True(draft.Apply(), draft.Result);
        Assert.Equal(source.Replace(old, good), file.EditedText);
    }

    [Fact]
    public void WeightedPoolsAndStepsValidateBeforeDrawing()
    {
        var fixedValue = GenerationSampler.Numbers(new(0.05m,
            [WeightedRange.Value(0.10m, 0), WeightedRange.Value(0.15m)]), 0, 1);
        Assert.Equal(0.15m, fixedValue(new(4)));
        var draw = GenerationSampler.Numbers(new(10), 83, 105);
        Assert.Equal(new decimal[] { 90, 100 }, Enumerable.Range(0, 100).Select(i => draw(new(i))).Distinct().Order());
        Assert.Contains("multiple", Assert.Throws<ArgumentException>(() => GenerationSampler.Numbers(new(10), 91, 99)).Message);
        Assert.Throws<ArgumentException>(() => GenerationSampler.Abilities([new("x", -1)], ["x"], 1, 1));
        Assert.Throws<ArgumentException>(() => GenerationSampler.Abilities([new("x", 0)], ["x"], 1, 1));
        Assert.Throws<ArgumentException>(() => GenerationSampler.Abilities(
            [new("x", 1, Inclusion.Required, 1, "a"), new("y", 1, Inclusion.Required, 1, "a")], ["x", "y"], 2, 2));
        var pick = GenerationSampler.Abilities([new("x", Mode: Inclusion.Required), new("y", Mode: Inclusion.Excluded),
            new("z", Probability: 0)], ["x", "y", "z"], 1, 1);
        Assert.Equal(["x"], pick(new(1), 1)!);
    }

    [Fact]
    public void DuelistFavorsSaberTraitsAndDamageWithoutChangingPowerWeights()
    {
        var profile = TestApp.LoadLoose(WriteText("unit.mbch",
            "ClassInfo\n{\n name example\n}\nWeaponInfo1\n{\n customAmmo 25\n}\n"));
        var templates = TestApp.Templates();
        var power = new PowerProfile();
        string weights = System.Text.Json.JsonSerializer.Serialize(power);
        (int Saber, int Damage) Counts(bool weighted)
        {
            int saber = 0, boosted = 0;
            for (int i = 0; i < 80; i++)
            {
                var file = profile.Files.Single().Snapshot();
                var form = new EntryFormViewModel(file, templates.FindForFile(file.EntryPath)!, templates.Enums,
                    profile.Assets, () => { }, profile: profile, power: power);
                var draft = form.CreateRandomizer();
                Set(draft, "attributes", "1");
                Set(draft, "customAmmo", "90");
                Set(draft, "saberSpecialDamage", "0").Maximum = "2";
                draft.UseDuelist = weighted;
                draft.Cap = "9999";
                draft.Seed = i.ToString(CultureInfo.InvariantCulture);
                draft.Preview();
                Assert.True(draft.Apply(), draft.Result);
                var values = new ClassInfoValues(file.ParseText(file.CurrentText));
                if (values.List("attributes").Single().Name.Contains("SABER", StringComparison.OrdinalIgnoreCase)) saber++;
                if (decimal.Parse(values["saberSpecialDamage"], CultureInfo.InvariantCulture) > 1) boosted++;
            }
            return (saber, boosted);
        }
        var uniform = Counts(false);
        var duelist = Counts(true);
        Assert.True(duelist.Saber > uniform.Saber && duelist.Damage > uniform.Damage);
        Assert.Equal(duelist, Counts(true));
        Assert.Equal(weights, System.Text.Json.JsonSerializer.Serialize(power));
        var draft = TestApp.CreateForm(profile, profile.Files.Single()).CreateRandomizer();
        Set(draft, "attributes", "1");
        draft.Cap = "-1";
        draft.Preview();
        Assert.False(draft.Apply());
    }
}
