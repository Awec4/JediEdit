using Avalonia.Controls;

namespace JediEdit.Views;

public sealed partial class UsageExplanationDialog : Window
{
    public UsageExplanationDialog()
    {
        InitializeComponent();
        Opened += (_, _) => Dismiss.Focus();
        Dismiss.Click += (_, _) => Close();
    }
}
