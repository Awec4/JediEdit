using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;


/// <summary>One existing class slot in a form class list.</summary>
public sealed class FormClassItemViewModel : ViewModelBase
{
    private readonly FieldTemplate? _fieldTemplate;
    private bool _isDirty;
    private string _error = string.Empty;

    public FormClassItemViewModel(
        FormClassListViewModel owner,
        FaBlockToken block,
        FaKeyValueToken token,
        int slot,
        string label,
        FieldTemplate? fieldTemplate)
    {
        Owner = owner;
        Block = block;
        Token = token;
        Slot = slot;
        Title = label;
        Label = label;
        _fieldTemplate = fieldTemplate;
        _value = token.Value;
        Key = token.Key;
        Suggestions = owner.Suggestions;
        Subclasses = [];
        AddSubclassCommand = ReactiveCommand.Create(() => { Owner.AddSubclass(this); });
        OpenCommand = ReactiveCommand.CreateFromTask(OpenAsync);
        RemoveCommand = ReactiveCommand.Create(() => { Owner.RemoveClass(this); });
    }

    public FormClassListViewModel Owner { get; }
    public FaBlockToken Block { get; }
    public FaKeyValueToken Token { get; }
    public int Slot { get; }
    public int ClassNumber => Slot;
    public string Title { get; }
    public string Label { get; }
    public string Key { get; }
    public IReadOnlyList<string> Suggestions { get; }
    public ObservableCollection<FormSubclassItemViewModel> Subclasses { get; }
    public ReactiveCommand<RxVoid, RxVoid> AddClassCommand => Owner.AddClassCommand;
    public ReactiveCommand<RxVoid, RxVoid> AddSubclassCommand { get; }
    public ReactiveCommand<RxVoid, RxVoid> OpenCommand { get; }
    public ReactiveCommand<RxVoid, RxVoid> RemoveCommand { get; }

    public Task OpenAsync() => Owner.OpenClassAsync(Value);

    public bool CanAddSubclass => Owner.CanAddSubclass(this);

    public bool ShowsSubclasses => Owner.SupportsSubclasses;

    public string ClassPlaceholder => $"Select {Owner.ClassExtension}";

    public string ClassOpenToolTip => $"Open {Owner.ClassExtension} in form view";

    private string _value;
    public string Value
    {
        get => _value;
        set
        {
            if (string.Equals(_value, value, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _value, value);
            IsDirty = true;
        }
    }

    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isDirty, value);
            this.RaisePropertyChanged(nameof(AccessibleHelp));
        }
    }

    public string Error
    {
        get => _error;
        private set
        {
            bool changed = !string.Equals(_error, value, StringComparison.Ordinal);
            this.RaiseAndSetIfChanged(ref _error, value);
            if (changed)
            {
                this.RaisePropertyChanged(nameof(HasError));
                this.RaisePropertyChanged(nameof(AccessibleHelp));
            }
        }
    }

    public bool HasError => _error.Length > 0;

    /// <summary>True when a commit refuses the value, so it is not in the document.</summary>
    internal bool IsRejected => IsDirty && Value.Contains('"') &&
        !string.Equals(Token.Value, Value, StringComparison.Ordinal);

    public string AccessibleHelp => AccessibleText.Help(IsDirty, Error);

    internal void NotifySubclassCountChanged() => this.RaisePropertyChanged(nameof(CanAddSubclass));

    internal void InsertSubclassInOrder(FormSubclassItemViewModel item)
    {
        int index = 0;
        while (index < Subclasses.Count && Subclasses[index].Slot < item.Slot)
        {
            index++;
        }

        Subclasses.Insert(index, item);
    }

    internal bool Commit(FaDocument document, EnumDataService enums)
    {
        if (!IsDirty)
        {
            Error = string.Empty;
            return false;
        }

        if (Value.Contains('"'))
        {
            Error = "Value cannot contain a double quote (\").";
            return false;
        }

        if (string.Equals(Token.Value, Value, StringComparison.Ordinal))
        {
            Error = _fieldTemplate == null
                ? string.Empty
                : MbchValidator.ValidateValue(Key, Value, _fieldTemplate, enums)?.Message ?? string.Empty;
            return false;
        }

        Token.SetValue(Value, Token.IsValueQuoted || (_fieldTemplate?.Quoted ?? true));
        Error = _fieldTemplate == null
            ? string.Empty
            : MbchValidator.ValidateValue(Key, Value, _fieldTemplate, enums)?.Message ?? string.Empty;
        return true;
    }
}

/// <summary>One existing subclass slot grouped under its parent class.</summary>
public sealed class FormSubclassItemViewModel : ViewModelBase
{
    private FieldTemplate? _fieldTemplate;
    private bool _isDirty;
    private string _error = string.Empty;

    public FormSubclassItemViewModel(
        FormClassListViewModel owner,
        FormClassItemViewModel parentClass,
        FaBlockToken block,
        FaKeyValueToken token,
        int slot,
        string label,
        FieldTemplate? fieldTemplate)
    {
        Owner = owner;
        ParentClass = parentClass;
        Block = block;
        Token = token;
        Slot = slot;
        Title = label;
        Label = label;
        _fieldTemplate = fieldTemplate;
        _value = token.Value;
        Key = token.Key;
        Suggestions = owner.Suggestions;
        OpenCommand = ReactiveCommand.CreateFromTask(OpenAsync);
        RemoveCommand = ReactiveCommand.Create(() => { Owner.RemoveSubclass(this); });
    }

    public FormClassListViewModel Owner { get; }
    public FormClassItemViewModel ParentClass { get; private set; }
    public FaBlockToken Block { get; private set; }
    public FaKeyValueToken Token { get; }
    public int Slot { get; private set; }
    public int SubclassNumber => Slot;
    public string Title { get; private set; }
    public string Label { get; private set; }
    public string Key { get; private set; }
    public IReadOnlyList<string> Suggestions { get; }
    public ReactiveCommand<RxVoid, RxVoid> OpenCommand { get; }
    public ReactiveCommand<RxVoid, RxVoid> RemoveCommand { get; }

    public Task OpenAsync() => Owner.OpenClassAsync(Value);

    public string ClassPlaceholder => $"Select {Owner.ClassExtension}";

    public string ClassOpenToolTip => $"Open {Owner.ClassExtension} in form view";

    private string _value;
    public string Value
    {
        get => _value;
        set
        {
            if (string.Equals(_value, value, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _value, value);
            IsDirty = true;
        }
    }

    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isDirty, value);
            this.RaisePropertyChanged(nameof(AccessibleHelp));
        }
    }

    public string Error
    {
        get => _error;
        private set
        {
            bool changed = !string.Equals(_error, value, StringComparison.Ordinal);
            this.RaiseAndSetIfChanged(ref _error, value);
            if (changed)
            {
                this.RaisePropertyChanged(nameof(HasError));
                this.RaisePropertyChanged(nameof(AccessibleHelp));
            }
        }
    }

    public bool HasError => _error.Length > 0;

    /// <summary>True when a commit refuses the value, so it is not in the document.</summary>
    internal bool IsRejected => IsDirty && Value.Contains('"') &&
        !string.Equals(Token.Value, Value, StringComparison.Ordinal);

    public string AccessibleHelp => AccessibleText.Help(IsDirty, Error);

    internal void SetError(string error) => Error = error;

    internal void MoveTo(
        FormClassItemViewModel parentClass,
        FaBlockToken block,
        int slot,
        string key,
        string label,
        FieldTemplate? fieldTemplate)
    {
        ParentClass = parentClass;
        Block = block;
        Slot = slot;
        Key = key;
        Title = label;
        Label = label;
        _fieldTemplate = fieldTemplate;
        Error = string.Empty;
        IsDirty = false;
        this.RaisePropertyChanged(nameof(Token));
        this.RaisePropertyChanged(nameof(ParentClass));
        this.RaisePropertyChanged(nameof(Block));
        this.RaisePropertyChanged(nameof(Slot));
        this.RaisePropertyChanged(nameof(SubclassNumber));
        this.RaisePropertyChanged(nameof(Key));
        this.RaisePropertyChanged(nameof(Title));
        this.RaisePropertyChanged(nameof(Label));
    }

    internal bool Commit(FaDocument document, EnumDataService enums)
    {
        if (!IsDirty)
        {
            Error = string.Empty;
            return false;
        }

        if (Value.Contains('"'))
        {
            Error = "Value cannot contain a double quote (\").";
            return false;
        }

        if (string.Equals(Token.Value, Value, StringComparison.Ordinal))
        {
            Error = _fieldTemplate == null
                ? string.Empty
                : MbchValidator.ValidateValue(Key, Value, _fieldTemplate, enums)?.Message ?? string.Empty;
            return false;
        }

        Token.SetValue(Value, Token.IsValueQuoted || (_fieldTemplate?.Quoted ?? true));
        Error = _fieldTemplate == null
            ? string.Empty
            : MbchValidator.ValidateValue(Key, Value, _fieldTemplate, enums)?.Message ?? string.Empty;
        return true;
    }
}
