using System;
using System.IO;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// M10: conditional form fields - visibleWhen rules and variant-slot chains.
/// Hidden fields keep their pending edits and document values; visibility
/// evaluation alone never commits anything.
/// </summary>
public class ConditionalFieldTests
{
    private static readonly string TempRoot =
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jediedit-tests", Guid.NewGuid().ToString("N"));

    private static (EntryFormViewModel Form, GameFile File) BuildForm(
        string classInfoBody, FormatTemplate template)
    {
        string text = "//t\r\nClassInfo\r\n{\r\n" + classInfoBody + "}\r\n";
        string path = System.IO.Path.Combine(TempRoot, Guid.NewGuid().ToString("N") + ".mbch");
        System.IO.Directory.CreateDirectory(TempRoot);
        System.IO.File.WriteAllText(path, text);

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        var file = new GameFile(
            System.Text.Encoding.UTF8.GetBytes(text), "cond.mbch", null, path, 0);
        profile.AddFile(file);

        var form = new EntryFormViewModel(
            file, template,
            new EnumDataService(System.IO.Path.Combine(TestPaths.RepoRoot, "Templates", "enums")),
            profile.Assets,
            () => { });
        return (form, file);
    }

    private static FieldTemplate GateField() => new()
    {
        Field = "isCustomBuild",
        Label = "Is Custom Build",
        Type = "int"
    };

    [Fact]
    public void VisibleWhen_Equal_HidesAndShowsWithLiveEdits()
    {
        var template = new FormatTemplate
        {
            Header = new TemplateHeaderRef { Block = "ClassInfo" },
            Sections = [new TemplateSection { Title = "Custom", Fields = ["isCustomBuild", "mbPoints"] }],
            Fields =
            [
                GateField(),
                new FieldTemplate
                {
                    Field = "mbPoints",
                    Label = "MB Points",
                    Type = "int",
                    VisibleWhen = new FieldVisibilityCondition { Field = "isCustomBuild", Equal = "1" }
                }
            ]
        };

        var (form, _) = BuildFormWith(
            "\tname\t\t\"cond\"\r\n\tisCustomBuild\t\t0\r\n\tmbPoints\t\t10\r\n", template);

        var gate = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "isCustomBuild");
        var dependent = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "mbPoints");

        Assert.False(dependent.IsVisible); // authored 0 → hidden

        gate.Value = "1"; // live edit shows the dependent field
        Assert.True(dependent.IsVisible);

        gate.Value = "0";
        Assert.False(dependent.IsVisible);
    }

    [Fact]
    public void VisibleWhen_NotEmpty()
    {
        var template = new FormatTemplate
        {
            Header = new TemplateHeaderRef { Block = "ClassInfo" },
            Sections = [new TemplateSection { Title = "S", Fields = ["name", "customveh"] }],
            Fields =
            [
                new FieldTemplate { Field = "name", Label = "Name", Type = "string" },
                new FieldTemplate
                {
                    Field = "customveh",
                    Label = "Custom Vehicle",
                    Type = "string",
                    VisibleWhen = new FieldVisibilityCondition { Field = "name", NotEmpty = true }
                }
            ]
        };

        var (form, _) = BuildFormWith("", template); // no name key → empty
        var name = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name");
        var dependent = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "customveh");

        Assert.False(dependent.IsVisible);

        name.Value = "some_name";
        Assert.True(dependent.IsVisible);
    }

    [Fact]
    public void VariantChain_SlotHiddenUntilPreviousSlotPopulated()
    {
        var template = new FormatTemplate
        {
            Header = new TemplateHeaderRef { Block = "ClassInfo" },
            Sections = [new TemplateSection { Title = "Model", Fields = ["model_1", "model_2"] }],
            Fields =
            [
                new FieldTemplate { Field = "model_1", Label = "Model 1", Type = "string", VariantGroup = "model" },
                new FieldTemplate { Field = "model_2", Label = "Model 2", Type = "string", VariantGroup = "model" }
            ]
        };

        var (form, _) = BuildFormWith("\tname\t\t\"cond\"\r\n", template);
        var slot1 = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "model_1");
        var slot2 = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "model_2");

        Assert.True(slot1.IsVisible);
        Assert.False(slot2.IsVisible); // model_1 empty → slot 2 hidden

        slot1.Value = "stormtrooper";
        Assert.True(slot2.IsVisible);

        slot1.Value = "";
        Assert.False(slot2.IsVisible);
    }

    [Fact]
    public void HiddenDirtyField_KeepsPendingEditAndCommitsIt()
    {
        var template = new FormatTemplate
        {
            Header = new TemplateHeaderRef { Block = "ClassInfo" },
            Sections = [new TemplateSection { Title = "Custom", Fields = ["isCustomBuild", "mbPoints"] }],
            Fields =
            [
                GateField(),
                new FieldTemplate
                {
                    Field = "mbPoints",
                    Label = "MB Points",
                    Type = "int",
                    VisibleWhen = new FieldVisibilityCondition { Field = "isCustomBuild", Equal = "1" }
                }
            ]
        };

        var (form, file) = BuildFormWith(
            "\tname\t\t\"cond\"\r\n\tisCustomBuild\t\t1\r\n\tmbPoints\t\t10\r\n", template);

        var gate = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "isCustomBuild");
        var dependent = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "mbPoints");

        Assert.True(dependent.IsVisible);
        dependent.Value = "42"; // dirty while visible
        gate.Value = "0";       // now hidden
        Assert.False(dependent.IsVisible);
        Assert.Equal("42", dependent.Value); // pending edit survives hiding

        form.Commit(); // the hidden field's edit is still applied
        Assert.Contains("mbPoints\t\t42", file.CurrentText);
    }

    [Fact]
    public void RegeneratedMbchTemplate_HasVisibilityRules()
    {
        var templates = new TemplateService(
            System.IO.Path.Combine(TestPaths.RepoRoot, "Templates", "formats"),
            new EnumDataService(System.IO.Path.Combine(TestPaths.RepoRoot, "Templates", "enums")));
        var template = templates.FindForExtension(".mbch")!;

        // Variant chaining on the model family.
        var model2 = template.Fields.Single(f => f.Field == "model_2");
        Assert.Equal("model", model2.VariantGroup);

        // Custom-build gating.
        var mbPoints = template.Fields.Single(f => f.Field == "mbPoints");
        Assert.NotNull(mbPoints.VisibleWhen);
        Assert.Equal("isCustomBuild", mbPoints.VisibleWhen!.Field);

        var defaultSpec = template.Fields.Single(f => f.Field == "defaultSpec");
        Assert.Equal("hasCustomSpec", defaultSpec.VisibleWhen!.Field);

        // The base fields stay unconditioned.
        Assert.Null(template.Fields.Single(f => f.Field == "model").VisibleWhen);
        Assert.Null(template.Fields.Single(f => f.Field == "name").VisibleWhen);
    }

    [Fact]
    public void Games_RestrictsFieldVisibilityToMatchingProfile()
    {
        var template = new FormatTemplate
        {
            Header = new TemplateHeaderRef { Block = "ClassInfo" },
            Sections = [new TemplateSection { Title = "Custom", Fields = ["name", "mb2Field"] }],
            Fields =
            [
                new FieldTemplate { Field = "name", Label = "Name", Type = "string" },
                new FieldTemplate
                {
                    Field = "mb2Field",
                    Label = "MB2 Field",
                    Type = "int",
                    Games = ["mb2"]
                }
            ]
        };

        var (jaForm, _) = BuildFormWith("\tname\t\t\"cond\"\r\n\tmb2Field\t\t1\r\n", template, GameKind.JA);
        Assert.False(jaForm.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "mb2Field").IsVisible);

        var (mb2Form, _) = BuildFormWith("\tname\t\t\"cond\"\r\n\tmb2Field\t\t1\r\n", template, GameKind.MB2);
        Assert.True(mb2Form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "mb2Field").IsVisible);
    }

    private static (EntryFormViewModel Form, GameFile File) BuildFormWith(
        string classInfoBody, FormatTemplate? template = null, GameKind kind = GameKind.JA)
    {
        string text = "//t\r\nClassInfo\r\n{\r\n" + classInfoBody + "}\r\n";
        string path = System.IO.Path.Combine(TempRoot, Guid.NewGuid().ToString("N") + ".mbch");
        System.IO.Directory.CreateDirectory(TempRoot);
        System.IO.File.WriteAllText(path, text);

        var profile = new GameProfile(new ProfileSettings { Name = "t", Kind = kind });
        var file = new GameFile(
            System.Text.Encoding.UTF8.GetBytes(text), "cond.mbch", null, path, 0);
        profile.AddFile(file);

        var form = new EntryFormViewModel(
            file,
            template ?? throw new ArgumentNullException(nameof(template)),
            new EnumDataService(System.IO.Path.Combine(TestPaths.RepoRoot, "Templates", "enums")),
            profile.Assets,
            () => { },
            profile: profile);
        return (form, file);
    }
}
