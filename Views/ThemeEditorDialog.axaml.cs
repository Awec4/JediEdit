using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class ThemeEditorDialog : Window
{
    private readonly SettingsDialogViewModel _settings = null!;
    private readonly ThemeEditorViewModel _editor = null!;

    public ThemeEditorDialog() => InitializeComponent();

    internal ThemeEditorDialog(SettingsDialogViewModel settings, ThemeEditorViewModel editor, bool offerCopy = false) : this()
    {
        _settings = settings;
        _editor = editor;
        SaveCopy.IsVisible = offerCopy;
        DataContext = editor;
        UpdateSample();
        editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(editor.Preview)) UpdateSample();
        };
    }

    private void UpdateSample()
    {
        // A plain draft must shadow any Fun radius from the application palette.
        var preview = _editor.Preview;
        if (!preview.ContainsKey("ControlCornerRadius") &&
            Application.Current!.Styles.TryGetResource("ControlCornerRadius", _editor.Variant, out var radius))
            preview["ControlCornerRadius"] = radius;
        Sample.Resources = preview;
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();
    private void OnReset(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ThemeColorViewModel c }) c.Reset();
    }
    private void OnResetAll(object? sender, RoutedEventArgs e) => _editor.Reset(false);
    private void OnRestore(object? sender, RoutedEventArgs e) => _editor.Reset(true);

    private async void OnSave(object? sender, RoutedEventArgs e)
    {
        var file = _editor.Draft;
        if (sender == SaveCopy) file = file with { Id = Guid.NewGuid() };
        bool replace = _settings.Library.Exists(file.Id);
        if (replace)
        {
            string previous = _settings.Library.Find(file.ChoiceId)?.Name ?? "local file";
            var confirm = new ConfirmDialog
            {
                Title = "Replace theme", Action = "Replace theme", IsDestructive = true,
                Message = $"Replace {previous} ({file.Id:D}.json) with {file.Name}? Cancelling Settings cannot undo this."
            };
            if (!await confirm.ShowDialog<bool>(this)) return;
        }
        try
        {
            _settings.SaveTheme(file, replace);
            Close();
        }
        catch (Exception ex)
        {
            await new ConfirmDialog { Title = "Could not save theme", Message = ex.Message, IsNotice = true }.ShowDialog(this);
        }
    }
}
