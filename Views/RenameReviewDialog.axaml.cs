using Avalonia.Controls;
using Avalonia.Interactivity;

namespace JediEdit.Views;

public sealed partial class RenameReviewDialog : Window
{
    public RenameReviewDialog() => InitializeComponent();
    private void OnApply(object? sender, RoutedEventArgs e) => Close(true);
    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
