using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class SectionFinderDialog : Window
{
    public SectionFinderDialog()
    {
        InitializeComponent();
        Opened += (_, _) => Search.Focus();
        Search.TextChanged += (_, _) => Refresh();
        Search.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Down || Results.SelectedIndex < 0) return;
            Results.ScrollIntoView(Results.SelectedIndex);
            (Results.ContainerFromIndex(Results.SelectedIndex) ?? Results).Focus();
            e.Handled = true;
        };
        // ListBox handles Enter before the window's default button sees it.
        Results.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Choose();
        }, RoutingStrategies.Tunnel);
        Results.SelectionChanged += (_, _) => Go.IsEnabled = Results.SelectedItem is SectionMatch { Available: true };
        Results.DoubleTapped += (_, e) =>
        {
            if (e.Source is Control { DataContext: SectionMatch { Available: true } }) Choose();
        };
        Go.Click += (_, _) => Choose();
        DataContextChanged += (_, _) => Refresh();

        void Refresh()
        {
            if (DataContext is not EntryFormViewModel form) return;
            var matches = form.FindSections(Search.Text).ToList();
            Results.ItemsSource = matches;
            Results.SelectedIndex = matches.FindIndex(m => m.Available);
            Empty.IsVisible = matches.Count == 0;
            Go.IsEnabled = Results.SelectedIndex >= 0;
        }
    }

    private void Choose()
    {
        if (Results.SelectedItem is SectionMatch { Available: true } match) Close(match);
    }

    private void Cancel(object? sender, RoutedEventArgs e) => Close();
}
