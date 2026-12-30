using System;
using System.IO;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace JediEdit.Views;

public sealed partial class AssetActionDialog : Window
{
    public AssetActionDialog()
    {
        InitializeComponent();
        CancelButton.Click += (_, _) => Close();
        Message.CopyingToClipboard += async (_, e) =>
        {
            e.Handled = true;
            if (Clipboard is { } clipboard) await clipboard.SetTextAsync(PathText.Unwrap(Message.SelectedText));
        };
    }

    /// <summary>Styles the action like <see cref="ConfirmDialog.IsDestructive"/>.</summary>
    public bool IsDestructive
    {
        set => ConfirmDialog.SetDestructive(ApplyButton, CancelButton, value);
    }

    public AssetActionDialog(string action, string message, string? initial = null,
        Func<string, string>? validate = null) : this()
    {
        Title = action;
        Message.Text = PathText.Wrap(message);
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
