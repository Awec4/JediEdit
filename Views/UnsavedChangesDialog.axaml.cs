using Avalonia.Automation;
using Avalonia.Controls;
using JediEdit.ViewModels;

namespace JediEdit.Views;

/// <summary>Asks whether to save, discard or keep editing. Returns a <see cref="CloseChoice"/>.</summary>
public partial class UnsavedChangesDialog : Window
{
    public UnsavedChangesDialog()
    {
        InitializeComponent();
        SaveButton.Click += (_, _) => Close(CloseChoice.Save);
        DiscardButton.Click += (_, _) => Close(CloseChoice.Discard);
        CancelButton.Click += (_, _) => Close(CloseChoice.Cancel);
        Opened += (_, _) =>
        {
            // Screen readers read what has focus, so the message goes with the first button.
            AutomationProperties.SetHelpText(SaveButton, Message);
            SaveButton.Focus();
        };
    }

    public string Message
    {
        get => MessageText.Text ?? string.Empty;
        set => MessageText.Text = value;
    }
}
