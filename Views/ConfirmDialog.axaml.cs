using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace JediEdit.Views;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog()
    {
        InitializeComponent();
        YesButton.Click += (_, _) => Close(true);
        NoButton.Click += (_, _) => Close(false);
        Opened += (_, _) =>
        {
            // Screen readers read what has focus, so a notice's message goes with its button.
            if (!IsNotice) return;
            AutomationProperties.SetHelpText(YesButton, Message);
            YesButton.Focus();
        };
    }

    private string _message = string.Empty;
    public string Message
    {
        get => _message;
        set
        {
            _message = value;
            MessageText.Text = PathText.Wrap(value);
        }
    }

    private string _action = "Yes";
    private bool _isNotice;
    private bool _isDestructive;

    /// <summary>Names what the first button does, in place of Yes and No.</summary>
    public string Action
    {
        set
        {
            _action = value;
            if (!_isNotice) YesButton.Content = value;
            NoButton.Content = "Cancel";
        }
    }

    /// <summary>The action loses work, so Enter cancels and the button is not highlighted.</summary>
    public bool IsDestructive
    {
        get => _isDestructive;
        set
        {
            _isDestructive = value;
            SetDestructive(YesButton, NoButton, value);
        }
    }

    internal static void SetDestructive(Button action, Button cancel, bool value)
    {
        action.IsDefault = !value;
        cancel.IsDefault = value;
        action.Classes.Set("accent", !value);
        action.Classes.Set("destructive", value);
    }

    /// <summary>Hides the No button and labels the other OK.</summary>
    public bool IsNotice
    {
        get => _isNotice;
        set
        {
            _isNotice = value;
            NoButton.IsVisible = !value;
            YesButton.Content = value ? "OK" : _action;
            YesButton.IsCancel = value;
        }
    }
}
