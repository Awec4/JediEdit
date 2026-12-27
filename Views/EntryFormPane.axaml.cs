using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JediEdit.ViewModels;

namespace JediEdit.Views;

/// <summary>
/// Template-driven form pane (plan §M2). The whole panel commits pending field
/// edits on focus loss so users can tab between fields and the grid.
/// </summary>
public partial class EntryFormPane : UserControl
{
    private FormSubclassItemViewModel? _draggedSubclass;
    private ViewportWindow? _materialWindow;

    private async void PreviewMaterial(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner ||
            DataContext is not EntryFormViewModel vm || vm.CreateMaterialPreview() is not { } preview) return;
        if (_materialWindow == null)
        {
            _materialWindow = new ViewportWindow();
            _materialWindow.Closed += (_, _) => _materialWindow = null;
        }
        var loading = _materialWindow.SetPreviewAsync(preview);
        if (_materialWindow.IsVisible) _materialWindow.Activate();
        else _materialWindow.Show(owner);
        await loading;
    }

    private EffectPreviewWindow? _effectWindow;

    private async void PreviewEffect(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner ||
            DataContext is not EntryFormViewModel vm || vm.CreateEffectPreview() is not { } preview) return;
        if (_effectWindow == null)
        {
            _effectWindow = new EffectPreviewWindow();
            _effectWindow.Closed += (_, _) => _effectWindow = null;
        }
        var loading = _effectWindow.SetEffectAsync(preview);
        if (_effectWindow.IsVisible) _effectWindow.Activate();
        else _effectWindow.Show(owner);
        await loading;
    }

    public EntryFormPane()
    {
        InitializeComponent();
        AddHandler(LostFocusEvent, OnFormLostFocus, RoutingStrategies.Bubble);
        AddHandler(PointerPressedEvent, OnFormPointerPressed, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        // Bubbling lets text boxes show their own menu.
        AddHandler(ContextRequestedEvent, OnFormContextRequested, RoutingStrategies.Bubble);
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

    private void OnMoveSubclassMenu(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: FormSubclassItemViewModel subclass } button) return;
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var target in subclass.Owner.Classes.Where(c => c != subclass.ParentClass))
        {
            string text = string.IsNullOrWhiteSpace(target.Value) ? target.Title : $"{target.Title}: {target.Value}";
            // A TextBlock keeps underscores in class names from becoming access keys.
            var item = new MenuItem { Header = new TextBlock { Text = text }, IsEnabled = target.CanAddSubclass };
            AutomationProperties.SetName(item, text);
            item.Click += (_, _) =>
            {
                if (subclass.Owner.MoveSubclass(subclass, target)) FocusDragHandle(subclass);
            };
            menu.Items.Add(item);
        }

        if (menu.Items.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = "No other class", IsEnabled = false });
        }

        menu.ShowAt(button);
    }

    /// <summary>The move recreates the row under its new class, so focus follows it there.</summary>
    private void FocusDragHandle(FormSubclassItemViewModel subclass) =>
        Dispatcher.UIThread.Post(() => this.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => b.Classes.Contains("dragHandle") && b.DataContext == subclass)
            ?.Focus(NavigationMethod.Tab), DispatcherPriority.Background);

    private static bool IsInDragHandle(object? source) =>
        (source as Visual)?.FindAncestorOfType<Button>(includeSelf: true)?.Classes.Contains("dragHandle") == true;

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

    private async void OnGoToAsset(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not EntryFormViewModel vm ||
            sender is not Button { DataContext: FieldViewModel field } button) return;
        var references = vm.ReferencesIn(field);
        if (references.Count == 1)
        {
            await vm.GoToReferenceAsync(references[0]);
            return;
        }

        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var reference in references)
        {
            // A TextBlock keeps underscores in asset names from becoming access keys.
            var item = new MenuItem { Header = new TextBlock { Text = reference.Name } };
            AutomationProperties.SetName(item, reference.Name);
            item.Click += async (_, _) => await vm.GoToReferenceAsync(reference);
            menu.Items.Add(item);
        }

        if (menu.Items.Count > 0) menu.ShowAt(button);
    }

    private async void OnShowGlossary(object? sender, RoutedEventArgs e) =>
        await GlossaryDialog.OpenAsync(this, GlossaryDialog.TargetOf(sender));

    private void OnFormContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Source is not Control control || GlossaryDialog.TargetOf(control) is not { } target) return;
        e.Handled = true;
        var item = new MenuItem { Header = "Show in glossary" };
        item.Click += async (_, _) => await GlossaryDialog.OpenAsync(this, target);
        var menu = new MenuFlyout();
        menu.Items.Add(item);
        menu.ShowAt(control, showAtPointer: e.TryGetPosition(control, out _));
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
