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
    }

    public string Message
    {
        get => MessageText.Text ?? string.Empty;
        set => MessageText.Text = value;
    }

    /// <summary>Hides the No button and labels the other OK.</summary>
    public bool IsNotice
    {
        get => !NoButton.IsVisible;
        set
        {
            NoButton.IsVisible = !value;
            YesButton.Content = value ? "OK" : "Yes";
            YesButton.IsCancel = value;
        }
    }
}
