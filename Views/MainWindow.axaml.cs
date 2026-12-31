using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class MainWindow : Window
{
    private bool _forceClose;
    private bool _closeAfterSave;
    private bool _confirmingClose;

    public MainWindow()
    {
        InitializeComponent();
        // Root the dialog provider here (window lifetime) instead of the Ribbon's
        // Loaded event: dialogs shown before the ribbon loaded silently no-oped.
        InteractionHelper.GetTopLevelProvider = () => this;
        Closing += OnClosing;
        // Bubbling lets the focused control handle a key first.
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Bubble);
    }

    internal async Task OpenSaveAsync()
    {
        if (DataContext is not MainViewModel { IsBusy: false } vm) return;
        // Committing raw text can rebuild the grid. Capture file identities first.
        var files = Main.FileList.EntriesGrid.SelectedItems.OfType<EntryRowViewModel>()
            .Select(row => row.Entry.File).Distinct().ToList();
        if (files.Count == 0 && vm.SelectedRow is { } row) files.Add(row.Entry.File);
        vm.CommitPendingEditorEdits();
        if (vm.GridProfile?.Files.Any() != true)
        {
            vm.ShowTransientStatus("Open files before saving.");
            return;
        }

        var focused = FocusManager?.GetFocusedElement();
        var dialog = new PackageDialog(vm, files);
        if (await dialog.ShowDialog<SaveRequest?>(this) is { } request)
            await vm.SaveFilesAsync(request);
        else focused?.Focus();
    }

    private async void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel vm ||
            Shortcuts.All.FirstOrDefault(s => s.Matches(e)) is not { } shortcut) return;
        e.Handled = true;
        if (shortcut.Action == ShortcutAction.ShowShortcuts)
        {
            await new ShortcutsDialog().ShowDialog(this);
            return;
        }

        // The panes are disabled while busy; shortcuts must not get around that.
        if (vm.IsBusy) return;
        switch (shortcut.Action)
        {
            case ShortcutAction.ShowGlossary: await GlossaryDialog.OpenAsync(this, GlossaryDialog.TargetOf(e.Source)); break;
            case ShortcutAction.FieldNotes: await FieldNotesDialog.OpenAsync(this, EntryFormPane.FieldOf(e.Source)); break;
            case ShortcutAction.OpenFiles: Execute(vm.OpenFilesCommand); break;
            case ShortcutAction.OpenFolder: Execute(vm.OpenFolderCommand); break;
            case ShortcutAction.Save: await OpenSaveAsync(); break;
            // A focused text box keeps its own undo first (AUD-18): the key
            // has already bubbled past it, so only claim it outside one.
            case ShortcutAction.Undo: if (!IsTextBoxFocused()) vm.Undo(); break;
            case ShortcutAction.Redo: if (!IsTextBoxFocused()) vm.Redo(); break;
            case ShortcutAction.Filter: await Main.FocusFilterAsync(); break;
            case ShortcutAction.FindSection:
                if (Main.GetVisualDescendants().OfType<EntryFormPane>().FirstOrDefault(p => p.IsEffectivelyVisible) is { } pane)
                    await pane.FindSectionAsync();
                break;
            case ShortcutAction.NextReference: await vm.NavigateReferenceAsync(1); break;
            case ShortcutAction.PreviousReference: await vm.NavigateReferenceAsync(-1); break;
            case ShortcutAction.NextPane: MovePane(1); break;
            case ShortcutAction.PreviousPane: MovePane(-1); break;
            case ShortcutAction.ReturnToDiagnostics: Main.ReturnToDiagnostics(); break;
            default: Main.ShowTab(shortcut.Action); break;
        }
    }

    /// <summary>Whether a text box has focus (an editable drop-down or number
    /// box reports its inner text box), so its own undo comes before the
    /// file history.</summary>
    private bool IsTextBoxFocused() => FocusManager?.GetFocusedElement() is TextBox;

    // Holding a key repeats it; a running command must not start twice.
    private static void Execute(ICommand command)
    {
        if (command.CanExecute(null)) command.Execute(null);
    }

    private void MovePane(int step)
    {
        // From anywhere else, such as the status bar, F6 starts at the toolbar.
        int current = Toolbar.IsKeyboardFocusWithin ? 0 : Main.IsFileListFocused ? 1 : Main.IsEditorFocused ? 2 :
            step > 0 ? -1 : 0;
        switch ((current + step + 3) % 3)
        {
            case 0: Toolbar.FocusFirst(); break;
            case 1: Main.FocusFileList(); break;
            default: Main.FocusEditor(); break;
        }
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_forceClose || DataContext is not MainViewModel vm)
        {
            return;
        }

        // Saving on close can take a while; closing again must not ask a second time.
        if (_confirmingClose)
        {
            e.Cancel = true;
            return;
        }

        // Closing now would end the app before the file is written.
        if (!vm.Saving.IsCompleted)
        {
            e.Cancel = true;
            if (_closeAfterSave) return;
            _closeAfterSave = true;
            await vm.Saving;
            _closeAfterSave = false;
            Close();
            return;
        }

        vm.CommitPendingEditorEdits();
        if (!vm.HasUnsavedChanges)
        {
            return;
        }

        // Cancel the close first, then confirm asynchronously: showing a modal
        // dialog while the close is in progress prevents the dialog from appearing.
        e.Cancel = true;
        _confirmingClose = true;
        bool close;
        try
        {
            close = await vm.ConfirmCloseAsync();
        }
        finally
        {
            _confirmingClose = false;
        }

        if (close)
        {
            _forceClose = true;
            Close();
            // Reset the latch: it only bypasses the confirmation for THIS close,
            // so a future close attempt re-confirms.
            _forceClose = false;
        }
    }
}
