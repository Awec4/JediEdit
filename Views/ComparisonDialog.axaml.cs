using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class ComparisonDialog : Window
{
    private readonly CancellationTokenSource _closing = new();
    private int _change = -1;
    private bool _scrolling;

    public ComparisonDialog()
    {
        InitializeComponent();
        Closed += (_, _) =>
        {
            _closing.Cancel();
            _closing.Dispose();
        };
    }

    public ComparisonDialog(GameEntry left, GameEntry right) : this()
    {
        LeftLocation.Text = DuplicateItem.Describe(left);
        RightLocation.Text = DuplicateItem.Describe(right);
        Opened += async (_, _) => await CompareAsync(left, right);
    }

    private async Task CompareAsync(GameEntry left, GameEntry right)
    {
        var token = _closing.Token;
        try
        {
            var result = await Task.Run(() => FileComparison.Create(left, right, token), token);
            if (token.IsCancellationRequested) return;
            DataContext = result;
            Summary.Text = result.Summary;
            Previous.IsEnabled = Next.IsEnabled = result.Changes.Count > 0;
            UpdateLayout();
            var first = LeftLines.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
            var second = RightLines.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
            if (first != null && second != null)
            {
                first.ScrollChanged += (_, _) => Sync(first, second);
                second.ScrollChanged += (_, _) => Sync(second, first);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Summary.Text = $"Unable to compare files. {ex.Message}";
        }
    }

    private void Sync(ScrollViewer source, ScrollViewer target)
    {
        if (_scrolling || Math.Abs(target.Offset.Y - source.Offset.Y) < 0.5) return;
        _scrolling = true;
        try { target.Offset = new Vector(target.Offset.X, source.Offset.Y); }
        finally { _scrolling = false; }
    }

    private void OnNext(object? sender, RoutedEventArgs e) => Move(1);
    private void OnPrevious(object? sender, RoutedEventArgs e) => Move(-1);
    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    private void Move(int direction)
    {
        if (DataContext is not FileComparison comparison || comparison.Changes.Count == 0) return;
        int count = comparison.Changes.Count;
        if (_change < 0 && direction < 0) _change = 0;
        _change = (_change + direction + count) % count;
        int index = comparison.Changes[_change];
        LeftLines.SelectedIndex = RightLines.SelectedIndex = index;
        LeftLines.ScrollIntoView(index);
        RightLines.ScrollIntoView(index);
        ChangePosition.Text = $"{_change + 1} of {count}";
    }
}
