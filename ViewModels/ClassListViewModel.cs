using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

/// <summary>
/// List editor for a class block and its numbered subclass blocks (.mbtc
/// Classes / SubclassesForClassN). Only entries present in the file are shown;
/// key numbers address fixed template slots so missing slots can be added and
/// subclasses can be dragged between classes.
/// </summary>
public sealed class FormClassListViewModel : ViewModelBase
{
    private static readonly Regex NumberedKeyRegex =
        new(@"^(.*?)(\d+)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly GameFile _file;
    private readonly FieldTemplate _classTemplate;
    private readonly FieldTemplate? _subclassTemplate;
    private readonly Action _changed;
    private readonly Func<string, Task>? _openClass;
    private readonly IReadOnlyList<string> _suggestions;
    private readonly string _blockName;
    private readonly string _classPrefix;
    private readonly Dictionary<int, FieldTemplate> _classSlotTemplates;
    private readonly int _maxClassSlot;
    private readonly string _subclassBlockPrefix;
    private readonly string _subclassPrefix;
    private readonly Dictionary<int, FieldTemplate> _subclassSlotTemplates;
    private readonly int _maxSubclassSlot;

    public FormClassListViewModel(
        GameFile file,
        FieldTemplate template,
        FormatTemplate formatTemplate,
        AssetIndex assets,
        Action changed,
        Func<string, Task>? openClass = null)
    {
        _file = file;
        _classTemplate = template;
        _changed = changed;
        _openClass = openClass;
        _blockName = template.BlockName ?? template.Field;
        _suggestions = assets.GetNames(AssetKind.Class)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();

        _subclassTemplate = template.SubclassesField == null
            ? formatTemplate.Fields.FirstOrDefault(f => f.Type == "blockList" &&
                (f.BlockName ?? f.Field).Contains("Subclass", StringComparison.OrdinalIgnoreCase))
            : formatTemplate.Fields.FirstOrDefault(f =>
                f.Type == "blockList" &&
                (f.Field.Equals(template.SubclassesField, StringComparison.OrdinalIgnoreCase) ||
                 (f.BlockName ?? string.Empty).Equals(template.SubclassesField, StringComparison.OrdinalIgnoreCase)));

        (_classPrefix, _maxClassSlot, _classSlotTemplates) =
            ParseNumberedFields(template.Fields, "class", 6);
        if (_subclassTemplate != null)
        {
            (_subclassPrefix, _maxSubclassSlot, _subclassSlotTemplates) =
                ParseNumberedFields(_subclassTemplate.Fields, "Subclass", 41);
        }
        else
        {
            _subclassPrefix = "Subclass";
            _subclassSlotTemplates = [];
            _maxSubclassSlot = 0;
        }

        _subclassBlockPrefix = _subclassTemplate?.BlockName ?? "SubclassesForClass";
        if (string.IsNullOrWhiteSpace(_subclassBlockPrefix))
        {
            _subclassBlockPrefix = "SubclassesForClass";
        }

        Classes = [];
        AddClassCommand = ReactiveCommand.Create(() => { AddClass(); });
        AddSubclassCommand = ReactiveCommand.Create<FormClassItemViewModel>(item => { AddSubclass(item); });
        RemoveClassCommand = ReactiveCommand.Create<FormClassItemViewModel>(item => { RemoveClass(item); });
        RemoveSubclassCommand = ReactiveCommand.Create<FormSubclassItemViewModel>(item => { RemoveSubclass(item); });

        Build();
    }

    public string Title => string.IsNullOrWhiteSpace(_classTemplate.Label) ? _blockName : _classTemplate.Label;

    public string BlockName => _blockName;

    public string SubclassBlockPrefix => _subclassBlockPrefix;

    public bool SupportsSubclasses => _subclassTemplate != null;

    public string ClassExtension =>
        (_classTemplate.Fields.FirstOrDefault()?.RefKind) switch
        {
            "scl" => ".scl",
            _ => ".mbch"
        };

    public IReadOnlyList<string> Suggestions => _suggestions;

    public ObservableCollection<FormClassItemViewModel> Classes { get; }

    public ObservableCollection<FormClassItemViewModel> ClassItems => Classes;

    public ReactiveCommand<RxVoid, RxVoid> AddClassCommand { get; }

    public ReactiveCommand<FormClassItemViewModel, RxVoid> AddSubclassCommand { get; }

    public ReactiveCommand<FormClassItemViewModel, RxVoid> RemoveClassCommand { get; }

    public ReactiveCommand<FormSubclassItemViewModel, RxVoid> RemoveSubclassCommand { get; }

    public event Action? DocumentChanged;

    public bool CanAddClass => FindFirstMissingClassSlot() != null;

    public bool CanAddSubclass(FormClassItemViewModel? classItem) =>
        classItem != null && FindFirstMissingSubclassSlot(classItem.Slot) != null;

    public Task OpenClassAsync(string? className) =>
        _openClass != null && !string.IsNullOrWhiteSpace(className)
            ? _openClass(className)
            : Task.CompletedTask;

    private static (string Prefix, int MaxSlot, Dictionary<int, FieldTemplate> Slots) ParseNumberedFields(
        IEnumerable<FieldTemplate> fields, string fallbackPrefix, int fallbackMaxSlot)
    {
        var slots = new Dictionary<int, FieldTemplate>();
        string prefix = fallbackPrefix;
        int maxSlot = 0;
        foreach (var field in fields)
        {
            var match = NumberedKeyRegex.Match(field.Field);
            if (!match.Success || !int.TryParse(match.Groups[2].Value, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out int slot))
            {
                continue;
            }

            if (!string.IsNullOrEmpty(match.Groups[1].Value))
            {
                prefix = match.Groups[1].Value;
            }

            if (!slots.ContainsKey(slot))
            {
                slots[slot] = field;
            }

            maxSlot = Math.Max(maxSlot, slot);
        }

        return (prefix, maxSlot > 0 ? maxSlot : fallbackMaxSlot, slots);
    }

    private static bool TryParseNumberedKey(string key, string prefix, out int slot)
    {
        slot = 0;
        if (!key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string remainder = key[prefix.Length..];
        return remainder.Length > 0 &&
               int.TryParse(remainder, NumberStyles.None, CultureInfo.InvariantCulture, out slot) &&
               slot > 0;
    }

    private static string DisplayPrefix(string prefix) =>
        string.IsNullOrEmpty(prefix) ? "Class" : char.ToUpperInvariant(prefix[0]) + prefix[1..];

    private void Build()
    {
        Classes.Clear();
        var document = _file.Document;
        var classesBlock = FindBlock(document, _blockName);
        if (classesBlock == null)
        {
            this.RaisePropertyChanged(nameof(CanAddClass));
            return;
        }

        var existing = new List<(int Slot, FaKeyValueToken Token)>();
        foreach (var token in classesBlock.Children.OfType<FaKeyValueToken>())
        {
            if (TryParseNumberedKey(token.Key, _classPrefix, out int slot) &&
                existing.All(x => x.Slot != slot))
            {
                existing.Add((slot, token));
            }
        }

        foreach (var (slot, token) in existing.OrderBy(x => x.Slot))
        {
            var item = CreateClassItem(classesBlock, token, slot);
            Classes.Add(item);
        }

        foreach (var item in Classes)
        {
            AttachSubclasses(document, item);
        }

        this.RaisePropertyChanged(nameof(CanAddClass));
    }

    private FormClassItemViewModel CreateClassItem(FaBlockToken block, FaKeyValueToken token, int slot)
    {
        _classSlotTemplates.TryGetValue(slot, out var fieldTemplate);
        string label = !string.IsNullOrWhiteSpace(fieldTemplate?.Label)
            ? fieldTemplate!.Label
            : $"{DisplayPrefix(_classPrefix)} {slot.ToString(CultureInfo.InvariantCulture)}";
        return new FormClassItemViewModel(this, block, token, slot, label, fieldTemplate);
    }

    private void AttachSubclasses(FaDocument document, FormClassItemViewModel classItem)
    {
        var block = FindSubclassBlock(document, classItem.Slot);
        if (block == null)
        {
            return;
        }

        var existing = new List<(int Slot, FaKeyValueToken Token)>();
        foreach (var token in block.Children.OfType<FaKeyValueToken>())
        {
            if (TryParseNumberedKey(token.Key, _subclassPrefix, out int slot) &&
                existing.All(x => x.Slot != slot))
            {
                existing.Add((slot, token));
            }
        }

        foreach (var (slot, token) in existing.OrderBy(x => x.Slot))
        {
            classItem.Subclasses.Add(CreateSubclassItem(classItem, block, token, slot));
        }

        classItem.NotifySubclassCountChanged();
    }

    private FormSubclassItemViewModel CreateSubclassItem(
        FormClassItemViewModel classItem, FaBlockToken block, FaKeyValueToken token, int slot)
    {
        var (label, fieldTemplate) = GetSubclassSlotInfo(slot);
        return new FormSubclassItemViewModel(this, classItem, block, token, slot, label, fieldTemplate);
    }

    internal (string Label, FieldTemplate? Template) GetSubclassSlotInfo(int slot)
    {
        _subclassSlotTemplates.TryGetValue(slot, out var fieldTemplate);
        string label = !string.IsNullOrWhiteSpace(fieldTemplate?.Label)
            ? fieldTemplate!.Label
            : $"{DisplayPrefix(_subclassPrefix)} {slot.ToString(CultureInfo.InvariantCulture)}";
        return (label, fieldTemplate);
    }

    private static FaBlockToken? FindBlock(FaDocument document, string key) =>
        document.Tokens.OfType<FaBlockToken>()
            .FirstOrDefault(b => b.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    private FaBlockToken? FindSubclassBlock(FaDocument document, int classSlot)
    {
        foreach (var block in document.Tokens.OfType<FaBlockToken>())
        {
            if (block.Key.StartsWith(_subclassBlockPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string remainder = block.Key[_subclassBlockPrefix.Length..];
                if (int.TryParse(remainder, NumberStyles.None, CultureInfo.InvariantCulture, out int suffix) &&
                    suffix == classSlot)
                {
                    return block;
                }
            }
        }

        return null;
    }

    private int? FindFirstMissingClassSlot()
    {
        var used = Classes.Select(c => c.Slot).ToHashSet();
        for (int slot = 1; slot <= _maxClassSlot; slot++)
        {
            if (!used.Contains(slot))
            {
                return slot;
            }
        }

        return null;
    }

    private int? FindFirstMissingSubclassSlot(int classSlot)
    {
        if (!SupportsSubclasses || classSlot > _maxClassSlot)
        {
            return null;
        }

        var block = FindSubclassBlock(_file.Document, classSlot);
        var used = new HashSet<int>();
        if (block != null)
        {
            foreach (var token in block.Children.OfType<FaKeyValueToken>())
            {
                if (TryParseNumberedKey(token.Key, _subclassPrefix, out int slot))
                {
                    used.Add(slot);
                }
            }
        }

        for (int slot = 1; slot <= _maxSubclassSlot; slot++)
        {
            if (!used.Contains(slot))
            {
                return slot;
            }
        }

        return null;
    }

    private string ClassKeyForSlot(int slot)
    {
        if (_classSlotTemplates.TryGetValue(slot, out var field) &&
            TryParseNumberedKey(field.Field, _classPrefix, out int fieldSlot) &&
            fieldSlot == slot)
        {
            return field.Field;
        }

        return _classPrefix + slot.ToString(CultureInfo.InvariantCulture);
    }

    private string SubclassKeyForSlot(int slot, string? preservePrefixFrom)
    {
        if (!string.IsNullOrEmpty(preservePrefixFrom))
        {
            var match = NumberedKeyRegex.Match(preservePrefixFrom);
            if (match.Success && !string.IsNullOrEmpty(match.Groups[1].Value))
            {
                return match.Groups[1].Value + slot.ToString(CultureInfo.InvariantCulture);
            }
        }

        if (_subclassSlotTemplates.TryGetValue(slot, out var field) &&
            TryParseNumberedKey(field.Field, _subclassPrefix, out int fieldSlot) &&
            fieldSlot == slot)
        {
            return field.Field;
        }

        return _subclassPrefix + slot.ToString(CultureInfo.InvariantCulture);
    }

    private bool IsClassQuoted(int slot) =>
        _classSlotTemplates.TryGetValue(slot, out var field) ? field.Quoted : _classTemplate.Quoted;

    private bool IsSubclassQuoted(int slot) =>
        _subclassSlotTemplates.TryGetValue(slot, out var field)
            ? field.Quoted
            : _subclassTemplate?.Quoted ?? true;

    public FormClassItemViewModel? AddClass()
    {
        int? slot = FindFirstMissingClassSlot();
        if (slot == null)
        {
            return null;
        }

        var document = _file.Document;
        var block = FindBlock(document, _blockName);
        if (block == null)
        {
            block = document.AddBlock(_blockName);
            StyleBlockLikeSibling(document, block, _blockName);
        }

        string key = ClassKeyForSlot(slot.Value);
        document.SetValue(block.Key, key, string.Empty, IsClassQuoted(slot.Value), block);
        var token = block.Children.OfType<FaKeyValueToken>()
            .LastOrDefault(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (token == null)
        {
            return null;
        }

        var item = CreateClassItem(block, token, slot.Value);
        InsertClassInOrder(item);
        MarkDocumentChanged();
        return item;
    }

    public FormSubclassItemViewModel? AddSubclass(FormClassItemViewModel? classItem)
    {
        if (classItem == null || !Classes.Contains(classItem))
        {
            return null;
        }

        int? slot = FindFirstMissingSubclassSlot(classItem.Slot);
        if (slot == null)
        {
            return null;
        }

        var document = _file.Document;
        var block = FindSubclassBlock(document, classItem.Slot) ??
                    CreateSubclassBlock(document, classItem.Slot);
        string key = SubclassKeyForSlot(slot.Value, preservePrefixFrom: null);
        document.SetValue(block.Key, key, string.Empty, IsSubclassQuoted(slot.Value), block);
        var token = block.Children.OfType<FaKeyValueToken>()
            .LastOrDefault(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (token == null)
        {
            return null;
        }

        var item = CreateSubclassItem(classItem, block, token, slot.Value);
        classItem.InsertSubclassInOrder(item);
        classItem.NotifySubclassCountChanged();
        MarkDocumentChanged();
        return item;
    }

    public bool MoveSubclass(FormSubclassItemViewModel? subclass, FormClassItemViewModel? targetClass)
    {
        if (subclass == null || targetClass == null || subclass.Owner != this)
        {
            return false;
        }

        if (!Classes.Contains(targetClass))
        {
            return false;
        }

        var sourceClass = subclass.ParentClass;
        if (ReferenceEquals(sourceClass, targetClass) || !sourceClass.Subclasses.Contains(subclass))
        {
            return false;
        }

        int? newSlot = FindFirstMissingSubclassSlot(targetClass.Slot);
        if (newSlot == null)
        {
            return false;
        }

        var document = _file.Document;
        var sourceBlock = subclass.Block;
        var token = subclass.Token;
        string value = subclass.Value;
        bool valueEdited = !string.Equals(token.Value, value, StringComparison.Ordinal);
        if (valueEdited && value.Contains('"'))
        {
            subclass.SetError("Value cannot contain a double quote (\").");
            return false;
        }

        sourceBlock.Children.Remove(token);
        CleanupSubclassBlock(document, sourceBlock);

        var targetBlock = FindSubclassBlock(document, targetClass.Slot) ??
                          CreateSubclassBlock(document, targetClass.Slot);
        token.Key = SubclassKeyForSlot(newSlot.Value, preservePrefixFrom: token.Key);
        if (valueEdited)
        {
            token.SetValue(value, token.IsValueQuoted || IsSubclassQuoted(newSlot.Value));
        }

        document.AppendTo(targetBlock, token);

        sourceClass.Subclasses.Remove(subclass);
        sourceClass.NotifySubclassCountChanged();
        var (label, fieldTemplate) = GetSubclassSlotInfo(newSlot.Value);
        subclass.MoveTo(targetClass, targetBlock, newSlot.Value, token.Key, label, fieldTemplate);
        targetClass.InsertSubclassInOrder(subclass);
        targetClass.NotifySubclassCountChanged();
        MarkDocumentChanged();
        return true;
    }

    public bool RemoveSubclass(FormSubclassItemViewModel? subclass)
    {
        if (subclass == null || subclass.Owner != this ||
            !subclass.ParentClass.Subclasses.Contains(subclass))
        {
            return false;
        }

        var document = _file.Document;
        var block = subclass.Block;
        block.Children.Remove(subclass.Token);
        CleanupSubclassBlock(document, block);
        subclass.ParentClass.Subclasses.Remove(subclass);
        subclass.ParentClass.NotifySubclassCountChanged();
        MarkDocumentChanged();
        return true;
    }

    public bool RemoveClass(FormClassItemViewModel? classItem)
    {
        if (classItem == null || classItem.Owner != this || !Classes.Contains(classItem))
        {
            return false;
        }

        var document = _file.Document;
        var classesBlock = classItem.Block;
        classesBlock.Children.Remove(classItem.Token);
        foreach (var block in document.Tokens.OfType<FaBlockToken>().Where(b =>
                     b.Key.StartsWith(_subclassBlockPrefix, StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(b.Key[_subclassBlockPrefix.Length..], NumberStyles.None,
                         CultureInfo.InvariantCulture, out int suffix) && suffix == classItem.Slot).ToList())
        {
            document.RemoveBlock(block);
        }

        if (!HasMeaningfulContent(classesBlock))
        {
            document.RemoveBlock(classesBlock);
        }

        Classes.Remove(classItem);
        MarkDocumentChanged();
        return true;
    }

    private FaBlockToken CreateSubclassBlock(FaDocument document, int classSlot)
    {
        string key = _subclassBlockPrefix + classSlot.ToString(CultureInfo.InvariantCulture);
        var block = document.AddBlock(key);
        StyleBlockLikeSibling(document, block, _subclassBlockPrefix);
        return block;
    }

    private static void StyleBlockLikeSibling(FaDocument document, FaBlockToken block, string prefix)
    {
        var sibling = document.Tokens.OfType<FaBlockToken>()
            .LastOrDefault(b => !ReferenceEquals(b, block) &&
                                b.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        if (sibling == null)
        {
            return;
        }

        block.LeadingWhitespace = sibling.LeadingWhitespace;
        block.KeySeparator = sibling.KeySeparator;
        block.HeaderTrailingWhitespace = sibling.HeaderTrailingWhitespace;
        block.HeaderLineEnding = sibling.HeaderLineEnding;
        block.OpenGapRaw = sibling.OpenGapRaw;
        block.BraceLeadingWhitespace = sibling.BraceLeadingWhitespace;
        block.BraceSeparator = sibling.BraceSeparator;
        block.BraceOnSameLine = sibling.BraceOnSameLine;
        block.BraceTrailing = sibling.BraceTrailing;
        block.BraceLineEnding = sibling.BraceLineEnding;
        block.CloseLeadingWhitespace = sibling.CloseLeadingWhitespace;
        block.CloseTrailing = sibling.CloseTrailing;
        block.CloseLineEnding = sibling.CloseLineEnding;
        block.IsClosed = sibling.IsClosed;
    }

    private static void CleanupSubclassBlock(FaDocument document, FaBlockToken block)
    {
        if (!HasMeaningfulContent(block))
        {
            document.RemoveBlock(block);
        }
    }

    private static bool HasMeaningfulContent(FaBlockToken block) =>
        block.Children.Any(t => t switch
        {
            FaBlankToken blank => !string.IsNullOrWhiteSpace(blank.Text),
            FaUnknownToken unknown => !string.IsNullOrWhiteSpace(unknown.Raw),
            _ => true
        });

    private void InsertClassInOrder(FormClassItemViewModel item)
    {
        int index = 0;
        while (index < Classes.Count && Classes[index].Slot < item.Slot)
        {
            index++;
        }

        Classes.Insert(index, item);
    }

    private void MarkDocumentChanged()
    {
        _file.MarkEdited();
        _changed();
        this.RaisePropertyChanged(nameof(CanAddClass));
        DocumentChanged?.Invoke();
    }

    public bool Commit(FaDocument document, EnumDataService enums)
    {
        bool changed = false;
        foreach (var classItem in Classes)
        {
            changed |= classItem.Commit(document, enums);
            foreach (var subclass in classItem.Subclasses)
            {
                changed |= subclass.Commit(document, enums);
            }
        }

        if (changed)
        {
            DocumentChanged?.Invoke();
        }

        return changed;
    }
}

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
