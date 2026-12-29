using System.IO.Compression;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using JediEdit.Models.Fa;
using JediEdit.Services;
using JediEdit.ViewModels;
using JediEdit.Views;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
    private string PackAssets(string name, params (string Path, byte[] Data)[] entries)
    {
        string path = Path.Combine(_dir, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var entry in entries)
        {
            using var output = zip.CreateEntry(entry.Path).Open();
            output.Write(entry.Data);
        }
        return path;
    }

    private static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 300 && !done(); i++)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.True(done());
    }

    private static async Task<(AssetBrowserDialog Dialog, AssetBrowserViewModel Browser, Task Closed)> OpenAssets(
        MainViewModel vm, Window window)
    {
        var closed = AssetBrowserDialog.OpenAsync(vm, window);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.IsType<AssetBrowserDialog>(Assert.Single(window.OwnedWindows));
        await Until(() => Find<Button>(dialog, b => Equals(b.Content, "Close")).IsEffectivelyEnabled);
        return (dialog, (AssetBrowserViewModel)dialog.DataContext!, closed);
    }

    private static void PressButton(Window window, string content)
    {
        Assert.True(Find<Button>(window, b => Equals(b.Content, content)).Focus());
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    [Theory]
    [InlineData("notes.txt", "RawTab")]
    [InlineData("class.mbch", "FormTab")]
    [InlineData("models/a.glm", "PreviewTab")]
    public Task Assets_OpenInEditorShowsTheTabAndMovesFocusThere(string asset, string tab) => Run(async () =>
    {
        string source = PackAssets("a.pk3", ("notes.txt", "text"u8.ToArray()), ("models/a.glm", GlmReaderTests.Fixture()),
            ("class.mbch", "ClassInfo\n{\n\tname One\n}\n"u8.ToArray()));
        byte[] original = File.ReadAllBytes(source);
        var (vm, window) = Open();
        await vm.OpenPathsAsync([source], []);
        var (dialog, browser, closed) = await OpenAssets(vm, window);
        browser.Selected = browser.Rows.Single(r => r.GamePath == asset);
        PressButton(dialog, "Open in editor");
        await Until(() => closed.IsCompleted);
        await closed;
        Assert.Empty(window.OwnedWindows);
        var editor = Find<TabControl>(window, t => t.Name == "EditorTabs");
        await Until(() => editor.IsKeyboardFocusWithin);
        Assert.Equal(tab, (editor.SelectedItem as TabItem)?.Name);
        if (tab == "PreviewTab") Assert.Equal(asset, vm.ModelPreview.Path);
        else Assert.Equal(asset, vm.SelectedRow?.Entry.File.EntryPath);
        Assert.DoesNotContain(vm.Rows, r => r.Entry.File.HasPendingEdits);
        Assert.Equal(original, File.ReadAllBytes(source));
        window.Close();
    });

    [Fact]
    public Task Assets_OpenInEditorInspectsOtherFilesAndStaysOpenWithStagedChanges() => Run(async () =>
    {
        var (vm, window) = Open();
        await vm.OpenPathsAsync([PackAssets("a.pk3", ("notes.txt", "text"u8.ToArray()), ("other", [1]))], []);
        var (dialog, browser, closed) = await OpenAssets(vm, window);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "other");
        PressButton(dialog, "Open in editor");
        await Until(() => dialog.OwnedWindows.Count == 1);
        Assert.IsType<AssetInspectorDialog>(dialog.OwnedWindows[0]);
        await Until(() => Find<TextBox>(dialog.OwnedWindows[0], b => b.Name == "Hex").Text?.Length > 0);
        dialog.OwnedWindows[0].Close();

        browser.RenameOrMove("moved");
        browser.Selected = browser.Rows.Single(r => r.GamePath == "notes.txt");
        PressButton(dialog, "Open in editor");
        await Until(() => browser.Status.Contains("Save or revert staged changes first."));
        Assert.True(dialog.IsVisible);
        Assert.True(browser.HasChanges);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "moved");
        browser.Revert();
        dialog.Close();
        await closed;
        window.Close();
    });

    [Fact]
    public Task AssetReview_ReadsFullPathsComparesTextAndKeepsChangesOnCancel() => Run(async () =>
    {
        string folder = string.Join("/", Enumerable.Repeat("a_rather_long_folder_name", 6));
        var (vm, window) = Open();
        await vm.OpenPathsAsync([PackAssets("a.pk3", [("notes.txt", "old"u8.ToArray()),
            .. Enumerable.Range(0, 60).Select(i => ($"{folder}/{i:00}/stone", new byte[] { 1 }))])], []);
        var notes = vm.Rows.Single().Entry.File;
        notes.ReplaceDocument(FaParser.Parse("new"));
        var (dialog, browser, closed) = await OpenAssets(vm, window);
        foreach (var row in browser.Rows.Where(r => r.GamePath != "notes.txt").ToArray())
        {
            browser.Selected = row;
            browser.Delete();
        }

        string target = Path.Combine(_dir, "a_edited.pk3");
        var saving = dialog.ReviewAndSaveAsync(target);
        Dispatcher.UIThread.RunJobs();
        var review = Assert.IsType<AssetReviewDialog>(Assert.Single(dialog.OwnedWindows));
        var list = Find<ListBox>(review);
        Assert.True(list.IsKeyboardFocusWithin);
        Assert.True(list.GetRealizedContainers().Count() < 61);
        Press(review, PhysicalKey.ArrowDown);
        var item = Assert.IsType<ListBoxItem>(list.ContainerFromIndex(1));
        Assert.True(item.IsFocused);
        Assert.Contains($"{folder}/00/stone", AccessibleName(item));
        var compare = Find<Button>(review, b => b.Name == "CompareText");
        Assert.False(compare.IsEnabled);
        Press(review, PhysicalKey.End);
        Assert.Same(notes, Assert.IsType<AssetReviewRow>(list.SelectedItem).Text);
        PressButton(review, "Compare text…");
        var comparison = Assert.IsType<ComparisonDialog>(Assert.Single(review.OwnedWindows));
        await Until(() => comparison.DataContext is FileComparison);
        Assert.False(Find<Button>(comparison, b => b.Name == "RevertAll").IsVisible);
        comparison.Close();

        // Escape closes on the key press, so there is no window left for a release.
        review.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await saving;
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);

        saving = dialog.ReviewAndSaveAsync(target);
        Dispatcher.UIThread.RunJobs();
        PressButton(Assert.Single(dialog.OwnedWindows), "Save");
        await Until(() => saving.IsCompleted);
        await saving;
        Assert.True(File.Exists(target));
        Assert.False(browser.HasChanges);
        Assert.True(notes.HasPendingEdits);
        dialog.Close();
        await closed;
    });

    [Fact]
    public Task Assets_EditModelStagesOnTheSelectedRow() => Run(async () =>
    {
        var (vm, window) = Open();
        await vm.OpenPathsAsync([PackAssets("a.pk3", ("models/ship.glm", GlmReaderTests.Fixture(third: "*exhaust1")))], []);
        var (dialog, browser, closed) = await OpenAssets(vm, window);
        PressButton(dialog, "Edit model…");
        await Until(() => dialog.OwnedWindows.Count == 1);
        var editor = Assert.IsType<VehicleEditorWindow>(dialog.OwnedWindows[0]);
        var stage = Find<Button>(editor, b => b.Name == "SaveModel");
        Assert.Equal("Stage model", stage.Content);
        Assert.False(stage.IsEnabled);
        ((VehicleEditorViewModel)editor.DataContext!).Adjust(System.Numerics.Vector3.UnitX, default);
        Dispatcher.UIThread.RunJobs();
        PressButton(editor, "Stage model");
        await Until(() => dialog.OwnedWindows.Count == 0);
        Assert.Equal("Edit model", browser.Selected?.State);
        browser.Revert();
        dialog.Close();
        await closed;
        window.Close();
    });
}
