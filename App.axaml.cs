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
        if (ApplicationLifetime == null)
            ThemeManager.Apply(this, ThemeManager.DefaultThemeId);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = new MainViewModel();
            ApplyStartupSettings(vm);
            var window = new MainWindow
            {
                DataContext = vm
            };
            desktop.MainWindow = window;
            window.Opened += async (_, _) => await vm.InitializeAsync();
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewPlatform)
        {
            var vm = new MainViewModel();
            ApplyStartupSettings(vm);
            var view = new MainView
            {
                DataContext = vm
            };
            singleViewPlatform.MainView = view;
            view.Loaded += async (_, _) => await vm.InitializeAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void ApplyStartupSettings(MainViewModel vm)
    {
        // Apply the saved theme and editor font before the first window shows.
        if (ThemeManager.Apply(this, vm.Settings.Theme, vm.Settings.ReduceDecoration) is { } error)
            vm.ShowTransientStatus(error);
        Resources["EditorFontSize"] = vm.Settings.EditorFontSize;
    }
}
