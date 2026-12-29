using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

/// <summary>AUD-10: limits that exist only as text warn instead of erroring, and
/// browsing never rewrites the authorised values.</summary>
public class DescribedLimitsTests
{
    private static readonly EnumDataService Enums = TestApp.Enums();
    private static readonly TemplateService Templates = TestApp.Templates(Enums);
    private static readonly FormatTemplate Mbch = Templates.FindForExtension(".mbch")!;
    private static readonly FormatTemplate Siege = Templates.FindForExtension(".siege")!;

    private static IEnumerable<FieldTemplate> Flatten(IEnumerable<FieldTemplate> fields) =>
        fields.SelectMany(f => new[] { f }.Concat(Flatten(f.Fields)));

    private static FieldTemplate Field(FormatTemplate template, string key) =>
        Flatten(template.Fields).First(f => f.Field.Equals(key, StringComparison.OrdinalIgnoreCase));

    private static ValidationIssue? Validate(FieldTemplate field, string value) =>
        MbchValidator.ValidateValue(field.Field, value, field, Enums);

    private static void AssertWarning(FieldTemplate field, string value)
    {
        var issue = Validate(field, value);
        Assert.NotNull(issue);
        Assert.False(issue.IsError, $"expected a warning for '{value}', got: {issue.Message}");
    }

    private static void AssertOk(FieldTemplate field, params string[] values)
    {
        foreach (string value in values)
        {
            Assert.True(Validate(field, value) == null,
                $"expected no issue for '{value}' on {field.Field}");
        }
    }

    // ---- Warning bounds -------------------------------------------------------

    [Theory]
    [InlineData("HandShaderRed")]
    [InlineData("HandShaderGreen")]
    [InlineData("HandShaderBlue")]
    [InlineData("HandShader2Red")]
    [InlineData("HandShader2Green")]
    [InlineData("HandShader2Blue")]
    public void HandShaderColours_WarnOutside0To255(string key)
    {
        var field = Field(Mbch, key);
        Assert.Equal(0, field.WarningMin);
        Assert.Equal(255, field.WarningMax);
        AssertOk(field, "0", "255", "12.5", "128");
        AssertWarning(field, "-1");
        AssertWarning(field, "256");
    }

    [Theory]
    [InlineData("customred")]
    [InlineData("customgreen")]
    [InlineData("customblue")]
    [InlineData("customred_3")]
    [InlineData("customgreen_20")]
    public void CustomTints_CarryNoWarningBounds(string key)
    {
        // Shipped files author tint values above 1 (for example 255, 140, 80), so the
        // described 0-to-1 range stays guidance only and these fields keep no limit.
        var field = Field(Mbch, key);
        Assert.Null(field.WarningMin);
        Assert.Null(field.WarningMax);
        AssertOk(field, "0", "1", "0.5", "255", "140", "80");
    }

    // ---- Number lists ---------------------------------------------------------

    [Theory]
    [InlineData("rect")]
    [InlineData("mappos")]
    public void SiegeNumberLists_RequireFourSpaceSeparatedNumbers(string key)
    {
        var field = Field(Siege, key);
        Assert.Equal(4, field.NumberListCount);
        Assert.Equal(" ", field.NumberListSeparator);
        AssertOk(field, "1 2 3 4", "1  2   3    4", "-10 0 640 480", "1.5 2 3 4");
        AssertWarning(field, "1 2 3");
        AssertWarning(field, "1 2 3 4 5");
        AssertWarning(field, "1 2 x 4");
    }

    [Fact]
    public void RankLists_RequireThreeCommaSeparatedNumbersWithOmittedSlots()
    {
        var whole = Field(Mbch, "rankHealth");
        Assert.Equal(3, whole.NumberListCount);
        Assert.Equal(",", whole.NumberListSeparator);
        Assert.True(whole.NumberListAllowOmitted);
        Assert.True(whole.WholeNumbers);
        AssertOk(whole, "100,200,300", "100,,300", ",,", "100, 200 , 300", "-5,0,10");
        AssertWarning(whole, "100,200");
        AssertWarning(whole, "100,200,300,400");
        AssertWarning(whole, "100,x,300");
        AssertWarning(whole, "100,1.5,300");

        var fractional = Field(Mbch, "rankForceRegen");
        Assert.False(fractional.WholeNumbers);
        AssertOk(fractional, "1.5,,2.5", "1,2,3");
        AssertWarning(fractional, "1.5,x,2.5");
    }

    [Theory]
    [InlineData("jetpackJetOffset")]
    [InlineData("jetpackJetAngles")]
    [InlineData("jetpackJet2Offset")]
    [InlineData("jetpackJet2Angles")]
    public void JetpackLists_RequireThreeCommaSeparatedNumbers(string key)
    {
        var field = Field(Mbch, key);
        Assert.Equal(3, field.NumberListCount);
        Assert.Equal(",", field.NumberListSeparator);
        Assert.False(field.NumberListAllowOmitted);
        AssertOk(field, "0,0,21", "0, 90, 180");
        AssertWarning(field, "0,0");
        AssertWarning(field, "0,,21");
        AssertWarning(field, "a,b,c");
    }

    // ---- NPC name length ------------------------------------------------------

    [Theory]
    [InlineData("spawnerNPC")]
    [InlineData("roundNPC")]
    public void NpcNames_WarnAbove63Bytes(string key)
    {
        var field = Field(Mbch, key);
        Assert.Equal(63, field.WarningLength);
        Assert.Equal("bytes", field.LengthUnit);
        Assert.Equal("npc", field.RefKind);

        ValidationIssue? Check(string value) =>
            MbchValidator.ValidateValue(key, value, field, Enums, true, Encoding.UTF8);

        Assert.Null(Check(new string('a', 63)));
        var over = Check(new string('a', 64));
        Assert.NotNull(over);
        Assert.False(over.IsError);
        Assert.Contains("63", over.Message);
        // Two names that are equal in the first 63 bytes collide in the game buffer.
        string prefix = new string('a', 63);
        Assert.NotNull(Check(prefix + "alpha"));
        Assert.NotNull(Check(prefix + "omega"));
        // Length counts bytes: 32 two-byte letters are 64 bytes.
        Assert.Null(Check(string.Concat(Enumerable.Repeat("\u00e9", 31))));
        Assert.NotNull(Check(string.Concat(Enumerable.Repeat("\u00e9", 32))));
    }

    [Fact]
    public void AlreadyDescribedSwitches_KeepTheirDeclarations()
    {
        Assert.Equal("bool", Field(Mbch, "isCustomBuild").Type);
        var weaponInfo = Mbch.Fields.Single(f => f.Field == "WeaponInfo");
        var primFire = weaponInfo.Fields.Single(f => f.Field == "primFireEnabled");
        Assert.Equal("bool", primFire.Type);
        Assert.Equal("1", primFire.Default);
        Assert.Equal("enumFlags", Field(Mbch, "meleeMoves").Type);
    }

    // ---- Blade colours --------------------------------------------------------

    [Theory]
    [InlineData("sabercolor")]
    [InlineData("saber2color")]
    [InlineData("sabercolor_1")]
    [InlineData("saber2color_20")]
    public void BladeColours_OnlyDecimalHuesWarnOutside0To1(string key)
    {
        var field = Field(Mbch, key);
        Assert.True(field.BladeColor);
        // Whole numbers name fixed colours and never warn, however large.
        AssertOk(field, "0", "1", "2", "7");
        // Decimals inside 0 to 1 are hues; 1.0 stays a different token from 1.
        AssertOk(field, "0.0", "0.6", "1.0");
        AssertWarning(field, "1.2");
        AssertWarning(field, "-0.5");
        AssertWarning(field, "2.5");
    }

    // ---- Browsing changes nothing ---------------------------------------------

    private static (EntryFormViewModel Form, GameFile File) OpenMbch(string text)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t", Kind = GameKind.MB2 });
        var file = new GameFile(Encoding.UTF8.GetBytes(text), "a.mbch", null, "a.mbch", 0);
        profile.AddFile(file);
        var form = new EntryFormViewModel(file, Mbch, Enums, profile.Assets, () => { }, profile: profile);
        return (form, file);
    }

    [Fact]
    public void BrowsingBladeColourAndGlowValues_ChangesNothing()
    {
        const string raw = "ClassInfo\r\n{\r\n\tname\t\"A\"\r\n\tsabercolor\t1.0\r\n}\r\n" +
                           "ForceInfo0\r\n{\r\n\tHandShaderRed\t256\r\n}\r\n";
        var (form, file) = OpenMbch(raw);
        form.Commit();
        Assert.Equal(raw, file.Document.Serialize());
    }
}
