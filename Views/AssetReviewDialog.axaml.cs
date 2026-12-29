using System;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

/// <summary>Lists what a save will do. Returns true when the user confirms it.</summary>
public sealed partial class AssetReviewDialog : Window
{
    private readonly Func<GameFile, CancellationToken, FileComparison> _compare = FileComparison.CompareOriginal;

    public AssetReviewDialog()
    {
        InitializeComponent();
        Changes.SelectionChanged += (_, _) => CompareText.IsEnabled = SelectedText != null;
        Opened += (_, _) =>
        {
            Changes.SelectedIndex = 0;
            Changes.ContainerFromIndex(0)?.Focus();
        };
    }

    public AssetReviewDialog(AssetReview review, Func<GameFile, CancellationToken, FileComparison> compare) : this()
    {
        _compare = compare;
        DataContext = review;
    }

    private GameFile? SelectedText => (Changes.SelectedItem as AssetReviewRow)?.Text;

    private async void OnCompare(object? sender, RoutedEventArgs e)
    {
        if (SelectedText is { } file) await new ComparisonDialog(file, _compare).ShowDialog(this);
    }

    private void OnSave(object? sender, RoutedEventArgs e) => Close(true);
    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
