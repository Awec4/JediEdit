using Avalonia.Automation;
using Avalonia.Controls;
using JediEdit.Services;

namespace JediEdit.Views;

internal sealed partial class FolderScopeDialog : Window
{
    public FolderScopeDialog()
    {
        InitializeComponent();
        TopOnly.Click += (_, _) => Close(false);
        Include.Click += (_, _) => Close(true);
        Cancel.Click += (_, _) => Close(null);
    }

    internal FolderScopeDialog(FolderScan scan) : this()
    {
        Counts.Text = $"Recognized files in this folder: {scan.TopLevel.Length}\n" +
            $"Additional files in subfolders: {scan.NestedCount}" +
            (scan.Skipped == 0 ? "" : $"\n{scan.SkipMessage}");
        AutomationProperties.SetHelpText(TopOnly, Counts.Text);
        AutomationProperties.SetHelpText(Include, Counts.Text);
    }
}
