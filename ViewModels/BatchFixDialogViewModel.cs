using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

/// <summary>One row of the batch-fix preview (AUD-06): a file group header or
/// one fix with its old and new text. Fixes start checked and can each be
/// unticked.</summary>
public sealed class BatchFixItemViewModel : ViewModelBase
{
    public BatchFixItemViewModel(BatchFixPreviewItem preview)
    {
        Preview = preview;
    }

    private BatchFixItemViewModel(string fileLabel)
    {
        _fileLabel = fileLabel;
        IsGroupHeader = true;
    }

    public static BatchFixItemViewModel Header(string fileLabel) => new(fileLabel);

    public BatchFixPreviewItem? Preview { get; }

    public bool IsGroupHeader { get; }

    private readonly string _fileLabel = string.Empty;

    public string FileLabel => IsGroupHeader ? _fileLabel : Preview!.FileLabel;

    public string Location => Preview?.Issue.Location ?? string.Empty;
    public string Code => Preview?.Issue.Code ?? string.Empty;
    public string OldText => Preview?.OldText ?? string.Empty;
    public string NewText => Preview?.NewText ?? string.Empty;
    public string Message => Preview?.Issue.Message ?? string.Empty;

    public string AutomationName => IsGroupHeader
        ? FileLabel
        : $"Apply fix at {Location} in {FileLabel}: {NewText}";

    private bool _isChecked = true;
    public bool IsChecked
    {
        get => _isChecked;
        set => this.RaiseAndSetIfChanged(ref _isChecked, value);
    }
}

/// <summary>Preview and apply of safe batch fixes (AUD-06). Apply and undo are
/// callbacks into the main view model, so the dialog itself owns no files.</summary>
public sealed class BatchFixDialogViewModel : ViewModelBase
{
    private readonly Func<IReadOnlyList<BatchFixPreviewItem>, Action<int>, CancellationToken, Task<BatchFixResult>>? _apply;
    private readonly Func<Task<BatchUndoResult>>? _undo;

    public BatchFixDialogViewModel() : this([])
    {
    }

    public BatchFixDialogViewModel(IReadOnlyList<BatchFixPreviewItem> preview,
        Func<IReadOnlyList<BatchFixPreviewItem>, Action<int>, CancellationToken, Task<BatchFixResult>>? apply = null,
        Func<Task<BatchUndoResult>>? undo = null)
    {
        _apply = apply;
        _undo = undo;
        string? group = null;
        foreach (var item in preview)
        {
            if (group != item.FileLabel)
            {
                group = item.FileLabel;
                Items.Add(BatchFixItemViewModel.Header(group));
            }

            Items.Add(new BatchFixItemViewModel(item));
        }

        ApplyFixesCommand = ReactiveCommand.CreateFromTask(ApplyAsync);
        UndoFixesCommand = ReactiveCommand.CreateFromTask(UndoAsync);
        CancelCommand = ReactiveCommand.Create(Cancel);
        // Without an observer an error in a command ends the app.
        foreach (var command in new[] { ApplyFixesCommand, UndoFixesCommand, CancelCommand })
        {
            command.ThrownExceptions.Subscribe(ex => StatusText = $"Error: {ex.Message}");
        }
    }

    public ObservableCollection<BatchFixItemViewModel> Items { get; } = new();

    public ReactiveCommand<RxVoid, RxVoid> ApplyFixesCommand { get; }
    public ReactiveCommand<RxVoid, RxVoid> UndoFixesCommand { get; }
    public ReactiveCommand<RxVoid, RxVoid> CancelCommand { get; }

    private CancellationTokenSource? _applying;

    /// <summary>Completes, without ever failing, once no batch is being applied.</summary>
    public Task Applying { get; private set; } = Task.CompletedTask;

    /// <summary>Stops a running batch after the fix it is at.</summary>
    public void Cancel() => _applying?.Cancel();

    private bool _isApplying;
    public bool IsApplying
    {
        get => _isApplying;
        private set
        {
            _isApplying = value;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(CanApply));
        }
    }

    private int _progress;

    /// <summary>Fixes handled so far, out of <see cref="FixCount"/>.</summary>
    public int Progress
    {
        get => _progress;
        private set => this.RaiseAndSetIfChanged(ref _progress, value);
    }

    /// <summary>One batch at a time: Undo here covers the batch of this dialog, so it has
    /// to be undone before others can be applied.</summary>
    public bool CanApply => !IsApplying && !CanUndo;

    /// <summary>The fixes still ticked, in preview order.</summary>
    public IReadOnlyList<BatchFixPreviewItem> CheckedItems =>
        Items.Where(i => !i.IsGroupHeader && i.IsChecked).Select(i => i.Preview!).ToList();

    public int FixCount => Items.Count(i => !i.IsGroupHeader);

    private string _statusText = string.Empty;
    public string StatusText
    {
        get => _statusText;
        private set => this.RaiseAndSetIfChanged(ref _statusText, value);
    }

    public string SummaryText => FixCount == 1
        ? "1 safe fix. Unticking fixes leaves them for the single-fix button."
        : $"{FixCount} safe fixes. Unticking fixes leaves them for the single-fix button.";

    private bool _hasApplied;
    public bool HasApplied
    {
        get => _hasApplied;
        private set => this.RaiseAndSetIfChanged(ref _hasApplied, value);
    }

    private bool _canUndo;
    public bool CanUndo
    {
        get => _canUndo;
        private set
        {
            _canUndo = value;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(CanApply));
        }
    }

    /// <summary>Applies the ticked fixes through the main view model and
    /// reports what was applied and skipped.</summary>
    public async Task ApplyAsync()
    {
        if (_apply == null || !CanApply)
        {
            return;
        }

        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Applying = done.Task;
        using var cancellation = new CancellationTokenSource();
        _applying = cancellation;
        Progress = 0;
        StatusText = string.Empty;
        IsApplying = true;
        try
        {
            var result = await _apply(CheckedItems, handled => Progress = handled, cancellation.Token);
            HasApplied = result.Applied > 0;
            CanUndo = HasApplied;
            StatusText = Describe(result.Applied, result.Skipped, result.Messages, "Applied", "fix", "fixes");
        }
        finally
        {
            _applying = null;
            IsApplying = false;
            done.SetResult();
        }
    }

    /// <summary>Undoes the batch just applied from this dialog.</summary>
    public async Task UndoAsync()
    {
        if (_undo == null)
        {
            return;
        }

        var result = await _undo();
        CanUndo = result.CanRetry;
        StatusText = Describe(result.Restored, result.Skipped, result.Messages, "Undid fixes in", "file", "files");
    }

    private static string Describe(int done, int skipped, IReadOnlyList<string> messages,
        string verb, string singular, string plural)
    {
        string head = done == 1 ? $"{verb} 1 {singular}." : $"{verb} {done} {plural}.";
        if (skipped > 0)
        {
            head += $" Skipped {skipped}.";
        }

        return messages.Count == 0 ? head : head + "\n" + string.Join("\n", messages);
    }
}
