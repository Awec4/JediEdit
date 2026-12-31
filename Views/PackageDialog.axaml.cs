using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

internal sealed record SaveFileItem(GameFile File)
{
    public string Label => File.HasPendingEdits ? $"{File.FileName} · Changed" : File.FileName;
    public string Source => File.LoosePath ?? $"{File.SourcePk3Path} → {File.EntryPath}";
}

public sealed partial class PackageDialog : Window
{
    private readonly MainViewModel? _editor;
    private List<GameFile> _files = [];
    private bool _updating;
    private SaveMode CurrentMode => (SaveMode)Mode.SelectedIndex;
    private PackageBundle? _preview;
    private CancellationTokenSource? _running;

    public PackageDialog() => InitializeComponent();

    internal PackageDialog(MainViewModel editor, IReadOnlyList<GameFile> selection) : this()
    {
        _editor = editor;
        var selected = selection.ToHashSet();
        var items = editor.GridProfile!.Files.OrderByDescending(selected.Contains)
            .ThenByDescending(f => f.HasPendingEdits).Select(f => new SaveFileItem(f)).ToList();
        var initial = items.Where(i => selected.Contains(i.File)).ToList();
        var changed = items.Where(i => i.File.HasPendingEdits).ToList();
        Files.ItemsSource = items;
        Changed.IsEnabled = changed.Count > 0;
        Changed.Click += (_, _) => SelectFiles(changed);
        Reset.Click += (_, _) => SelectFiles(initial);
        Files.SelectionChanged += (_, _) => SelectionUpdated();
        Mode.SelectionChanged += (_, _) => SelectionUpdated();
        GamePath.TextChanging += (_, _) => InvalidatePreview();
        Refresh.Click += RefreshPreview;
        Include.IsCheckedChanged += RefreshPreview;
        Opened += (_, _) =>
        {
            _updating = true;
            Mode.SelectedIndex = (int)(initial.Count == 1 && initial[0].File.LoosePath != null
                ? SaveMode.Copy : SaveMode.Package);
            SelectFiles(initial);
        };
        Closed += (_, _) => StopPreview();
    }

    private void SelectFiles(List<SaveFileItem> items)
    {
        _updating = true;
        Files.SelectedItems = items.ToList();
        _updating = false;
        SelectionUpdated();
    }

    private void SelectionUpdated()
    {
        if (_updating || _editor == null) return;
        _updating = true;
        _files = Files.SelectedItems!.Cast<SaveFileItem>().Select(i => i.File).ToList();
        CountLabel.Text = $"{Count(_files.Count, "file")} selected";
        bool loose = _files.Count > 0 && _files.All(f => f.LoosePath != null);
        Copy.IsEnabled = loose && _files.Count == 1;
        Overwrite.IsEnabled = loose;
        Archive.IsEnabled = _files.FirstOrDefault()?.SourcePk3Path is { } source &&
            _files.All(f => ProfileSettings.PathComparer.Equals(source, f.SourcePk3Path));
        if (Mode.SelectedItem is ComboBoxItem { IsEnabled: false })
            Mode.SelectedIndex = (int)(CurrentMode == SaveMode.Copy ? SaveMode.Folder : SaveMode.Package);

        bool bundle = CurrentMode is SaveMode.Package or SaveMode.Folder;
        PathOptions.IsVisible = bundle && _files.Count == 1;
        if (PathOptions.IsVisible) GamePath.Text = _editor.PackagePath(_files[0]);
        Include.IsVisible = bundle;
        Originals.IsVisible = !bundle;
        Members.IsVisible = bundle;
        Originals.ItemsSource = null;
        Export.Content = CurrentMode == SaveMode.Overwrite ? "Review overwrites…" : "Choose destination…";
        Hint.Text = CurrentMode switch
        {
            SaveMode.Copy => "Save one loose file under a new name. The original stays edited.",
            SaveMode.Folder => "Keep game folders under the chosen folder. Existing files are never replaced.",
            SaveMode.Archive => "Copy the entire source PK3 and apply only the selected edits.",
            SaveMode.Overwrite => "Confirm each original separately. Cancel stops the remaining writes.",
            _ => "Create a new archive with just the files in the preview. Originals stay unchanged."
        };
        _updating = false;
        RefreshPreview(this, EventArgs.Empty);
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
        if (_editor == null || _updating) return;
        InvalidatePreview();
        if (_files.Count == 0)
        {
            Summary.Text = "Select at least one file.";
            return;
        }
        if (CurrentMode is not (SaveMode.Package or SaveMode.Folder))
        {
            Summary.Text = CurrentMode == SaveMode.Archive ? "Selected members in the full archive" : "Selected originals";
            Originals.ItemsSource = _files.Select(f => f.LoosePath ?? f.EntryPath).ToList();
            Export.IsEnabled = true;
            return;
        }
        // Controls stay enabled, because disabling the focused one drops the keyboard focus.
        // A newer request replaces this one instead.
        var run = _running = new CancellationTokenSource();
        Summary.Text = "Checking files…";
        try
        {
            var roots = _files.Select(file => (file, _files.Count == 1 ? GamePath.Text ?? "" : _editor.PackagePath(file)));
            var preview = await _editor.PreviewPackageAsync(roots, Include.IsChecked == true, run.Token);
            if (run != _running) return;
            _preview = preview;
            Members.ItemsSource = _preview.Members;
            Warnings.Text = string.Join(Environment.NewLine, _preview.Warnings);
            Warnings.IsVisible = _preview.Warnings.Count != 0;
            Summary.Text = $"{Count(_preview.Members.Count, "file")}  ·  {_preview.TotalBytes:N0} bytes  ·  {Count(_preview.Warnings.Count, "warning")}";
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
        if (Export.IsEnabled) Close(new SaveRequest(CurrentMode, _files, _preview));
    }

    private void Cancel(object? sender, RoutedEventArgs e) => Close();
}
