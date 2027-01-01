using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class VertexEditorWindow : Window
{
    private VertexEditorViewModel Editor => (VertexEditorViewModel)DataContext!;

    private bool _allowClose;
    private bool _confirming;

    public VertexEditorWindow()
    {
        InitializeComponent();
        Closing += async (_, e) =>
        {
            if (_allowClose || DataContext is not VertexEditorViewModel { HasChanges: true }) return;
            e.Cancel = true;
            if (_confirming) return;
            _confirming = true;
            _allowClose = await new ConfirmDialog
            {
                Title = "Edit GLM vertices", Message = "Discard unstaged vertex edits?",
                Action = "Discard", IsDestructive = true
            }.ShowDialog<bool>(this);
            _confirming = false;
            if (_allowClose) Close();
        };
        Viewport.Picked += hit => { if (hit is { } triangle) Editor.Pick(triangle.First); };
    }

    private void ShowSelection(object? sender, RoutedEventArgs e) => Editor.Refresh();
    private void ResetEdits(object? sender, RoutedEventArgs e) => Editor.Reset();
    private void Dismiss(object? sender, RoutedEventArgs e) => Close();
    private void SetNormal(object? sender, RoutedEventArgs e) => Apply(Editor.SetNormal);
    private void SetUv(object? sender, RoutedEventArgs e) => Apply(Editor.SetUv);
    private void SetWeights(object? sender, RoutedEventArgs e) => Apply(Editor.SetWeights);

    private void MoveVertices(object? sender, RoutedEventArgs e) => Apply(() =>
    {
        static float Number(NumericUpDown field) =>
            (float)(field.Value ?? throw new InvalidOperationException("Enter all three offsets."));
        Editor.Move(new(Number(X), Number(Y), Number(Z)));
        X.Value = Y.Value = Z.Value = 0;
    });

    private void Apply(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException) { Editor.Message = ex.Message; }
    }

    private async void StageChanges(object? sender, RoutedEventArgs e)
    {
        try
        {
            try { Editor.Stage(); }
            catch (AssetHistoryLimitException limit)
            {
                if (!await AssetBrowserDialog.ConfirmHistoryAsync(this, limit)) return;
            }
            _allowClose = true;
            Close();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Editor.Message = ex.Message;
        }
    }
}
