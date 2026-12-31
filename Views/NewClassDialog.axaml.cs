using Avalonia.Automation;
using Avalonia.Controls;

namespace JediEdit.Views;

public sealed partial class NewClassDialog : Window
{
    public NewClassDialog()
    {
        InitializeComponent();
        Opened += (_, _) => ClassName.Focus();
        Choose.Click += (_, _) => Close(ClassName.Text ?? "");
        Cancel.Click += (_, _) => Close();
    }

    public string Message
    {
        init
        {
            Description.Text = value;
            AutomationProperties.SetHelpText(ClassName, value);
        }
    }
}
