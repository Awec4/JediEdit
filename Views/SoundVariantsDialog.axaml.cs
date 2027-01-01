using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class SoundVariantsDialog : Window
{
    private SoundVariantsViewModel Model => (SoundVariantsViewModel)DataContext!;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(30) };

    public SoundVariantsDialog()
    {
        InitializeComponent();
        // The list takes Enter for itself to select the focused item.
        Variants.AddHandler(KeyDownEvent, OnListKey, RoutingStrategies.Bubble, handledEventsToo: true);
        _timer.Tick += (_, _) => Model.Player.Tick();
        Opened += (_, _) =>
        {
            Model.Player.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SoundPlayerViewModel.IsPlaying)) _timer.IsEnabled = Model.Player.IsPlaying;
            };
            PlaySet.Focus();
        };
        // A sound must not go on from a window that nobody can see.
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty && WindowState == WindowState.Minimized) Model.StopPlaying();
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            Model.Dispose();
        };
    }

    private void OnPlaySet(object? sender, RoutedEventArgs e) => Model.Toggle();
    private void OnPlaySelected(object? sender, RoutedEventArgs e) => Model.PlaySelected();

    private void OnListKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        Model.PlaySelected();
    }

    private void OnRename(object? sender, RoutedEventArgs e)
    {
        if (Model.StageRenames()) Close();
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
