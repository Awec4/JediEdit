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
public sealed partial class FormClassListViewModel : ViewModelBase, IFormTab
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

    private static FaBlockToken? FindBlock(FaDocument document, string key) =>
        document.Tokens.OfType<FaBlockToken>()
            .FirstOrDefault(b => b.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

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

    private bool IsClassQuoted(int slot) =>
        _classSlotTemplates.TryGetValue(slot, out var field) ? field.Quoted : _classTemplate.Quoted;

    public FormClassItemViewModel? AddClass()
    {
        using var documentLock = _file.DocumentLock.EnterScope();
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
        MarkDocumentChanged("Add class");
        return item;
    }

    public bool RemoveClass(FormClassItemViewModel? classItem)
    {
        using var documentLock = _file.DocumentLock.EnterScope();
        if (classItem == null || classItem.Owner != this || !Classes.Contains(classItem))
        {
            return false;
        }

        var document = _file.Document;
        var classesBlock = classItem.Block;
        classesBlock.RemoveChild(classItem.Token);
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
        MarkDocumentChanged($"Remove class {classItem.Title}");
        return true;
    }

    private void InsertClassInOrder(FormClassItemViewModel item)
    {
        int index = 0;
        while (index < Classes.Count && Classes[index].Slot < item.Slot)
        {
            index++;
        }

        Classes.Insert(index, item);
    }

    private void MarkDocumentChanged(string description)
    {
        _file.LabelNextEdit(description, null);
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
