using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

/// <summary>
/// Template-driven form pane (plan §M2). The whole panel commits pending field
/// edits on focus loss so users can tab between fields and the grid.
/// </summary>
public partial class EntryFormPane : UserControl
{
    /// <summary>Below this height a long section strip takes the space of several fields.</summary>
    private const double CompactHeight = 440;
    private const int MinimumPickerSections = 9;

    private FormSubclassItemViewModel? _draggedSubclass;
    private readonly DispatcherTimer _soundTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private (FieldSoundViewModel Sound, Button Button, FieldViewModel Field)? _playing;
    private MenuFlyout? _playMenu;

    public EntryFormPane()
    {
        InitializeComponent();
        AddHandler(LostFocusEvent, OnFormLostFocus, RoutingStrategies.Bubble);
        _soundTimer.Tick += OnSoundTick;
        AddHandler(PointerPressedEvent, OnFormPointerPressed, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        // Bubbling lets text boxes show their own menu.
        AddHandler(ContextRequestedEvent, OnFormContextRequested, RoutingStrategies.Bubble);
        RegenerateButton.Click += OnRegenerateDescription;
        FindSection.Click += async (_, _) => await FindSectionAsync();
        GenerateClasses.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is Window owner && DataContext is EntryFormViewModel form &&
                this.FindAncestorOfType<MainView>()?.DataContext is MainViewModel main && main.Form == form && form.ShowRoster)
                await new RosterDialog(main.CreateRoster()).ShowDialog(owner);
        };
        SuggestValue.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is Window owner && DataContext is EntryFormViewModel form &&
                this.FindAncestorOfType<MainView>()?.DataContext is MainViewModel main && main.Form == form && main.SelectedRow != null)
                await new AutoFillDialog(main, form).ShowDialog(owner);
        };
        Randomize.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is Window owner && DataContext is EntryFormViewModel form &&
                this.FindAncestorOfType<MainView>()?.DataContext is MainViewModel main && main.Form == form)
                await new RandomizerDialog(main, form).ShowDialog(owner);
        };
        Presets.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is Window owner && DataContext is EntryFormViewModel form &&
                this.FindAncestorOfType<MainView>()?.DataContext is MainViewModel main && main.Form == form)
            {
                await new PresetDialog(main, form).ShowDialog(owner);
            }
        };
        SizeChanged += (_, _) => UpdateSectionPicker();
        SectionTabs.Items.CollectionChanged += (_, _) => UpdateSectionPicker();
    }

    internal async Task FindSectionAsync()
    {
        if (DataContext is not EntryFormViewModel form || TopLevel.GetTopLevel(this) is not Window owner) return;
        var previous = owner.FocusManager?.GetFocusedElement();
        var match = await new SectionFinderDialog { DataContext = form }.ShowDialog<SectionMatch?>(owner);
        if (match == null || DataContext != form || !form.VisibleTabs.Contains(match.Tab))
        {
            previous?.Focus();
            return;
        }

        form.SelectedTab = match.Tab;
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (match.Field != null && FocusField(match.Field)) return;
            if (SectionPicker.IsVisible) SectionList.Focus();
            else (SectionTabs.ContainerFromIndex(SectionTabs.SelectedIndex) ?? SectionTabs).Focus();
        }, DispatcherPriority.Loaded);
    }

    private void UpdateSectionPicker()
    {
        bool compact = Bounds.Height is > 0 and < CompactHeight && SectionTabs.ItemCount >= MinimumPickerSections;
        if (compact == SectionPicker.IsVisible) return;
        bool focused = SectionTabs.IsKeyboardFocusWithin || SectionPicker.IsKeyboardFocusWithin;
        SectionPicker.IsVisible = compact;
        SectionTabs.IsVisible = !compact;
        if (!focused) return;
        if (compact) SectionList.Focus();
        else (SectionTabs.ContainerFromIndex(SectionTabs.SelectedIndex) ?? SectionTabs).Focus();
    }

    private void OnFormLostFocus(object? sender, FocusChangedEventArgs e)
    {
        // Playing must not write the typed text. Leaving the button does.
        if (_playMenu != null || IsPlayButton(e.NewFocusedElement)) return;
        if (DataContext is EntryFormViewModel vm)
        {
            vm.Commit();
        }
    }

    private bool IsPlayButton(IInputElement? element) =>
        element is Button button && button.Classes.Contains("playSound") && this.IsVisualAncestorOf(button);

    /// <summary>Choosing a sound is part of playing. The text is written only if focus then leaves the button.</summary>
    private void TrackPlayMenu(MenuFlyout menu)
    {
        _playMenu = menu;
        var form = DataContext;
        menu.Closed += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (_playMenu != menu) return;
            _playMenu = null;
            if (DataContext == form && form is EntryFormViewModel vm &&
                !IsPlayButton(TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement())) vm.Commit();
        }, DispatcherPriority.Background);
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
        StopSound();
        await ChooseReferenceAsync(button, vm.ReferencesIn(field), vm.GoToReferenceAsync);
    }

    private async void OnPlaySound(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not EntryFormViewModel { Sound: { } sound } vm ||
            sender is not Button { DataContext: FieldViewModel field } button) return;
        if (field.IsSoundActive) StopSound();
        else await ChooseReferenceAsync(button, vm.ReferencesIn(field), reference =>
        {
            StopSound();
            var opening = sound.ToggleAsync(field, reference);
            _playing = (sound, button, field);
            _soundTimer.Start();
            return opening;
        }, TrackPlayMenu);
    }

    private void StopSound()
    {
        _soundTimer.Stop();
        _playing?.Sound.Stop();
        _playing = null;
    }

    private void OnSoundTick(object? sender, EventArgs e)
    {
        if (_playing is not var (sound, button, field)) return;
        sound.Tick();
        // Another form, section or tab hides the only way to stop the sound.
        if (!sound.IsActive || button.DataContext != field || !button.IsEffectivelyVisible ||
            TopLevel.GetTopLevel(button) is not { IsVisible: true } root || root is Window { WindowState: WindowState.Minimized })
            StopSound();
    }

    private static async Task ChooseReferenceAsync(Button button, IReadOnlyList<AssetReference> references,
        Func<AssetReference, Task> open, Action<MenuFlyout>? opening = null)
    {
        if (references.Count == 1)
        {
            await open(references[0]);
            return;
        }

        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var reference in references)
        {
            // A TextBlock keeps underscores in asset names from becoming access keys.
            var item = new MenuItem { Header = new TextBlock { Text = reference.Name } };
            AutomationProperties.SetName(item, reference.Name);
            item.Click += async (_, _) => await open(reference);
            menu.Items.Add(item);
        }

        if (menu.Items.Count == 0) return;
        opening?.Invoke(menu);
        menu.ShowAt(button);
    }

    private async void OnShowGlossary(object? sender, RoutedEventArgs e) =>
        await GlossaryDialog.OpenAsync(this, GlossaryDialog.TargetOf(sender));

    /// <summary>Connected-field relation jump (AUD-22): switch to the target field's
    /// tab, then move focus to its editor once the tab is attached.</summary>
    private void OnRelationJump(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not EntryFormViewModel vm ||
            sender is not Button { DataContext: FieldViewModel field } ||
            field.RelationTarget is not { } target ||
            !vm.JumpToRelation(field))
        {
            return;
        }

        Dispatcher.UIThread.Post(() => FocusField(target), DispatcherPriority.Background);
    }

    /// <summary>Moves keyboard focus to a field's editor after a diagnostic
    /// jump (EDIT-02), preferring its text/combo editor over the auxiliary
    /// buttons beside it. Returns false when the field has no visible
    /// focusable editor (for example a composite flags editor).</summary>
    public bool FocusField(FieldViewModel field, bool editorOnly = false)
    {
        var controls = this.GetVisualDescendants().OfType<Control>()
            .Where(c => c.IsEffectivelyVisible && c.IsEffectivelyEnabled && c.Focusable && BelongsToField(c, field))
            .ToList();
        var control = controls.FirstOrDefault(c => c is TextBox)
            ?? controls.FirstOrDefault(c => c is ComboBox)
            ?? controls.FirstOrDefault(c => c is NumericUpDown)
            ?? (editorOnly ? null : controls.FirstOrDefault(c => c is not Button) ?? controls.FirstOrDefault());
        if (control == null || !control.Focus(NavigationMethod.Tab))
        {
            return false;
        }

        control.BringIntoView();
        if (control is TextBox textBox)
        {
            textBox.SelectAll();
        }

        return true;
    }

    private static bool BelongsToField(Control control, FieldViewModel field) =>
        ReferenceEquals(control.DataContext, field) ||
        control.GetVisualAncestors().Any(a => ReferenceEquals(a.DataContext, field));

    internal static FieldViewModel? FieldOf(object? source)
    {
        for (var current = source as StyledElement; current != null; current = current.Parent)
        {
            if (current.DataContext is FieldViewModel field) return field;
            if (current is TextBox { DataContext: SkillRowViewModel row, Tag: string part })
                return row.Editor(part);
        }
        return null;
    }

    private void OnFormContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Source is not Control control || FieldOf(control) is not { } field) return;
        e.Handled = true;
        var menu = new MenuFlyout();
        if (GlossaryDialog.TargetOf(control) is { } target)
        {
            var item = new MenuItem { Header = "Show in glossary" };
            item.Click += async (_, _) => await GlossaryDialog.OpenAsync(this, target);
            menu.Items.Add(item);
        }
        var note = new MenuItem { Header = "Field note…" };
        Shortcuts.Describe(note, ShortcutAction.FieldNotes, tooltip: false);
        note.Click += async (_, _) => await FieldNotesDialog.OpenAsync(this, field);
        menu.Items.Add(note);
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
