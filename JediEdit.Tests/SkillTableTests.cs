using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class SkillTableTests : TempFolderTests
{
    internal const string Skills = "ClassInfo\r\n{\r\nname Test\r\nisCustomBuild 1\r\nmbPoints 12\r\n" +
        "c_att_0 \"mb_att_pistol| Arc |0,-1,4|Keep\" // original\r\nc_att_names_0 \"Hidden\"\r\n" +
        "c_att_skill_1 MB_ATT_BLASTER\r\nc_att_names_1 \"Other\"\r\nc_att_ranks_1 2,4\r\n" +
        "c_att_skill_2 -1\r\nc_att_skill_3 MB_ATT_INVALID\r\nc_att_exclusive \"0,1\"\r\n}\r\n";

    [Fact]
    public async Task PackedSlot_RejectsSeparatorsUntilAllCellsAreCorrected()
    {
        var vm = TestApp.CreateViewModel();
        var file = vm.Open(WriteText("skills.mbch", Skills)).Files.Single();
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var form = vm.Form!;
        var row = form.Sections.Single(s => s.Skills != null).Skills!.Rows[0];
        var line = form.Field("c_att_0");
        string original = line.Value;
        row.Skill = "a|b";
        row.Title = "c|d";
        row.Costs = "1|2";
        row.Description = "Keep|this";
        form.Commit();
        Assert.Contains("|", line.Error);
        Assert.True(form.HasRejectedValue);
        Assert.Equal(original, line.Value);
        Assert.Equal(Skills, file.CurrentText);
        Assert.False(file.HasPendingEdits);
        row.Skill = "mb_att_pistol";
        row.Title = " Arc ";
        form.Commit();
        Assert.True(line.HasError);
        Assert.Equal(Skills, file.CurrentText);
        row.Costs = "1,2";
        Assert.False(line.HasError);
        form.Commit();
        Assert.Equal(Skills.Replace("0,-1,4|Keep", "1,2|Keep|this"), file.CurrentText);
    }

    [Fact]
    public async Task SkillTable_MixedAndSeparateSlotsKeepTheirRepresentationAndFollowRawEdits()
    {
        var vm = TestApp.CreateViewModel();
        var file = vm.Open(WriteText("skills.mbch", Skills)).Files.Single();
        await vm.TrySelectRowAsync(vm.Rows.Single());
        SkillTableViewModel Table() => vm.Form!.Sections.Single(s => s.Skills != null).Skills!;
        var table = Table();
        Assert.Equal(45, table.Rows.Count);
        Assert.Equal(2, table.Rows.Count(r => r.Visible));
        Assert.True(table.Rows[0].Mixed);
        Assert.Equal(4, table.Rows[0].Total);
        Assert.Contains("Highest price 6", table.Summary);
        table.ShowEmpty = true;
        Assert.All(table.Rows, r => Assert.True(r.Visible));
        vm.Form!.Commit();
        Assert.Equal(Skills, file.CurrentText);
        Assert.False(file.HasPendingEdits);
        table.Rows[0].Description = "Changed";
        table.Rows[1].Costs = "2,7";
        vm.Form.Commit();
        Assert.Equal(Skills.Replace("Keep", "Changed").Replace("2,4", "2,7"), file.CurrentText);
        Assert.Contains("Highest price 9", table.Summary);
        vm.ApplyEditorText(file.CurrentText.Replace("Other", "Updated"));
        Assert.Equal("Updated", Table().Rows[1].Title);
        vm.ApplyEditorText(file.CurrentText.Replace("name Test", "name Test\r\nc_att_4 \"\""));
        Table().ShowEmpty = true;
        Table().Rows[4].Costs = "|";
        Table().Rows[4].Costs = "";
        Assert.Equal("", Table().Rows[4].CombinedField.Value);
        Table().Rows[4].Skill = "MB_ATT_PISTOL";
        Table().Rows[4].Title = "Fourth";
        Table().Rows[5].Skill = "MB_ATT_PISTOL";
        vm.Form!.Commit();
        Assert.Contains("c_att_4 \"MB_ATT_PISTOL|Fourth\"", file.CurrentText);
        Assert.DoesNotContain("c_att_skill_4", file.CurrentText);
        Assert.Contains("c_att_skill_5", file.CurrentText);
    }
}

public sealed partial class KeyboardAccessTests
{
    [Fact]
    public Task SkillTable_TabCommitsAndMovesToNextCell() => Run(async () =>
    {
        var (vm, window) = Open(Write("test.mbch", SkillTableTests.Skills));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        vm.Form!.SelectedTab = vm.Form.Sections.Single(s => s.Skills != null);
        Dispatcher.UIThread.RunJobs();
        var title = Find<TextBox>(window, b => AutomationProperties.GetName(b) == "Skill 0 title");
        title.Focus();
        title.Text = "Bad|title";
        Dispatcher.UIThread.RunJobs();
        var error = Find<TextBlock>(window, t => t.Text?.StartsWith("Remove |", StringComparison.Ordinal) == true &&
            t.DataContext is SkillRowViewModel);
        Assert.True(error.IsEffectivelyVisible);
        Assert.Equal(SkillTableTests.Skills, vm.SelectedRow!.Entry.File.CurrentText);
        title.Text = "By keyboard";
        Press(window, PhysicalKey.Tab);
        Assert.False(error.IsEffectivelyVisible);
        Assert.True(Find<TextBox>(window, b => AutomationProperties.GetName(b) == "Skill 0 rank costs").IsFocused);
        Assert.Contains("|By keyboard|", vm.SelectedRow!.Entry.File.CurrentText);
        window.Close();
    });
}
