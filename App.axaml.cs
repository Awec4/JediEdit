using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

using JediEdit.Services;
using JediEdit.ViewModels;
using JediEdit.Views;

namespace JediEdit;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = new MainViewModel();
            ApplyStartupSettings(vm);
            desktop.MainWindow = new MainWindow
            {
                DataContext = vm
            };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewPlatform)
        {
            var vm = new MainViewModel();
            ApplyStartupSettings(vm);
            singleViewPlatform.MainView = new MainView
            {
                DataContext = vm
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void ApplyStartupSettings(MainViewModel vm)
    {
        // Apply the saved theme and editor font before the first window shows.
        ThemeManager.Apply(this, vm.Settings.Theme);
        Resources["EditorFontSize"] = vm.Settings.EditorFontSize;
    }
}
