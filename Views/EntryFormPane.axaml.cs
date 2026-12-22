using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using JediEdit.ViewModels;

namespace JediEdit.Views;

/// <summary>
/// Template-driven form pane (plan §M2). The whole panel commits pending field
/// edits on focus loss so users can tab between fields and the grid.
/// </summary>
public partial class EntryFormPane : UserControl
{
    private FormSubclassItemViewModel? _draggedSubclass;

    public EntryFormPane()
    {
        InitializeComponent();
        AddHandler(LostFocusEvent, OnFormLostFocus, RoutingStrategies.Bubble);
        AddHandler(PointerPressedEvent, OnFormPointerPressed, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        RegenerateButton.Click += OnRegenerateDescription;
    }

    private void OnFormLostFocus(object? sender, RoutedEventArgs e)
    {
        if (DataContext is EntryFormViewModel vm)
        {
            vm.Commit();
        }
    }

    private async void OnFormPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed ||
            !IsInDragHandle(e.Source) ||
            FindAncestorDataContext<FormSubclassItemViewModel>(e.Source) is not { } subclass)
        {
            return;
        }

        e.Handled = true;
        _draggedSubclass = subclass;
        try
        {
            var transfer = new DataTransfer();
            transfer.Add(DataTransferItem.CreateText(subclass.Key));
            await DragDrop.DoDragDropAsync(e, transfer, DragDropEffects.Move);
        }
        finally
        {
            _draggedSubclass = null;
        }
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (_draggedSubclass == null)
        {
            return;
        }

        var target = FindAncestorDataContext<FormClassItemViewModel>(e.Source);
        if (target != null &&
            ReferenceEquals(target.Owner, _draggedSubclass.Owner) &&
            !ReferenceEquals(target, _draggedSubclass.ParentClass))
        {
            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
        }
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (_draggedSubclass == null)
        {
            return;
        }

        var subclass = _draggedSubclass;
        var target = FindAncestorDataContext<FormClassItemViewModel>(e.Source);
        if (target == null || !ReferenceEquals(target.Owner, subclass.Owner))
        {
            return;
        }

        e.Handled = true;
        _draggedSubclass = null;
        subclass.Owner.MoveSubclass(subclass, target);
    }

    private static bool IsInDragHandle(object? source)
    {
        for (StyledElement? current = source as StyledElement; current != null; current = current.Parent)
        {
            if (current.Classes.Contains("dragHandle"))
            {
                return true;
            }
        }

        return false;
    }

    private static T? FindAncestorDataContext<T>(object? source) where T : class
    {
        for (StyledElement? current = source as StyledElement; current != null; current = current.Parent)
        {
            if (current.DataContext is T match)
            {
                return match;
            }
        }

        return null;
    }

    private void OnRegenerateDescription(object? sender, RoutedEventArgs e)
    {
        if (DataContext is EntryFormViewModel vm)
        {
            vm.Commit();
            vm.RegenerateDescription();
        }
    }
}
