using System;
using System.IO;
using Avalonia.Automation;
using Avalonia.Controls;

namespace JediEdit.Views;

public sealed partial class AssetActionDialog : Window
{
    public AssetActionDialog()
    {
        InitializeComponent();
        CancelButton.Click += (_, _) => Close();
    }

    public AssetActionDialog(string action, string message, string? initial = null,
        Func<string, string>? validate = null) : this()
    {
        Title = action;
        Message.Text = message;
        ApplyButton.Content = action;
        PathPanel.IsVisible = initial != null;
        Destination.Text = initial;
        Opened += (_, _) =>
        {
            if (initial == null) return;
            Destination.Focus();
            Destination.SelectionStart = initial.LastIndexOf('/') + 1;
            Destination.SelectionEnd = initial.Length;
        };
        ApplyButton.Click += (_, _) =>
        {
            try
            {
                Close(validate == null ? action : validate(Destination.Text ?? ""));
            }
            catch (InvalidDataException ex)
            {
                Error.IsVisible = true;
                Error.Text = ex.Message;
                AutomationProperties.SetHelpText(Destination, ex.Message);
                Destination.Focus();
            }
        };
    }
}
