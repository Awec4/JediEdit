using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using JediEdit.Models.Game;

namespace JediEdit.Views;

public partial class EntryGrid
{
    private GridColumnLayout _layout = new();

    private IEnumerable<EntryColumnHeader> OrderedHeaders() =>
        _layout.Order.Where(_columns.ContainsKey).Select(id => (EntryColumnHeader)_columns[id].Header!);

    private void OnColumnReordered(object? sender, DataGridColumnEventArgs e)
    {
        _layout.Reorder(EntriesGrid.Columns.OrderBy(c => c.DisplayIndex)
            .Select(c => ((EntryColumnHeader)c.Header!).Id).ToList());
        _vm?.SetColumnLayout(_widthBucket, _layout);
    }

    private void OnColumnsMenu(object? sender, RoutedEventArgs e)
    {
        var rows = new StackPanel { Spacing = 4 };
        var reset = new Button { Content = "Reset", Margin = new Thickness(0, 8, 0, 0) };
        var flyout = new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            Content = new StackPanel
            {
                Children = { new ScrollViewer { Content = rows, MaxHeight = 360 }, reset }
            }
        };
        reset.Click += (_, _) =>
        {
            Apply(null);
            flyout.Hide();
        };
        Populate();
        flyout.ShowAt(ColumnsButton);

        void Apply(GridColumnLayout? layout)
        {
            _vm?.SetColumnLayout(_widthBucket, layout);
            RebuildColumns();
            EntriesGrid.SetCurrentValue(DataGrid.SelectedItemProperty, _vm?.SelectedRow);
        }

        void Populate(string? moved = null, int direction = 0)
        {
            rows.Children.Clear();
            var ids = OrderedHeaders().Select(h => h.Id).ToList();
            foreach (var header in OrderedHeaders())
            {
                int index = ids.IndexOf(header.Id);
                var check = new CheckBox
                {
                    Content = new TextBlock { Text = header.Title },
                    IsChecked = !_layout.Hidden.Contains(header.Id),
                    IsEnabled = header.Id != "name",
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                AutomationProperties.SetName(check, header.Title);
                check.Click += (_, _) =>
                {
                    if (check.IsChecked == true) _layout.Hidden.Remove(header.Id);
                    else _layout.Hidden.Add(header.Id);
                    Apply(_layout);
                };

                var left = MoveButton("Move left", -1);
                var right = MoveButton("Move right", 1);
                var row = new Grid { ColumnDefinitions = new("*,Auto,Auto"), ColumnSpacing = 6, MinWidth = 320 };
                Grid.SetColumn(left, 1);
                Grid.SetColumn(right, 2);
                row.Children.Add(check);
                row.Children.Add(left);
                row.Children.Add(right);
                rows.Children.Add(row);
                if (header.Id == moved)
                {
                    var target = direction < 0 ? left : right;
                    (target.IsEnabled ? target : direction < 0 ? right : left).Focus(NavigationMethod.Tab);
                }

                Button MoveButton(string label, int offset)
                {
                    int destination = index + offset;
                    var button = new Button { Content = label, IsEnabled = destination >= 0 && destination < ids.Count };
                    AutomationProperties.SetName(button, $"{label}, {header.Title}");
                    button.Click += (_, _) =>
                    {
                        (ids[index], ids[destination]) = (ids[destination], ids[index]);
                        _layout.Reorder(ids);
                        Apply(_layout);
                        Populate(header.Id, offset);
                    };
                    return button;
                }
            }
        }
    }
}
