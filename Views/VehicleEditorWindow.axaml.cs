using System;
using System.ComponentModel;
using System.Numerics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class VehicleEditorWindow : Window
{
    private bool _closing;
    private bool _busy;
    private VehicleEditorViewModel Editor => (VehicleEditorViewModel)DataContext!;

    public VehicleEditorWindow()
    {
        InitializeComponent();
        Closing += OnClosing;
    }

    private static float Number(NumericUpDown field) =>
        (float)(field.Value ?? throw new InvalidOperationException("Enter a number in each field."));

    private void ApplyTransform(object? sender, RoutedEventArgs e) => Run(() =>
    {
        Editor.Adjust(new(Number(XOffset), Number(YOffset), Number(ZOffset)),
            new(Number(Yaw), Number(Pitch), Number(Roll)));
        XOffset.Value = YOffset.Value = ZOffset.Value = Yaw.Value = Pitch.Value = Roll.Value = 0;
    });

    private void Run(Action edit)
    {
        try { edit(); }
        catch (Exception ex) { Editor.Message = ex.Message; }
    }

    private void Align(object? sender, RoutedEventArgs e) =>
        Run(() => Editor.Adjust(Vector3.Zero, Vector3.Zero, true));
    private void ApplyRegion(object? sender, RoutedEventArgs e) => Run(Editor.Assign);
    private void Undo(object? sender, RoutedEventArgs e) => Run(Editor.Undo);
    private void ResetCamera(object? sender, RoutedEventArgs e) => Viewport.ResetCamera();
    private void Dismiss(object? sender, RoutedEventArgs e) => Close();

    private async void Export(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (Editor.Staging)
        {
            try
            {
                try { Editor.Stage(); }
                catch (AssetHistoryLimitException limit)
                {
                    if (!await AssetBrowserDialog.ConfirmHistoryAsync(this, limit)) return;
                }
                _closing = true;
                Close();
            }
            catch (Exception ex) { Editor.Message = ex.Message; }
            return;
        }
        _busy = true;
        Workspace.IsEnabled = false;
        try
        {
            var target = await InteractionHelper.SaveFileAsync("Save edited model into new PK3", Editor.SuggestedName, true, this);
            if (target == null) return;
            Editor.Message = "Writing archive...";
            await Editor.SaveAsync(target);
            InteractionHelper.FindEditor(this)?.RememberExportFolder(System.IO.Path.GetDirectoryName(target));
            _closing = true;
            await new ConfirmDialog { Title = "Model saved", IsNotice = true,
                Message = $"Saved {target}\nOpen the new PK3 to preview the saved model. The original is unchanged." }.ShowDialog(this);
            Close();
        }
        catch (Exception ex) { Editor.Message = ex.Message; }
        finally
        {
            Workspace.IsEnabled = true;
            _busy = false;
        }
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_closing) return;
        if (_busy) { e.Cancel = true; return; }
        if (!Editor.Modified) return;
        e.Cancel = true;
        _busy = true;
        bool discard = await new ConfirmDialog { Title = "Discard changes?", Message = "Discard the unsaved model edits?", Action = "Discard", IsDestructive = true }
            .ShowDialog<bool>(this);
        _busy = false;
        if (!discard) return;
        _closing = true;
        Close();
    }
}
