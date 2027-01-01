using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;


public sealed class FormSectionViewModel : ViewModelBase, IFormTab
{
    public FormSectionViewModel(string title)
    {
        Title = title;
        Fields = [];
        RelatedFiles = [];
        RelatedSiegeFiles = [];
        RelatedFiles.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(HasRelatedFiles));
            this.RaisePropertyChanged(nameof(HasVisibleContent));
        };
        RelatedSiegeFiles.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(HasRelatedSiegeFiles));
            this.RaisePropertyChanged(nameof(HasVisibleContent));
        };
        Fields.CollectionChanged += (_, e) =>
        {
            if (e.NewItems != null)
            {
                foreach (FieldViewModel field in e.NewItems) field.PropertyChanged += OnFieldPropertyChanged;
            }

            if (e.OldItems != null)
            {
                foreach (FieldViewModel field in e.OldItems) field.PropertyChanged -= OnFieldPropertyChanged;
            }

            this.RaisePropertyChanged(nameof(HasVisibleContent));
        };
    }

    private void OnFieldPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FieldViewModel.IsVisible))
        {
            this.RaisePropertyChanged(nameof(HasVisibleContent));
        }
    }

    public string Title { get; }
    public SkillTableViewModel? Skills { get; internal set; }

    public ObservableCollection<FieldViewModel> Fields { get; }
    public IEnumerable<FieldViewModel> TabFields => Fields;

    public ObservableCollection<FormRelatedFileViewModel> RelatedFiles { get; }

    public string RelatedHeading => Title == "Arena" ? "Map file" : "Referenced in .mbtc files";
    public bool HasRelatedFiles => RelatedFiles.Count > 0;

    public ObservableCollection<FormRelatedFileViewModel> RelatedSiegeFiles { get; }

    public bool HasRelatedSiegeFiles => RelatedSiegeFiles.Count > 0;

    /// <summary>True when the tab has anything to show: a visible field or a
    /// related file. A section whose fields are all hidden by visibility rules
    /// or variant chains is left out of the tab strip (EDIT-03), unless it
    /// still links to other files.</summary>
    public bool HasVisibleContent =>
        Fields.Any(f => f.IsVisible) || HasRelatedFiles || HasRelatedSiegeFiles;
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
