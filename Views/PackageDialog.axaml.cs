using System;
using System.IO;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class PackageDialog : Window
{
    private readonly MainViewModel? _editor;
    private readonly GameFile? _file;
    private PackageBundle? _preview;
    private CancellationTokenSource? _running;

    public PackageDialog() => InitializeComponent();

    internal PackageDialog(MainViewModel editor, GameFile file) : this()
    {
        _editor = editor;
        _file = file;
        GamePath.Text = editor.PackagePath(file);
        GamePath.TextChanging += (_, _) => InvalidatePreview();
        Refresh.Click += RefreshPreview;
        Include.IsCheckedChanged += RefreshPreview;
        Opened += RefreshPreview;
        Closed += (_, _) => StopPreview();
    }

    private void StopPreview()
    {
        _running?.Cancel();
        _running?.Dispose();
        _running = null;
    }

    private void InvalidatePreview()
    {
        StopPreview();
        Export.IsEnabled = false;
        _preview = null;
        Members.ItemsSource = null;
        Warnings.IsVisible = false;
        Summary.Text = "Update the preview to review this path.";
    }

    private async void RefreshPreview(object? sender, EventArgs e)
    {
        if (_file == null || _editor == null) return;
        InvalidatePreview();
        // Controls stay enabled, because disabling the focused one drops the keyboard focus.
        // A newer request replaces this one instead.
        var run = _running = new CancellationTokenSource();
        Summary.Text = "Checking files…";
        try
        {
            var preview = await _editor.PreviewPackageAsync(_file, GamePath.Text ?? "", Include.IsChecked == true, run.Token);
            if (run != _running) return;
            _preview = preview;
            Members.ItemsSource = _preview.Members;
            Warnings.Text = string.Join(Environment.NewLine, _preview.Warnings);
            Warnings.IsVisible = _preview.Warnings.Count != 0;
            Summary.Text = $"{Count(_preview.Members.Count, "file")}  ·  {_preview.TotalBytes:N0} bytes before compression  ·  {Count(_preview.Warnings.Count, "warning")}";
            Export.IsEnabled = true;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException
            or ArgumentException or InvalidOperationException or OverflowException)
        {
            if (run == _running) Summary.Text = ex.Message;
        }
    }

    private static string Count(int number, string noun) => $"{number:N0} {noun}{(number == 1 ? "" : "s")}";

    private void Accept(object? sender, RoutedEventArgs e)
    {
        if (_preview != null) Close(_preview);
    }

    private void Cancel(object? sender, RoutedEventArgs e) => Close();
}
