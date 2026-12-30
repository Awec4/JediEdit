using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using JediEdit.Services;
using JediEdit.Views;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ConflictTrialAndBackKeepTheActiveProfile(bool model) => Run(async () =>
    {
        var main = TestApp.CreateViewModel();
        var profile = main.Open();
        string path = Path.Combine(_dir, "trial.pk3");
        const string modelPath = "models/sample.md3";
        SaveService.SaveNewPackage(path, new Dictionary<string, byte[]>
        {
            ["effects/test.efx"] = "particle\n{\n}\n"u8.ToArray(),
            [modelPath] = Md3ReaderTests.Fixture()
        });
        profile.Settings.Pk3Paths.Add(path);
        Assert.Empty(new ProfileLoader().LoadSavedPaths(profile));
        main.RebuildRows();
        await main.TrySelectRowAsync(Assert.Single(main.Rows));
        if (model) main.SelectionPreview.OpenModel(modelPath);
        var dialog = new AssetChecksDialog(main, true);
        dialog.Show();
        try
        {
            async Task Activate(string label)
            {
                Dispatcher.UIThread.RunJobs();
                Assert.True(Find<Button>(dialog, b => Equals(b.Content, label)).Focus());
                Press(dialog, PhysicalKey.Enter);
                for (int i = 0; i < 200 && !dialog.FindControl<Grid>("Body")!.IsEnabled; ++i) await Task.Delay(10);
                Assert.True(dialog.FindControl<Grid>("Body")!.IsEnabled);
            }
            if (model) dialog.FindControl<ComboBox>("Target")!.SelectedIndex = 1;
            await Activate("Start search");
            Assert.Equal(path, dialog.FindControl<TextBox>("Paths")!.Text);
            Assert.Equal(!model, dialog.FindControl<PreviewPane>("Player")!.IsVisible);
            var area = dialog.FindControl<Grid>("ModelArea")!;
            Assert.Equal(model, area.IsVisible);
            if (model)
            {
                var trial = Assert.IsType<ViewModels.ModelPreviewViewModel>(area.DataContext);
                Assert.NotSame(main.ModelPreview, trial);
                Assert.Equal(modelPath, trial.Path);
            }
            await Activate("Bad");
            Assert.DoesNotContain(path, dialog.FindControl<TextBox>("Paths")!.Text);
            await Activate("Good");
            Assert.Contains("Smallest failing set", dialog.FindControl<TextBlock>("Status")!.Text);
            await Activate("Back");
            Assert.True(dialog.FindControl<StackPanel>("Answers")!.IsVisible);
            Assert.Same(profile, main.GridProfile);
            if (model) Assert.Equal(modelPath, main.ModelPreview.Path);
        }
        finally { dialog.Close(); }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ConflictSearchLeavesPendingEditorsUntouched(bool raw) => Run(async () =>
    {
        var (main, window) = Open(Write("test.mbch", "ClassInfo\n{\n name initial\n}\n"));
        try
        {
            var row = Assert.Single(main.Rows);
            await main.TrySelectRowAsync(row);
            var file = row.Entry.File;
            string original = file.CurrentText;
            var tools = Find<Button>(window, b => Equals(b.Content, "Profile tools"));
            var menu = Assert.IsType<MenuFlyout>(tools.Flyout);
            var search = menu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, "Conflict search…"));
            if (raw) main.Editor.Text = original + "// pending\n";
            else main.Form!.Sections.SelectMany(s => s.Fields).First(f => f.Key == "name").Value = "pending";
            search.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Contains("Save or revert", main.StatusText);
            Assert.Empty(window.OwnedWindows);
            Assert.Equal(original, file.CurrentText);
            Assert.False(file.HasPendingEdits);
            Assert.True(main.HasPendingEditorEdits);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task PinsPersistOnlyInTheChosenStore() => Run(async () =>
    {
        var main = TestApp.CreateViewModel();
        var profile = main.Open(WriteText("test.mbch", "ClassInfo\n{\n name test\n}\n"));
        await main.TrySelectRowAsync(Assert.Single(main.Rows));
        var dialog = new AssetChecksDialog(main, false, new WinnerPins(profile.Settings.Id, _dir));
        dialog.Show();
        try
        {
            var pin = dialog.FindControl<Button>("PinButton")!;
            for (int i = 0; i < 200 && !pin.IsEffectivelyEnabled; ++i) await Task.Delay(10);
            Assert.True(pin.Focus());
            Press(dialog, PhysicalKey.Enter);
            var results = dialog.FindControl<ListBox>("Results")!;
            for (int i = 0; i < 200 && results.ItemCount == 0; ++i) await Task.Delay(10);
            Assert.Equal(1, results.ItemCount);
            var check = Assert.Single(new WinnerPins(profile.Settings.Id, _dir).Check(profile, main.Templates));
            Assert.Empty(check.Changes());
            Assert.False(main.HasUnsavedChanges);
        }
        finally { dialog.Close(); }
    });
    [Fact]
    public Task ExampleDialogShowsVerifiedTextBeforeEnablingExport() => Run(async () =>
    {
        var (main, window) = Open(Write("test.mbch", "ClassInfo\n{\n name private\n badkey bad\n}\n"));
        await main.TrySelectRowAsync(Assert.Single(main.Rows));
        try
        {
            SelectEditorTab(window, "DiagnosticsTab");
            Assert.True(LocationButton(window, "ClassInfo / badkey").Focus());
            Press(window, PhysicalKey.Enter, RawInputModifiers.Shift);
            var dialog = Assert.Single(window.OwnedWindows.OfType<ExampleDialog>());
            var export = dialog.FindControl<Button>("Export")!;
            for (int i = 0; i < 200 && !export.IsEnabled; ++i) await Task.Delay(10);
            Assert.True(export.Focus());
            Assert.Contains(DiagnosticCodes.UnknownKey, dialog.FindControl<TextBlock>("Expected")!.Text);
            Assert.DoesNotContain("private", dialog.FindControl<TextBox>("Sample")!.Text);
            dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.False(dialog.IsVisible);
        }
        finally { window.Close(); }
    });
}
