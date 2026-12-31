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
        Opened += (_, _) => (draft.HasScore ? CapInput : SeedInput).Focus();
        ManageGenerators.Click += async (_, _) => await new PresetDialog(draft, main).ShowDialog(this);
        Generate.Click += (_, _) => draft.Preview();
        Retry.Click += (_, _) => draft.TryAgain();
        Cancel.Click += (_, _) => Close();
        Apply.Click += (_, _) =>
        {
            if (main.Form != form || draft.Apply()) Close();
        };
    }
}
