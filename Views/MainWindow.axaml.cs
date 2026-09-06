using System.ComponentModel;
using System.Threading.Tasks;
using Avalonia.Controls;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Closing += OnClosing;
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (DataContext is MainViewModel vm && !await vm.ConfirmCloseAsync())
        {
            e.Cancel = true;
        }
    }
}
