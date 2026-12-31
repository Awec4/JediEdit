using Avalonia.Controls;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class RandomizerDialog : Window
{
    public RandomizerDialog() => InitializeComponent();

    public RandomizerDialog(MainViewModel main, EntryFormViewModel form) : this()
    {
        var draft = form.CreateRandomizer();
        DataContext = draft;
        Opened += (_, _) => CapInput.Focus();
        Generate.Click += (_, _) => draft.Preview();
        Retry.Click += (_, _) => draft.TryAgain();
        Cancel.Click += (_, _) => Close();
        Apply.Click += (_, _) =>
        {
            if (main.Form != form || draft.Apply()) Close();
        };
    }
}
