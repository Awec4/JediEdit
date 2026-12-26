using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;


public sealed class FormSectionViewModel : ViewModelBase
{
    public FormSectionViewModel(string title)
    {
        Title = title;
        Fields = [];
        RelatedFiles = [];
        RelatedSiegeFiles = [];
        RelatedFiles.CollectionChanged += (_, _) => this.RaisePropertyChanged(nameof(HasRelatedFiles));
        RelatedSiegeFiles.CollectionChanged += (_, _) => this.RaisePropertyChanged(nameof(HasRelatedSiegeFiles));
    }

    public string Title { get; }

    public ObservableCollection<FieldViewModel> Fields { get; }

    public ObservableCollection<FormRelatedFileViewModel> RelatedFiles { get; }

    public bool HasRelatedFiles => RelatedFiles.Count > 0;

    public ObservableCollection<FormRelatedFileViewModel> RelatedSiegeFiles { get; }

    public bool HasRelatedSiegeFiles => RelatedSiegeFiles.Count > 0;
}

/// <summary>Clickable linked file shown in a form section (for example an .mbtc
/// that references the current .mbch class).</summary>
public sealed class FormRelatedFileViewModel : ViewModelBase
{
    private readonly Func<Task> _open;

    public FormRelatedFileViewModel(GameFile file, Func<Task> open)
    {
        File = file;
        Title = file.FileName;
        _open = open;
        OpenCommand = ReactiveCommand.CreateFromTask(OpenAsync);
    }

    public GameFile File { get; }
    public string Title { get; }
    public ReactiveCommand<RxVoid, RxVoid> OpenCommand { get; }

    public Task OpenAsync() => _open();
}
