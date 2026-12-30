using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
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
    private bool _selecting;
    private bool _reverting;
    private readonly MainViewModel? _editor;
    private readonly GameFile? _file;
    private ScrollViewer? _leftScroll;
    private ScrollViewer? _rightScroll;

    public ComparisonDialog()
    {
        InitializeComponent();
        LeftLines.SelectionChanged += (_, _) => SelectLine(LeftLines.SelectedIndex);
        RightLines.SelectionChanged += (_, _) => SelectLine(RightLines.SelectedIndex);
        RightLines.Loaded += (_, _) => ConnectScrolling();
        Closing += (_, e) => { if (_reverting) e.Cancel = true; };
        Closed += (_, _) =>
        {
            _closing.Cancel();
            _closing.Dispose();
        };
    }

    public ComparisonDialog(MainViewModel editor, GameEntry left, GameEntry right) : this()
    {
        LeftLocation.Text = PathText.Wrap(DuplicateItem.Describe(left));
        RightLocation.Text = PathText.Wrap(DuplicateItem.Describe(right));
        Opened += async (_, _) => await CompareAsync(token => editor.CompareEntries(left, right, token));
    }

    public ComparisonDialog(MainViewModel editor, GameFile file) : this()
    {
        _editor = editor;
        _file = file;
        Title = "Compare changes";
        BeforeHeading.Text = "Original";
        AfterHeading.Text = "Current";
        Note.Text = "Reverts update the open file only. Use Save to write changes to disk.";
        string? location = PathText.Wrap(file.SourceLocation);
        LeftLocation.Text = $"Original (as loaded)\n{location}";
        RightLocation.Text = $"Current edits\n{location}";
        AutomationProperties.SetName(LeftLines, "Original as loaded");
        AutomationProperties.SetName(RightLines, "Current edits");
        Opened += async (_, _) => await CompareAsync(token => editor.CompareChanges(file, token));
    }

    /// <summary>Shows a file's unsaved edits without offering to revert them.</summary>
    public ComparisonDialog(GameFile file, Func<GameFile, CancellationToken, FileComparison> compare) : this()
    {
        Title = "Unsaved text";
        BeforeHeading.Text = "Original";
        AfterHeading.Text = "Unsaved text";
        Note.Text = "To revert edits, close Assets and use Compare changes.";
        LeftLocation.Text = $"Original (as loaded)\n{PathText.Wrap(file.SourceLocation)}";
        RightLocation.Text = $"Unsaved text\n{PathText.Wrap(file.SourceLocation)}";
        AutomationProperties.SetName(LeftLines, "Original as loaded");
        AutomationProperties.SetName(RightLines, "Unsaved text");
        Opened += async (_, _) => await CompareAsync(token => compare(file, token).AsReadOnly());
    }

    private async Task CompareAsync(Func<CancellationToken, FileComparison> compare)
    {
        var token = _closing.Token;
        try
        {
            var result = await Task.Run(() => compare(token), token);
            if (token.IsCancellationRequested) return;
            bool initial = DataContext is not FileComparison;
            int previousIndex = LeftLines.SelectedIndex;
            _selecting = true;
            DataContext = result;
            LeftLines.SelectedIndex = RightLines.SelectedIndex = -1;
            _selecting = false;
            _change = -1;
            ChangePosition.Text = "";
            ChangeAnnouncer.Text = "";
            RevertGroup.IsEnabled = RevertLine.IsEnabled = false;
            Summary.Text = result.Summary;
            Previous.IsEnabled = Next.IsEnabled = result.Changes.Count > 0;
            FieldsTab.IsVisible = result.Fields != null;
            FieldHint.Text = result.Fields is { Count: > 0 } fields
                ? $"{fields.Count} changed field{(fields.Count == 1 ? "" : "s")}. See Raw for comments, formatting and unrecognized keys."
                : "No form fields differ. See Raw for text differences.";
            if (initial) ComparisonTabs.SelectedItem = result.Fields is { Count: > 0 } ? FieldsTab : RawTab;
            UpdateLayout();
            if (ComparisonTabs.SelectedItem == RawTab && previousIndex >= 0 && result.Changes.Count > 0)
            {
                int nearest = result.Changes.MinBy(i => Math.Abs(previousIndex - i));
                SelectLine(nearest);
                LeftLines.ScrollIntoView(nearest);
                RightLines.ScrollIntoView(nearest);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Summary.Text = $"Unable to compare files. {ex.Message}";
        }
    }

    private void ConnectScrolling()
    {
        if (_leftScroll != null) _leftScroll.ScrollChanged -= OnScroll;
        if (_rightScroll != null) _rightScroll.ScrollChanged -= OnScroll;
        _leftScroll = LeftLines.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        _rightScroll = RightLines.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        if (_leftScroll != null) _leftScroll.ScrollChanged += OnScroll;
        if (_rightScroll != null) _rightScroll.ScrollChanged += OnScroll;
    }

    private void OnScroll(object? sender, ScrollChangedEventArgs e)
    {
        if (_leftScroll == null || _rightScroll == null) return;
        if (sender == _leftScroll) Sync(_leftScroll, _rightScroll);
        else Sync(_rightScroll, _leftScroll);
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

    private void SelectLine(int index)
    {
        if (_selecting || index < 0 || DataContext is not FileComparison diff || index >= diff.Left.Lines.Count) return;
        _selecting = true;
        LeftLines.SelectedIndex = RightLines.SelectedIndex = index;
        _selecting = false;
        bool changed = diff.Left.Lines[index].Changed;
        RevertGroup.IsEnabled = RevertLine.IsEnabled = diff.CanRevert && changed;
        _change = -1;
        while (_change + 1 < diff.Changes.Count && diff.Changes[_change + 1] <= index) _change++;
        ChangePosition.Text = changed ? $"{_change + 1} of {diff.Changes.Count}" : "";
    }

    private async void OnRevertField(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: FieldChange field })
            await RevertAsync(diff => diff.RevertField(field));
    }

    private async void OnRevertLine(object? sender, RoutedEventArgs e) =>
        await RevertAsync(diff => diff.RevertRaw(LeftLines.SelectedIndex, false));

    private async void OnRevertGroup(object? sender, RoutedEventArgs e) =>
        await RevertAsync(diff => diff.RevertRaw(LeftLines.SelectedIndex, true));

    private async void OnRevertAll(object? sender, RoutedEventArgs e)
    {
        var confirm = new ConfirmDialog
        {
            Title = "Revert all changes",
            Message = $"Restore the entire file as loaded? This will discard all edits in memory for this file.\n\n{_file?.SourceLocation}",
            Action = "Revert all",
            IsDestructive = true
        };
        if (await confirm.ShowDialog<bool>(this)) await RevertAsync(_ => null);
    }

    private async Task RevertAsync(Func<FileComparison, string?> restore)
    {
        if (_reverting || _editor == null || _file == null || DataContext is not FileComparison { CanRevert: true } diff)
            return;
        _reverting = true;
        ComparisonTabs.IsEnabled = RevertAll.IsEnabled = false;
        try
        {
            await _editor.ApplyComparisonRevertAsync(diff, restore(diff));
            await CompareAsync(token => _editor.CompareChanges(_file, token));
        }
        catch (Exception ex)
        {
            Summary.Text = $"Unable to revert. {ex.Message}";
        }
        finally
        {
            ComparisonTabs.IsEnabled = RevertAll.IsEnabled = true;
            _reverting = false;
        }
    }

    private void Move(int direction)
    {
        if (DataContext is not FileComparison comparison || comparison.Changes.Count == 0) return;
        int count = comparison.Changes.Count;
        if (_change < 0 && direction < 0) _change = 0;
        _change = (_change + direction + count) % count;
        int index = comparison.Changes[_change];
        SelectLine(index);
        LeftLines.ScrollIntoView(index);
        RightLines.ScrollIntoView(index);

        string text = $"Change {_change + 1} of {count}. " +
            $"{AutomationProperties.GetName(LeftLines)}: {comparison.Left.Lines[index]}. " +
            $"{AutomationProperties.GetName(RightLines)}: {comparison.Right.Lines[index]}";
        // Only a different text is announced, and a single change is reached again and again.
        ChangeAnnouncer.Text = ChangeAnnouncer.Text == text ? text + " " : text;
    }
}
