using System;
using System.ComponentModel;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using JediEdit.ViewModels;

namespace JediEdit.Views;

/// <summary>The problems of every file in the profile (AUD-01). It stays open beside the
/// editor, so a jump shows its target in the main window.</summary>
public partial class ProfileDiagnosticsWindow : Window
{
    private readonly MainViewModel? _vm;

    /// <summary>Needed by the XAML loader.</summary>
    public ProfileDiagnosticsWindow()
    {
        InitializeComponent();
        KeyDown += (_, e) =>
        {
            // An open dropdown consumes Escape first.
            if (e.Handled || e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None) return;
            e.Handled = true;
            Close();
        };
    }

    public ProfileDiagnosticsWindow(MainViewModel vm) : this()
    {
        _vm = vm;
        vm.ProfileDiagnostics.IsOpen = true;
        DataContext = vm.ProfileDiagnostics;
        vm.PropertyChanged += OnMainChanged;
        // A dialog blocks only the window that owns it. Fixing files from here while the main
        // window asks about them must not be possible either.
        var opened = WindowOpenedEvent.AddClassHandler<Window>((_, _) => Dispatcher.UIThread.Post(UpdateEnabled));
        var closed = WindowClosedEvent.AddClassHandler<Window>((_, _) => Dispatcher.UIThread.Post(UpdateEnabled));
        Closed += (_, _) =>
        {
            opened.Dispose();
            closed.Dispose();
            vm.PropertyChanged -= OnMainChanged;
            vm.ProfileDiagnostics.IsOpen = false;
        };
        Opened += (_, _) =>
        {
            UpdateEnabled();
            if (FocusFilterOnOpen) Pane.FocusFilter();
        };
    }

    /// <summary>Off when the window opens to return to a row, so that the filter cannot
    /// take the focus from it.</summary>
    internal bool FocusFilterOnOpen { get; init; } = true;

    public bool FocusIssue(ProfileDiagnosticIssue issue) => Pane.FocusIssue(issue);

    internal bool Lists(ProfileDiagnosticIssue issue) => Pane.Lists(issue);

    private void OnMainChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsBusy)) UpdateEnabled();
    }

    private void UpdateEnabled() => Pane.IsEnabled = _vm is { IsBusy: false } &&
        (Owner as Window)?.OwnedWindows.Any(w => w.IsDialog) != true;
}
