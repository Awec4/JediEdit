using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace JediEdit.Views;

/// <summary>Lets Tab walk through a virtualizing list whose rows hold buttons or check
/// boxes. The panel appends a reused row to its children, and Tab follows the order of the
/// children unless they have a tab index. Rows outside the visible part do not exist, so Tab
/// would leave the list there.</summary>
internal static class VirtualTabOrder
{
    // A file header without controls can stand between two rows.
    private const int RowsAhead = 2;

    public static void Follow(ItemsControl list)
    {
        KeyboardNavigation.SetTabNavigation(list, KeyboardNavigationMode.Local);
        list.ContainerPrepared += (_, e) => Set(e.Container, e.Index);
        list.ContainerIndexChanged += (_, e) => Set(e.Container, e.NewIndex);
        list.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Tab && (e.KeyModifiers & ~KeyModifiers.Shift) == 0) MoveInList(list, e);
        }, RoutingStrategies.Tunnel);
    }

    private static void Set(Control container, int index)
    {
        KeyboardNavigation.SetTabNavigation(container, KeyboardNavigationMode.Local);
        KeyboardNavigation.SetTabIndex(container, index);
    }

    /// <summary>Moves to the next control of the row or of the rows after it, creating
    /// those first. At either end of the list, Tab leaves it as usual.</summary>
    private static void MoveInList(ItemsControl list, KeyEventArgs e)
    {
        var row = (e.Source as Control)?.GetSelfAndVisualAncestors().OfType<Control>()
            .FirstOrDefault(c => list.IndexFromContainer(c) >= 0);
        if (row == null) return;

        int step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1;
        int index = list.IndexFromContainer(row);
        var stops = Stops(row);
        int stop = stops.IndexOf((InputElement)e.Source!);
        var target = stop < 0 ? null : stops.ElementAtOrDefault(stop + step);
        for (int i = 1; target == null && i <= RowsAhead; i++)
        {
            int next = index + i * step;
            if (next < 0 || next >= list.ItemCount) return;
            if (list.ContainerFromIndex(next) == null)
            {
                list.ScrollIntoView(next);
                list.UpdateLayout();
            }

            if (list.ContainerFromIndex(next) is not { } container) return;
            stops = Stops(container);
            target = step > 0 ? stops.FirstOrDefault() : stops.LastOrDefault();
        }

        if (target != null) e.Handled = target.Focus(NavigationMethod.Tab, e.KeyModifiers);
    }

    private static List<InputElement> Stops(Control row) => row.GetVisualDescendants().OfType<InputElement>()
        .Where(c => c.Focusable && c.IsEffectivelyVisible && c.IsEffectivelyEnabled && KeyboardNavigation.GetIsTabStop(c))
        .ToList();
}
