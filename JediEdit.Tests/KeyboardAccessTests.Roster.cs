using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using JediEdit.ViewModels;
using JediEdit.Views;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
    [Fact]
    public Task ReviewThemesByKeyboard() => Run(async () =>
    {
        var (vm, window) = Open(Write("class.mbch", "ClassInfo\n{\n name old\n weapons WP_SABER\n maxarmor 120\n}\n"));
        vm.Settings.EntryThemes = [.. JediEdit.Services.EntryTheme.Examples];
        var report = new StatisticsDialog(vm, []);
        var shown = report.ShowDialog(window);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find<ComboBox>(report, c => c.Name == "SourceRange").IsFocused);
        Find<Button>(report, b => b.Name == "Review").Focus();
        Press(report, PhysicalKey.Enter);
        var dialog = Assert.IsType<HeuristicReviewDialog>(Assert.Single(report.OwnedWindows));
        Assert.True(Find<CheckBox>(dialog, c => c.IsFocused).IsFocused);
        var list = Find<ListBox>(dialog, b => b.Name == "Results");
        var summary = Find<SelectableTextBlock>(dialog, t => t.Name == "Summary");
        await Until(() => Find<Button>(dialog, b => b.Name == "Analyze").IsEnabled);
        Assert.Contains("Overlap", summary.Text);
        Assert.True(list.ItemCount > 0, summary.Text);
        Find<TextBox>(dialog, t => t.Name == "Samples").Text = "1";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, list.ItemCount);
        Find<Button>(dialog, b => b.Name == "Analyze").Focus();
        Press(dialog, PhysicalKey.Enter);
        await Until(() => list.ItemCount > 0);
        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Empty(report.OwnedWindows);
        report.Close();
        await shown;
        window.Close();
    });

    [Theory]
    [InlineData("mbtc")]
    [InlineData("team")]
    public Task RosterEscapeDiscardsThePreview(string extension) => Run(async () =>
    {
        var (vm, window) = Open(Write("red." + extension, "name red\nClasses\n{\n class1 old\n}\n"));
        var row = Assert.Single(vm.Rows);
        await vm.TrySelectRowAsync(row);
        Dispatcher.UIThread.RunJobs();
        int before = row.Entry.File.Revision;
        Find<Button>(window, b => b.Name == "GenerateClasses").Focus();
        Press(window, PhysicalKey.Enter);
        var dialog = Assert.IsType<RosterDialog>(Assert.Single(window.OwnedWindows));
        Assert.True(Find<Button>(dialog, b => b.Name == "Browse").IsFocused);
        foreach (var slot in new[] { "class1", "class2" })
        {
            Assert.NotNull(Find<ComboBox>(dialog, c => AutomationProperties.GetName(c) == $"Source class for {slot}"));
            Assert.NotNull(Find<Button>(dialog, b => AutomationProperties.GetName(b) == $"Reroll for {slot}"));
        }
        var draft = Assert.IsType<RosterDraft>(dialog.DataContext);
        Find<Button>(dialog, b => b.Name == "ShowPreview").Focus();
        Press(dialog, PhysicalKey.Enter);
        Assert.True(draft.CanCreate, draft.Result);
        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Empty(window.OwnedWindows);
        Assert.Equal(before, row.Entry.File.Revision);
        Assert.False(Directory.Exists(Path.Combine(draft.Parent, draft.Folder)));
        window.Close();
    });
}
