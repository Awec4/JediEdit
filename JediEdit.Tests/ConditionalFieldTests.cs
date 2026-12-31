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
public class ConditionalFieldTests : TempFolderTests
{
    private (EntryFormViewModel Form, GameFile File) BuildForm(
        string classInfoBody, FormatTemplate template)
    {
        string text = "//t\r\nClassInfo\r\n{\r\n" + classInfoBody + "}\r\n";
        string path = WriteText(Guid.NewGuid().ToString("N") + ".mbch", text);

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        var file = new GameFile(
            System.Text.Encoding.UTF8.GetBytes(text), "cond.mbch", null, path, 0);
        profile.AddFile(file);

        var form = new EntryFormViewModel(
            file, template,
            TestApp.Enums(),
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
        var templates = TestApp.Templates();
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

    private static string[] VisibleTitles(EntryFormViewModel form) =>
        form.VisibleTabs.Select(t => t.GetType().GetProperty("Title")!.GetValue(t) as string ?? "").ToArray();

    [Fact]
    public void SectionTab_HiddenWhenEveryFieldIsHidden_AndReturnsWhenOneShows()
    {
        var template = new FormatTemplate
        {
            Header = new TemplateHeaderRef { Block = "ClassInfo" },
            Sections =
            [
                new TemplateSection { Title = "Gate", Fields = ["isCustomBuild"] },
                new TemplateSection { Title = "Custom", Fields = ["mbPoints"] }
            ],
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

        var (form, _) = BuildFormWith("\tisCustomBuild\t\t0\r\n\tmbPoints\t\t10\r\n", template);
        var gate = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "isCustomBuild");
        var custom = form.Sections.Single(s => s.Title == "Custom");

        Assert.Equal(["Gate"], VisibleTitles(form));
        Assert.Equal(["Gate", "Custom"], form.AllTabs.Select(t => t.Title));
        var unavailable = Assert.Single(form.FindSections("custom"), m => m.Tab == custom && m.Field == null);
        Assert.False(unavailable.Available);
        Assert.Contains("all fields hidden", unavailable.Details);
        Assert.Contains("1 hidden", unavailable.Details);
        Assert.False(Assert.Single(form.FindSections("mb points")).Available);

        gate.Value = "1";
        Assert.Equal(["Gate", "Custom"], VisibleTitles(form));

        Assert.Same(custom.Fields.Single(), Assert.Single(form.FindSections("MBPOINTS")).Field);
        Assert.Contains("1 edited", Assert.Single(form.FindSections("Gate")).Details);
        Assert.Contains("0 hidden", Assert.Single(form.FindSections(""), m => m.Tab == custom).Details);

        // Hiding the selected tab moves selection to the remaining tab.
        form.SelectedTab = custom;
        gate.Value = "0";
        Assert.Equal(["Gate"], VisibleTitles(form));
        Assert.Same(form.Sections.Single(s => s.Title == "Gate"), form.SelectedTab);

        gate.Value = "1";
        Assert.Equal(["Gate", "Custom"], VisibleTitles(form));
        Assert.Same(form.Sections.Single(s => s.Title == "Gate"), form.SelectedTab);
    }

    [Fact]
    public void SectionTab_VariantChainHidingEveryField_HidesTheTab()
    {
        var template = new FormatTemplate
        {
            Header = new TemplateHeaderRef { Block = "ClassInfo" },
            Sections =
            [
                new TemplateSection { Title = "Gate", Fields = ["model_1"] },
                new TemplateSection { Title = "Models", Fields = ["model_2"] }
            ],
            Fields =
            [
                new FieldTemplate { Field = "model_1", Label = "Model 1", Type = "string", VariantGroup = "model" },
                new FieldTemplate { Field = "model_2", Label = "Model 2", Type = "string", VariantGroup = "model" }
            ]
        };

        var (form, _) = BuildFormWith("\tname\t\t\"cond\"\r\n", template);
        var slot1 = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "model_1");

        Assert.Equal(["Gate"], VisibleTitles(form));

        slot1.Value = "stormtrooper";
        Assert.Equal(["Gate", "Models"], VisibleTitles(form));

        slot1.Value = "";
        Assert.Equal(["Gate"], VisibleTitles(form));
    }

    [Fact]
    public void Section_HasVisibleContent_ThroughVisibleFieldsOrRelatedFiles()
    {
        var section = new FormSectionViewModel("Identity");
        var field = new TextFieldViewModel(
            new FieldTemplate { Field = "name", Label = "Name", Type = "string" }, "", false, () => { });
        section.Fields.Add(field);

        Assert.True(section.HasVisibleContent);
        field.IsVisible = false;
        Assert.False(section.HasVisibleContent);

        var team = new GameFile(System.Text.Encoding.UTF8.GetBytes("x"), "team.mbtc", null, null, 0);
        var related = new FormRelatedFileViewModel(team, () => System.Threading.Tasks.Task.CompletedTask);
        section.RelatedFiles.Add(related);
        Assert.True(section.HasVisibleContent);

        section.RelatedFiles.Remove(related);
        Assert.False(section.HasVisibleContent);
    }

    [Fact]
    public void SectionTab_WithRelatedFiles_StaysVisibleWhenEveryFieldIsHidden()
    {
        var template = new FormatTemplate
        {
            Extensions = [".mbch"],
            Header = new TemplateHeaderRef { Block = "ClassInfo" },
            Sections =
            [
                new TemplateSection { Title = "Gate", Fields = ["isCustomBuild"] },
                new TemplateSection { Title = "Identity", Fields = ["mbPoints"] }
            ],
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

        string mbch = WriteText("linked.mbch",
            "ClassInfo\r\n{\r\n\tname\t\t\"linked\"\r\n\tisCustomBuild\t\t0\r\n\tmbPoints\t\t10\r\n}\r\n");
        string mbtc = WriteText("linked.mbtc",
            "name \"linked_team\"\r\nClasses\r\n{\r\n\tclass1 \"linked\"\r\n}\r\n");
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [mbch, mbtc]);
        var file = profile.Files.Single(f => f.FileName == "linked.mbch");

        var form = new EntryFormViewModel(file, template, TestApp.Enums(), profile.Assets,
            () => { }, profile.MapLinks, profile);

        var identity = form.Sections.Single(s => s.Title == "Identity");
        Assert.False(identity.Fields.Single().IsVisible);
        Assert.True(identity.HasRelatedFiles);
        Assert.True(Assert.Single(form.FindSections("Identity")).Available);
        Assert.Contains("Identity", VisibleTitles(form));
    }

    private (EntryFormViewModel Form, GameFile File) BuildFormWith(
        string classInfoBody, FormatTemplate? template = null, GameKind kind = GameKind.JA)
    {
        string text = "//t\r\nClassInfo\r\n{\r\n" + classInfoBody + "}\r\n";
        string path = WriteText(Guid.NewGuid().ToString("N") + ".mbch", text);

        var profile = new GameProfile(new ProfileSettings { Name = "t", Kind = kind });
        var file = new GameFile(
            System.Text.Encoding.UTF8.GetBytes(text), "cond.mbch", null, path, 0);
        profile.AddFile(file);

        var form = new EntryFormViewModel(
            file,
            template ?? throw new ArgumentNullException(nameof(template)),
            TestApp.Enums(),
            profile.Assets,
            () => { },
            profile: profile);
        return (form, file);
    }
}
