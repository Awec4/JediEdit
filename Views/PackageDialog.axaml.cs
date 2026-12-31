using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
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
    private bool _saving;
    private bool _ready;
    private PackageMerge? _merge;
    private SaveMode CurrentMode => (SaveMode)Mode.SelectedIndex;
    private PackageBundle? _preview;
    private CancellationTokenSource? _running;

    public PackageDialog() => InitializeComponent();

    internal PackageDialog(MainViewModel editor, IReadOnlyList<GameFile> selection) : this()
    {
        _editor = editor;
        DataContext = editor;
        Destination.Changed += UpdateAction;
        Destination.OriginalChosen += () => Mode.SelectedIndex = (int)SaveMode.Overwrite;
        Closing += (_, e) => e.Cancel = _saving;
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

        bool bundle = CurrentMode is SaveMode.Package or SaveMode.Folder or SaveMode.Merge;
        BaseOptions.IsVisible = CurrentMode == SaveMode.Merge;
        PathOptions.IsVisible = bundle && _files.Count == 1;
        if (PathOptions.IsVisible && _lastSingle != _files[0])
        {
            _lastSingle = _files[0];
            GamePath.Text = _editor.PackagePath(_files[0]);
        }
        Include.IsVisible = bundle;
        Originals.IsVisible = !bundle;
        Members.IsVisible = bundle;
        Originals.ItemsSource = null;
        ConfigureDestination();
        Export.Content = CurrentMode switch
        {
            SaveMode.Overwrite => "Review overwrites…",
            SaveMode.Folder => "Export files",
            SaveMode.Copy => "Save copy",
            SaveMode.Merge => "Create merged PK3",
            _ => "Create PK3"
        };
        Hint.Text = CurrentMode switch
        {
            SaveMode.Merge => "Copy the base PK3. Selected files and included dependencies replace matching paths in the new archive.",
            SaveMode.Copy => "Save one loose file under a new name. The original stays edited.",
            SaveMode.Folder => "Keep game folders under the chosen folder. Existing files are never replaced.",
            SaveMode.Archive => "Copy the entire source PK3 and apply only the selected edits.",
            SaveMode.Overwrite => "Confirm each original separately. Cancel stops the remaining writes.",
            _ => "Create a new archive with just the files in the preview. Originals stay unchanged."
        };
        _updating = false;
        RefreshPreview(this, EventArgs.Empty);
    }

    private GameFile? _lastSingle;

    private void ConfigureDestination()
    {
        Destination.IsVisible = CurrentMode != SaveMode.Overwrite;
        if (!Destination.IsVisible || _files.FirstOrDefault() is not { } file) return;
        string? folder = _editor?.ActiveProfileSettings?.LastExportFolder;
        if (!Directory.Exists(folder)) folder = Path.GetDirectoryName(file.LoosePath ?? file.SourcePk3Path);
        string stem = Path.GetFileNameWithoutExtension(file.FileName);
        string? suggested = CurrentMode switch
        {
            SaveMode.Folder => null,
            SaveMode.Copy => $"{stem}_edited{file.Extension}",
            SaveMode.Archive => $"{Path.GetFileNameWithoutExtension(file.SourcePk3Path)}_edited.pk3",
            SaveMode.Merge when BasePath.Text is { Length: > 0 } path => $"{Path.GetFileNameWithoutExtension(path)}_merged.pk3",
            _ => $"{stem}.pk3"
        };
        Destination.Configure(folder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), suggested,
            CurrentMode is SaveMode.Archive or SaveMode.Package or SaveMode.Merge, CurrentMode == SaveMode.Copy ? file : null);
    }

    private async void ChooseBase(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose base PK3",
            FileTypeFilter = [new FilePickerFileType("PK3") { Patterns = ["*.pk3", "*.PK3"] }]
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        SetBaseArchive(path);
    }

    internal void SetBaseArchive(string path)
    {
        BasePath.Text = path;
        ConfigureDestination();
        RefreshPreview(this, EventArgs.Empty);
    }

    private void UpdateAction() => Export.IsEnabled = !_saving && _ready &&
        (CurrentMode == SaveMode.Overwrite || Destination.Target != null);

    private void StopPreview()
    {
        _running?.Cancel();
        _running?.Dispose();
        _running = null;
    }

    private void InvalidatePreview()
    {
        StopPreview();
        _ready = false;
        _merge = null;
        UpdateAction();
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
        string? source = BasePath.Text;
        bool merging = CurrentMode == SaveMode.Merge;
        if (merging && string.IsNullOrEmpty(source))
        {
            Summary.Text = "Choose a base PK3 to preview additions and replacements.";
            return;
        }
        if (CurrentMode is not (SaveMode.Package or SaveMode.Folder or SaveMode.Merge))
        {
            Summary.Text = CurrentMode == SaveMode.Archive ? "Selected members in the full archive" : "Selected originals";
            Originals.ItemsSource = _files.Select(f => f.LoosePath ?? f.EntryPath).ToList();
            _ready = true;
            UpdateAction();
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
            string changes = "";
            if (merging)
            {
                var token = run.Token;
                var merge = await Task.Run(() => PackageMerge.Preview(source!, preview, token), token);
                if (run != _running) return;
                _merge = merge;
                changes = $"{preview.Members.Count - merge.Replacements.Count} added · {merge.Replacements.Count} replaced · ";
                Members.ItemsSource = preview.Members.Select(m => m with
                {
                    Path = (merge.Replacements.Contains(m.Path) ? "Replace · " : "Add · ") + m.Path
                }).ToList();
            }
            else Members.ItemsSource = preview.Members;
            if (CurrentMode == SaveMode.Folder) Destination.CheckFolder(preview);
            Warnings.Text = string.Join(Environment.NewLine, _preview.Warnings);
            Warnings.IsVisible = _preview.Warnings.Count != 0;
            Summary.Text = $"{changes}{Count(_preview.Members.Count, "file")}  ·  {_preview.TotalBytes:N0} bytes  ·  {Count(_preview.Warnings.Count, "warning")}";
            _ready = true;
            UpdateAction();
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

    private async void Accept(object? sender, RoutedEventArgs e)
    {
        if (!Export.IsEnabled || _editor == null) return;
        var request = new SaveRequest(CurrentMode, _files, _preview,
            CurrentMode == SaveMode.Overwrite ? null : Destination.Target, _merge);
        bool saved = false;
        _saving = true;
        UpdateAction();
        Control[] controls = [Files, Mode, Changed, Reset, BaseOptions, PathOptions, Include, Destination, Dismiss];
        foreach (var control in controls) control.IsEnabled = false;
        try
        {
            saved = await _editor.SaveFilesAsync(request);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException
            or UnauthorizedAccessException or ArgumentException)
        {
            await new ConfirmDialog { Title = "Cannot save", IsNotice = true, Message = ex.Message }.ShowDialog(this);
        }
        finally
        {
            _saving = false;
            foreach (var control in controls) control.IsEnabled = true;
            Changed.IsEnabled = _editor.HasUnsavedChanges;
            if (!saved)
            {
                Destination.ValidateDestination();
                UpdateAction();
            }
        }
        if (saved) Close();
    }

    private void Cancel(object? sender, RoutedEventArgs e) => Close();
}
