using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class EditorPane : UserControl
{
    private EditorViewModel? _editor;
    private int _shownSelection;

    public EditorPane()
    {
        InitializeComponent();
        EditorBox.LostFocus += OnEditorLostFocus;
        DataContextChanged += (_, _) => HookEditor();
        // The pane is detached while another tab is open; catch up when shown.
        AttachedToVisualTree += (_, _) => QueueScroll();
    }

    /// <summary>Focuses the raw text and queues the caret move to the offset
    /// the view model selected (a diagnostic jump, EDIT-02).</summary>
    public void FocusText()
    {
        EditorBox.Focus(NavigationMethod.Tab);
        QueueScroll();
    }

    private void HookEditor()
    {
        if (_editor != null) _editor.PropertyChanged -= OnEditorPropertyChanged;
        _editor = (DataContext as MainViewModel)?.Editor;
        if (_editor != null) _editor.PropertyChanged += OnEditorPropertyChanged;
        QueueScroll();
    }

    private void OnEditorPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EditorViewModel.SelectionVersion)) QueueScroll();
    }

    // Waits for layout, because the new text has no line positions before it.
    private void QueueScroll() => Dispatcher.UIThread.Post(ScrollToSelection, DispatcherPriority.Background);

    private void ScrollToSelection()
    {
        if (DataContext is not MainViewModel vm || vm.Editor.SelectionVersion == _shownSelection) return;
        if (!EditorBox.IsAttachedToVisualTree()) return;
        var presenter = EditorBox.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();
        var scroll = EditorBox.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        if (presenter == null || scroll == null) return;

        _shownSelection = vm.Editor.SelectionVersion;
        int offset = Math.Min(vm.SelectedRawOffset, EditorBox.Text?.Length ?? 0);
        EditorBox.SelectionStart = EditorBox.SelectionEnd = EditorBox.CaretIndex = offset;
        if (vm.SelectedRawLength > 0) EditorBox.SelectionEnd = offset + vm.SelectedRawLength;
        scroll.Offset = new Vector(0, presenter.TextLayout.HitTestTextPosition(offset).Top);
    }

    private void OnEditorLostFocus(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            vm.ApplyEditorText(EditorBox.Text);
        }
    }
}
