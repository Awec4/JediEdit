using System;
using System.Linq;
using System.Collections.Generic;
using Avalonia.Controls.Templates;
using JediEdit.Models.Game;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using JediEdit.Services;

namespace JediEdit.Views;

/// <summary>
/// AutoCompleteBox with a visible drop-down arrow and filtering. The arrow
/// (or Alt+Down / F4) opens the full option list; typing filters it. Used instead of a plain
/// AutoCompleteBox wherever users need a discoverable filterable dropdown.
/// </summary>
public sealed class FilterableDropdown : AutoCompleteBox
{
    private readonly Button _arrowButton;
    private TextBox? _textBox;
    private bool _showAll;
    private int? _targetCaret;
    private Func<string, bool>? _categoryFilter;
    private readonly StackPanel _buttons;
    private Button? _categoryButton;
    private AssetCategory _category = AssetCategory.Any;
    private string? _categoryType;

    public static readonly StyledProperty<AssetCategorySource?> CategorySourceProperty =
        AvaloniaProperty.Register<FilterableDropdown, AssetCategorySource?>(nameof(CategorySource));

    public static readonly StyledProperty<MapTargets?> TargetsProperty =
        AvaloniaProperty.Register<FilterableDropdown, MapTargets?>(nameof(Targets));

    public MapTargets? Targets
    {
        get => GetValue(TargetsProperty);
        set => SetValue(TargetsProperty, value);
    }

    public AssetCategorySource? CategorySource
    {
        get => GetValue(CategorySourceProperty);
        set => SetValue(CategorySourceProperty, value);
    }

    public static readonly StyledProperty<IReadOnlyList<string>?> OpenedNamesProperty =
        AvaloniaProperty.Register<FilterableDropdown, IReadOnlyList<string>?>(nameof(OpenedNames));
    public static readonly StyledProperty<FolderNames?> FolderNamesProperty =
        AvaloniaProperty.Register<FilterableDropdown, FolderNames?>(nameof(FolderNames));

    public IReadOnlyList<string>? OpenedNames
    {
        get => GetValue(OpenedNamesProperty);
        set => SetValue(OpenedNamesProperty, value);
    }

    public FolderNames? FolderNames
    {
        get => GetValue(FolderNamesProperty);
        set => SetValue(FolderNamesProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TargetsProperty)
            TextSelector = Targets == null ? null : (search, choice) =>
                MapTargets.Complete(search ?? "", _targetCaret ?? _textBox?.CaretIndex ?? search?.Length ?? 0, choice ?? "");
        if (change.Property == OpenedNamesProperty || change.Property == FolderNamesProperty || change.Property == TargetsProperty)
        {
            var merged = FolderNames?.Merge(OpenedNames ?? []);
            // Keep the actual items as strings so picking one never writes the label.
            if (Targets is { } targets) ItemTemplate = new FuncDataTemplate<string>((name, _) =>
                new TextBlock { Text = targets.Labels.GetValueOrDefault(name, name) });
            else if (merged == null) ClearValue(ItemTemplateProperty);
            else ItemTemplate = new FuncDataTemplate<string>((name, _) =>
                new TextBlock { Text = merged.Additional.Contains(name) ? $"{name} (not opened in this profile)" : name });
            ItemsSource = merged?.Items ?? OpenedNames;
        }
        if (change.Property != CategorySourceProperty) return;
        if (CategorySource != null && _categoryButton == null)
        {
            _categoryButton = new Button
            {
                Focusable = false, IsTabStop = false,
                Padding = new Thickness(5, 0), MinHeight = 0, MaxWidth = 112,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0)
            };
            _categoryButton.Click += (_, _) => ShowCategories();
            _buttons.Children.Insert(0, _categoryButton);
        }
        if (_categoryButton != null)
        {
            _categoryButton.IsVisible = CategorySource != null;
            if (CategorySource is not { } source)
            {
                _categoryFilter = null;
                return;
            }
            var selected = _categoryType == source.TypeId
                ? source.Options.FirstOrDefault(option => option.Id == _category.Id) : null;
            _categoryType = source.TypeId;
            SelectCategory(selected ?? AssetCategory.Any);
        }
    }

    private void ShowCategories()
    {
        if (CategorySource == null || _categoryButton == null) return;
        IsDropDownOpen = false;
        var menu = new MenuFlyout();
        foreach (var option in CategorySource.Options)
        {
            var item = new MenuItem { Header = option.Label, ToggleType = MenuItemToggleType.Radio,
                GroupName = "Category", IsChecked = option == _category };
            // The popup installs its own initial focus when it opens.
            if (option == _category)
                menu.Opened += (_, _) => Dispatcher.UIThread.Post(() => item.Focus(), DispatcherPriority.Input);
            item.Click += (_, _) => SelectCategory(option);
            menu.Items.Add(item);
        }
        menu.ShowAt(_categoryButton);
    }

    private void SelectCategory(AssetCategory category)
    {
        _category = category;
        _categoryFilter = CategorySource?.Filter(category);
        if (_categoryButton == null) return;
        _categoryButton.Content = category == AssetCategory.Any ? "Category" : category.Label;
        AutomationProperties.SetName(_categoryButton, $"Filter suggestions by category, {category.Label}");
        ToolTip.SetTip(_categoryButton, $"Filter suggestions by category ({category.Label}, Alt+C)");
    }

    protected override Type StyleKeyOverride => typeof(AutoCompleteBox);

    public FilterableDropdown()
    {
        MinimumPrefixLength = 0;
        _arrowButton = new Button
        {
            Content = "\u25BE",
            Focusable = false,
            IsTabStop = false,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(4, 0, 0, 0),
            MinWidth = 0,
            MinHeight = 0,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        AutomationProperties.SetName(_arrowButton, "Show options");
        ToolTip.SetTip(_arrowButton, "Show options (Alt+Down)");
        _arrowButton.Click += (_, _) => ToggleAllOptions();
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        _buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { _arrowButton } };
        InnerRightContent = _buttons;
        DropDownClosed += (_, _) => { _showAll = false; _targetCaret = null; };
        FilterMode = AutoCompleteFilterMode.Custom;
        ItemFilter = FilterItem;
    }

    private bool FilterItem(string? search, object? item)
    {
        if (_categoryFilter != null && (item is not string name || !_categoryFilter(name))) return false;
        if (_showAll || string.IsNullOrEmpty(search))
        {
            return true;
        }

        string value = item?.ToString() ?? string.Empty;
        if (Targets != null)
        {
            _targetCaret = _textBox?.CaretIndex ?? search.Length;
            var (start, end) = MapTargets.Segment(search, _targetCaret.Value);
            search = search[start..end];
        }
        return value.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.C && e.KeyModifiers == KeyModifiers.Alt && CategorySource != null)
        {
            ShowCategories();
            e.Handled = true;
            return;
        }
        if ((e.Key == Key.F4 && e.KeyModifiers == KeyModifiers.None) ||
            (e.Key == Key.Down && e.KeyModifiers == KeyModifiers.Alt))
        {
            ToggleAllOptions();
            e.Handled = true;
        }
    }

    private void ToggleAllOptions()
    {
        if (IsDropDownOpen)
        {
            IsDropDownOpen = false;
            return;
        }

        // AutoCompleteBox moves the caret to the end when it previews a highlighted choice.
        if (Targets != null) _targetCaret = _textBox?.CaretIndex;
        _showAll = true;
        Focus();
        IsDropDownOpen = true;
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        if (_textBox != null)
        {
            _textBox.PropertyChanged -= OnTextBoxPropertyChanged;
        }

        base.OnApplyTemplate(e);
        _textBox = e.NameScope.Find<TextBox>("PART_TextBox");
        if (_textBox != null)
        {
            _textBox.PropertyChanged += OnTextBoxPropertyChanged;
            // Focus lands on the inner text box, so it needs the name and state.
            _textBox[!AutomationProperties.NameProperty] = this[!AutomationProperties.NameProperty];
            _textBox[!AutomationProperties.HelpTextProperty] = this[!AutomationProperties.HelpTextProperty];
        }
    }

    private void OnTextBoxPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TextBox.TextProperty)
        {
            _showAll = false;
        }
    }
}
