using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.Views;

public sealed partial class DestinationEditor : UserControl
{
    private string? _suggested;
    private bool _automatic = true;
    private bool _manualFolder;
    private bool _updating;
    private bool _archive;
    private GameFile? _original;
    private PackageBundle? _bundle;
    private CancellationTokenSource? _check;
    internal string? Target { get; private set; }
    internal event Action? Changed;
    internal event Action? OriginalChosen;

    public DestinationEditor()
    {
        InitializeComponent();
        Alternative.Click += (_, _) => _action?.Invoke();
        Folder.TextChanging += (_, _) =>
        {
            if (_updating) return;
            _manualFolder = true;
            ValidateDestination();
        };
        FileNameBox.TextChanging += (_, _) =>
        {
            if (_updating) return;
            _automatic = false;
            ValidateDestination();
        };
        DetachedFromVisualTree += (_, _) => StopCheck();
    }

    internal void Configure(string folder, string? suggested, bool archive, GameFile? original = null)
    {
        _updating = true;
        if (!_manualFolder) Folder.Text = folder;
        if (_archive != archive || _suggested == null || suggested == null) _automatic = true;
        _suggested = suggested;
        _original = original;
        _archive = archive;
        _bundle = null;
        FileLabel.IsVisible = FileNameBox.IsVisible = suggested != null;
        _updating = false;
        ValidateDestination();
    }

    internal void CheckFolder(PackageBundle bundle)
    {
        _bundle = bundle;
        ValidateDestination();
    }

    private async void Browse(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } provider) return;
        var folders = await provider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose destination folder",
            SuggestedStartLocation = Directory.Exists(Folder.Text)
                ? await provider.TryGetFolderFromPathAsync(Folder.Text) : null
        });
        if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path) Folder.Text = path;
    }

    private void StopCheck()
    {
        _check?.Cancel();
        _check?.Dispose();
        _check = null;
    }

    internal static string AvailableName(string folder, string name)
    {
        var existing = Directory.EnumerateFileSystemEntries(folder)
            .Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string candidate = name;
        for (int i = 2; existing.Contains(candidate) || Path.Exists(Path.Combine(folder, candidate)); i++)
            candidate = $"{Path.GetFileNameWithoutExtension(name)}_{i}{Path.GetExtension(name)}";
        return candidate;
    }

    private void SetName(string name)
    {
        _updating = true;
        FileNameBox.Text = name;
        _updating = false;
    }

    private void ShowStatus(string message, string? target = null)
    {
        Target = target;
        Status.Text = message;
        Changed?.Invoke();
    }

    private Action? _action;

    private void Offer(string label, Action action)
    {
        Alternative.Content = label;
        Alternative.IsVisible = true;
        _action = action;
    }

    internal async void ValidateDestination()
    {
        if (_updating) return;
        StopCheck();
        Alternative.IsVisible = false;
        _action = null;
        string folder = Folder.Text ?? "";
        try
        {
            if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
            {
                if (_automatic && _suggested != null) SetName(_suggested);
                ShowStatus("Choose an existing destination folder.");
                return;
            }
            if (_suggested == null)
            {
                if (_bundle is not { } bundle) { ShowStatus(""); return; }
                ShowStatus("Checking output paths…");
                var check = _check = new CancellationTokenSource();
                var token = check.Token;
                await Task.Delay(120, token);
                var conflicts = await Task.Run(() => bundle.FolderConflicts(folder, token), token);
                if (check != _check) return;
                if (conflicts.Count == 0) ShowStatus("All output paths are available.", folder);
                else
                {
                    ShowStatus($"{conflicts.Count} of {bundle.Members.Count} paths blocked. Choose another folder.");
                    Offer("View conflicts…", async () =>
                    {
                        if (TopLevel.GetTopLevel(this) is Window owner)
                            await new ConfirmDialog { Title = "Blocked paths", IsNotice = true,
                                Message = string.Join(Environment.NewLine, conflicts) }.ShowDialog(owner);
                    });
                }
                return;
            }

            if (_automatic) SetName(AvailableName(folder, _suggested));
            string name = FileNameBox.Text ?? "";
            if (string.IsNullOrWhiteSpace(name) || name.Contains('/') || name.Contains('\\') ||
                name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                ShowStatus("Enter a filename without folders.");
                return;
            }
            ArchivePaths.Destination(name);
            string extension = _archive ? ".pk3" : Path.GetExtension(_suggested);
            if (extension.Length > 0 && !name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                ShowStatus($"Use a {extension} filename.");
                Offer($"Add {extension}", () => FileNameBox.Text = name + extension);
                return;
            }
            string target = Path.Combine(folder, name);
            if (_original != null && SaveService.IsOriginalPath(_original, target))
            {
                ShowStatus("This is the original. Choose another name or review the overwrite.");
                Offer("Overwrite loose originals…", () => OriginalChosen?.Invoke());
                return;
            }

            string next = _automatic ? name : AvailableName(folder, name);
            if (next == name) ShowStatus("Available · A new file will be created.", target);
            else
            {
                ShowStatus("This name is already in use. Choose another name.");
                Offer($"Use {next}", () => FileNameBox.Text = next);
            }
        }
        catch (OperationCanceledException) { }
        catch (InvalidDataException) { ShowStatus("Enter a valid filename."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowStatus(ex.Message);
        }
    }

    internal static Task<string?> ChooseAsync(Window owner, string title, string folder, string name, bool archive)
    {
        var editor = new DestinationEditor();
        var accept = new Button { Content = "Continue", IsDefault = true, Classes = { "accent" } };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        var window = new Window
        {
            Title = title, Width = 640, MinWidth = 490, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(18), Spacing = 12,
                Children = { editor, new StackPanel
                {
                    Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, Children = { accept, cancel }
                } }
            }
        };
        accept.Click += (_, _) => window.Close(editor.Target);
        cancel.Click += (_, _) => window.Close();
        editor.Changed += () => accept.IsEnabled = editor.Target != null;
        editor.Configure(folder, name, archive);
        return window.ShowDialog<string?>(owner);
    }
}
