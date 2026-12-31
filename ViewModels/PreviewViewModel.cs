using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

/// <summary>Grid of class/subclass icon previews built from the class list.</summary>
public sealed class FormPreviewViewModel : ViewModelBase, IFormTab
{
    private readonly ClassIconResolver _resolver;
    private readonly Func<string, Task>? _openClass;

    public FormPreviewViewModel(ClassIconResolver resolver, Func<string, Task>? openClass = null)
    {
        _resolver = resolver;
        _openClass = openClass;
        Items = [];
    }

    public string Title => "Preview";

    public ObservableCollection<FormPreviewItemViewModel> Items { get; }

    public ObservableCollection<FormPreviewItemViewModel> PreviewItems => Items;

    public bool HasItems => Items.Count > 0;

    public bool IsEmpty => Items.Count == 0;

    public void Refresh(FormClassListViewModel? classList)
    {
        Items.Clear();
        if (classList != null)
        {
            foreach (var classItem in classList.Classes)
            {
                string classValue = classItem.Value.Trim();
                string classTitle = classValue.Length > 0 ? classValue : classItem.Title;
                Items.Add(CreateItem(
                    classItem.Value,
                    classTitle,
                    classItem.Title,
                    classItem.Key,
                    isSubclass: false,
                    parentTitle: string.Empty));

                foreach (var subclass in classItem.Subclasses)
                {
                    string subclassValue = subclass.Value.Trim();
                    string subclassTitle = subclassValue.Length > 0 ? subclassValue : subclass.Title;
                    Items.Add(CreateItem(
                        subclass.Value,
                        subclassTitle,
                        subclass.Title,
                        subclass.Key,
                        isSubclass: true,
                        parentTitle: classTitle));
                }
            }
        }

        this.RaisePropertyChanged(nameof(HasItems));
        this.RaisePropertyChanged(nameof(IsEmpty));
    }

    private FormPreviewItemViewModel CreateItem(
        string value,
        string title,
        string slotLabel,
        string key,
        bool isSubclass,
        string parentTitle)
    {
        return new FormPreviewItemViewModel(
            title,
            value,
            slotLabel,
            key,
            isSubclass,
            parentTitle,
            _resolver,
            _openClass);
    }
}

public sealed class FormPreviewItemViewModel
{
    private readonly Lazy<ResolvedClassIcon> _icon;
    private readonly Func<string, Task>? _openClass;

    internal FormPreviewItemViewModel(
        string title,
        string value,
        string slotLabel,
        string key,
        bool isSubclass,
        string parentTitle,
        ClassIconResolver resolver,
        Func<string, Task>? openClass)
    {
        Title = title;
        Name = title;
        Value = value;
        SlotLabel = slotLabel;
        Key = key;
        IsSubclass = isSubclass;
        ParentTitle = parentTitle;
        _resolver = resolver;
        _openClass = openClass;
        _icon = new Lazy<ResolvedClassIcon>(() => _resolver.Resolve(value));
        OpenCommand = ReactiveCommand.CreateFromTask(OpenAsync);
    }

    private readonly ClassIconResolver _resolver;

    private ResolvedClassIcon Icon => _icon.Value;

    public string Title { get; }
    public string Name { get; }
    public string Value { get; }
    public string SlotLabel { get; }
    public string Key { get; }
    public bool IsSubclass { get; }
    public string TypeLabel => IsSubclass ? "Subclass" : "Class";
    public string ParentTitle { get; }
    public bool HasParentLabel => ParentTitle.Length > 0;
    public string IconPath => Icon.IconPath;
    public string ResolvedPath => Icon.ResolvedPath ?? string.Empty;
    public byte[]? IconBytes => Icon.DisplayBytes;
    public bool HasIcon => IconBytes is { Length: > 0 };
    public bool HasNoIcon => !HasIcon;
    public string PlaceholderText => HasIcon
        ? string.Empty
        : !string.IsNullOrWhiteSpace(ResolvedPath)
            ? "Unsupported image format"
            : string.IsNullOrWhiteSpace(IconPath)
                ? "No icon data"
                : "Image not found";
    public string Tooltip => string.IsNullOrWhiteSpace(IconPath)
        ? Title
        : string.IsNullOrWhiteSpace(ResolvedPath)
            ? $"{Title}\n{IconPath}"
            : $"{Title}\n{IconPath}\n{ResolvedPath}";
    public ReactiveCommand<RxVoid, RxVoid> OpenCommand { get; }

    public Task OpenAsync() =>
        _openClass != null && !string.IsNullOrWhiteSpace(Value)
            ? _openClass(Value)
            : Task.CompletedTask;
}
