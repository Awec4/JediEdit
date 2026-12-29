using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

/// <summary>AUD-21: numeric fields with named values. The document keeps the authored
/// number (including unknown ones and leading zeros); only the form offers names.</summary>
public class NumericEnumTests
{
    private static readonly EnumDataService Enums = TestApp.Enums();
    private static readonly TemplateService Templates = TestApp.Templates(Enums);
    private static readonly FormatTemplate Mbch = Templates.FindForExtension(".mbch")!;
    private static readonly FormatTemplate Vwp = Templates.FindForExtension(".vwp")!;

    private static FieldTemplate TypeCharge =>
        Mbch.Fields.Single(f => f.Field == "WeaponInfo").Fields.Single(f => f.Field == "typeCharge");

    private static FieldTemplate MbSpecialWeapon =>
        Vwp.Fields.Single(f => f.Field == "MBSpecialWeapon");

    private static ValidationIssue? Validate(FieldTemplate field, string value) =>
        MbchValidator.ValidateValue(field.Field, value, field, Enums);

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("2")]
    [InlineData("01")]
    public void TypeCharge_KnownNumbersValidate(string value)
    {
        Assert.True(TypeCharge.NumericEnum);
        Assert.True(TypeCharge.WarnUnknownNumericValue);
        Assert.Null(Validate(TypeCharge, value));
    }

    [Fact]
    public void TypeCharge_UnknownNumberWarnsWithoutError()
    {
        var issue = Validate(TypeCharge, "7");
        Assert.NotNull(issue);
        Assert.False(issue.IsError);
        Assert.Contains("no known name", issue.Message);
        // Not a number at all is still an error.
        var invalid = Validate(TypeCharge, "abc");
        Assert.NotNull(invalid);
        Assert.True(invalid.IsError);
    }

    [Fact]
    public void MbSpecialWeapon_OnlyCode1IsNamedAndOthersPassSilently()
    {
        Assert.True(MbSpecialWeapon.NumericEnum);
        Assert.False(MbSpecialWeapon.WarnUnknownNumericValue);
        Assert.Null(Validate(MbSpecialWeapon, "1"));
        Assert.Null(Validate(MbSpecialWeapon, "7"));
        Assert.Null(Validate(MbSpecialWeapon, "42"));
    }

    private static EnumFieldViewModel Editor(FieldTemplate field, string value)
    {
        var editor = FieldViewModelFactory.Create(field, value, Enums, new AssetIndex(), false, () => { });
        return Assert.IsType<EnumFieldViewModel>(editor);
    }

    [Fact]
    public void TypeCharge_FormOffersNamedNumbers()
    {
        var editor = Editor(TypeCharge, "1");
        Assert.Equal(["0", "1", "2"], editor.Options.Select(o => o.Value));
        Assert.Contains("None", editor.Options[0].Label);
        Assert.Contains("Start", editor.Options[1].Label);
        Assert.Contains("Continue", editor.Options[2].Label);
        Assert.Equal("1", editor.Selected!.Value);
        Assert.False(editor.IsDirty);
    }

    [Fact]
    public void TypeCharge_FormKeepsUnknownAndLeadingZeroTokens()
    {
        var unknown = Editor(TypeCharge, "7");
        Assert.Equal("7", unknown.Value);
        Assert.Equal("7", unknown.Selected!.Value);
        Assert.Contains("unlisted", unknown.Selected.Label);
        Assert.False(unknown.IsDirty);

        var leadingZero = Editor(TypeCharge, "01");
        Assert.Equal("01", leadingZero.Value);
        Assert.Equal("1", leadingZero.Selected!.Value);
        Assert.False(leadingZero.IsDirty);
    }

    [Fact]
    public void MbSpecialWeapon_FormOffersTheKnownCode()
    {
        var editor = Editor(MbSpecialWeapon, "1");
        Assert.Equal(["1"], editor.Options.Select(o => o.Value));
        Assert.Contains("droideka shield discharge", editor.Options[0].Label, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("1", editor.Selected!.Value);

        var other = Editor(MbSpecialWeapon, "9");
        Assert.Equal("9", other.Value);
        Assert.Equal("9", other.Selected!.Value);
    }

    private static (EntryFormViewModel Form, GameFile File) OpenMbch(string text)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t", Kind = GameKind.MB2 });
        var file = new GameFile(Encoding.UTF8.GetBytes(text), "a.mbch", null, "a.mbch", 0);
        profile.AddFile(file);
        var form = new EntryFormViewModel(file, Mbch, Enums, profile.Assets, () => { }, profile: profile);
        return (form, file);
    }

    private static string WeaponInfo(string lines) =>
        "ClassInfo\r\n{\r\n\tname\t\"A\"\r\n}\r\nWeaponInfo0\r\n{\r\n" + lines + "}\r\n";

    [Fact]
    public void BrowsingTypeCharge_ChangesNothing()
    {
        foreach (string authored in new[] { "7", "01" })
        {
            string raw = WeaponInfo($"\ttypeCharge\t{authored}\r\n");
            var (form, file) = OpenMbch(raw);
            form.Commit();
            Assert.Equal(raw, file.Document.Serialize());
        }
    }

    [Fact]
    public void ChoosingANamedTypeCharge_WritesTheNumber()
    {
        string raw = WeaponInfo("\ttypeCharge\t1\r\n");
        var (form, file) = OpenMbch(raw);
        var list = form.BlockLists.Single(b => b.BlockName == "WeaponInfo");
        var editor = Assert.IsType<EnumFieldViewModel>(
            Assert.Single(list.Instances).Fields.Single(f => f.Key == "typeCharge"));
        editor.Selected = editor.Options.Single(o => o.Value == "2");
        form.Commit();
        var block = file.Document.FindBlock("WeaponInfo0")!;
        Assert.Equal("2", block.Children.OfType<FaKeyValueToken>()
            .Single(t => t.Key == "typeCharge").Value);
    }

    [Fact]
    public void UnknownTypeCharge_GetsAWarningWithoutACanonicalFix()
    {
        var doc = FaParser.Parse(WeaponInfo("\ttypeCharge\t7\r\n"));
        var issues = FileDiagnosticsService.Scan(doc, Mbch, Enums);
        var issue = Assert.Single(issues, i => i.Key == "typeCharge");
        Assert.Equal(DiagnosticSeverity.Warning, issue.Severity);
        Assert.Equal(DiagnosticFixKind.None, issue.FixKind);
        Assert.Null(issue.CanonicalValue);
    }
}
