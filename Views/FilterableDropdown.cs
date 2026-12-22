using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace JediEdit.Views;

/// <summary>
/// AutoCompleteBox with a visible drop-down arrow and filtering. The arrow
/// opens the full option list; typing filters it. Used instead of a plain
/// AutoCompleteBox wherever users need a discoverable filterable dropdown.
/// </summary>
public sealed class FilterableDropdown : AutoCompleteBox
{
    private readonly Button _arrowButton;
    private TextBox? _textBox;
    private bool _showAll;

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
        ToolTip.SetTip(_arrowButton, "Show options");
        _arrowButton.Click += OnArrowClick;
        InnerRightContent = _arrowButton;
        DropDownClosed += (_, _) => _showAll = false;
        FilterMode = AutoCompleteFilterMode.Custom;
        ItemFilter = FilterItem;
    }

    private bool FilterItem(string? search, object? item)
    {
        if (_showAll || string.IsNullOrEmpty(search))
        {
            return true;
        }

        string value = item?.ToString() ?? string.Empty;
        return value.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    private void OnArrowClick(object? sender, RoutedEventArgs e)
    {
        if (IsDropDownOpen)
        {
            IsDropDownOpen = false;
            return;
        }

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
