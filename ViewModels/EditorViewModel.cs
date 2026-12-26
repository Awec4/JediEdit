using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>Minimal raw-text editor for M1 (template-driven forms land in M2).</summary>
public sealed class EditorViewModel : ViewModelBase
{
    private string? _text;
    private bool _isEnabled;

    public string? Text
    {
        get => _text;
        set => this.RaiseAndSetIfChanged(ref _text, value);
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set => this.RaiseAndSetIfChanged(ref _isEnabled, value);
    }

    /// <summary>Counts row selections. The raw view scrolls to the selected
    /// block once per selection, so edits never move the text being read.</summary>
    public int SelectionVersion { get; private set; }

    internal void NotifySelected()
    {
        SelectionVersion++;
        this.RaisePropertyChanged(nameof(SelectionVersion));
    }
}
