using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

/// <summary>One named block or one exact anonymous child in authored order. A block that is not in its
/// <c>parent</c> yet is added there with the first value.</summary>
public sealed class FormBlockViewModel : IFormTab
{
    public IEnumerable<FieldViewModel> TabFields => Fields
        .Concat(Groups.SelectMany(group => group.TabFields))
        .Concat(BlockLists.SelectMany(list => list.TabFields));

    private readonly FaBlockToken? _parent;

    public FormBlockViewModel(GameFile file, FaBlockToken block, FieldTemplate template, EnumDataService enums,
        AssetIndex assets, Action changed, int? occurrence = null, bool lastWins = false, FaBlockToken? parent = null, string? title = null)
    {
        _parent = parent;
        Block = block;
        string label = string.IsNullOrWhiteSpace(template.Label) ? (block.IsAnonymous ? template.Field : block.Key) : template.Label;
        Title = title ?? (occurrence.HasValue ? $"{label} {occurrence}" : label);
        Fields = [];
        BlockLists = [];
        string? kind = TemplateBlocks.RepeatedName(block, template);
        bool Applies(FieldTemplate field) => field.AppliesTo == null || field.AppliesTo.Contains(kind ?? "") ||
            block.Children.Any(t => t switch
            {
                FaKeyValueToken pair => field.IsScalar && field.Matches(pair.Key),
                FaListToken list => field.IsScalar && field.Matches(list.Key),
                FaBlockToken child => !field.IsScalar && field.Matches(child.Key),
                _ => false
            });

        foreach (var fieldTemplate in template.Fields.Where(f => f.IsScalar && Applies(f)))
        {
            foreach (var field in FormFieldBinding.CreateFields(block.Children, fieldTemplate, enums, assets, false, () => { }, lastWins))
            {
                Fields.Add(field);
            }
        }

        Groups = template.Type != "repeatedBlocks" ? [] : TemplateBlocks.ChildBlocks(template.Fields).Where(Applies)
            .Select(single => new FormBlockViewModel(file,
                block.Children.OfType<FaBlockToken>().LastOrDefault(b => TemplateBlocks.IsBlockOf(b, single))
                    ?? new FaBlockToken { Key = single.Field },
                single, enums, assets, changed, lastWins: lastWins, parent: block)).ToList();

        foreach (var listTemplate in template.Fields.Where(f => f.Type == "blockList" && !f.HideInForm))
        {
            BlockLists.Add(new FormBlockListViewModel(file, listTemplate, enums, assets, changed, block, lastWins));
        }
    }

    internal bool CreateOnEdit { get; init; }
    public FaBlockToken Block { get; private set; }
    public string Title { get; }
    public ObservableCollection<FieldViewModel> Fields { get; }
    public ObservableCollection<FormBlockListViewModel> BlockLists { get; }

    /// <summary>Single blocks inside this one, such as the size of an effect primitive. A block the
    /// file does not have yet is added with its first value.</summary>
    public IReadOnlyList<FormBlockViewModel> Groups { get; }

    internal IEnumerable<FieldViewModel> AllFields => Fields.Concat(Groups.SelectMany(g => g.AllFields));

    public bool Commit(FaDocument document, EnumDataService enums)
    {
        bool changed = false;
        foreach (var field in Fields)
        {
            changed |= field.Commit(document, Block.Key, enums, Block);
        }

        foreach (var group in Groups)
        {
            changed |= group.Commit(document, enums);
        }

        foreach (var list in BlockLists)
        {
            changed |= list.Commit(document, enums);
        }

        if (CreateOnEdit && changed && Block.Children.Count > 0 && !document.Tokens.Contains(Block))
        {
            var attached = document.AddBlock(Block.Key);
            attached.Children.AddRange(Block.Children);
            Block = attached;
        }

        if (_parent != null && Block.Children.Count > 0 && !_parent.Children.Contains(Block))
        {
            document.AttachBlock(Block, _parent);
        }

        return changed;
    }
}

/// <summary>Instance list for a blockList template (WeaponInfo0..N, ForceInfo0..N).</summary>
public sealed class FormBlockListViewModel : ViewModelBase, IFormTab
{
    public IEnumerable<FieldViewModel> TabFields => Instances.SelectMany(instance =>
        instance.Fields.Concat(instance.BlockLists.SelectMany(list => list.TabFields)));

    private readonly GameFile _file;
    private readonly FieldTemplate _template;
    private readonly EnumDataService _enums;
    private readonly AssetIndex _assets;
    private readonly Action _changed;
    private readonly FaBlockToken? _parent;
    private readonly bool _lastWins;

    public FormBlockListViewModel(GameFile file, FieldTemplate template, EnumDataService enums, AssetIndex assets,
        Action changed, FaBlockToken? parent = null, bool lastWins = false)
    {
        _lastWins = lastWins;
        _file = file;
        _template = template;
        _enums = enums;
        _assets = assets;
        _changed = changed;
        _parent = parent;
        BlockName = template.BlockName ?? template.Field;
        Instances = [];

        AddInstanceCommand = ReactiveCommand.Create(AddInstance);
        RemoveInstanceCommand = ReactiveCommand.Create<FormBlockInstanceViewModel>(RemoveInstance);
        Rebuild();
    }

    public string BlockName { get; }

    public string Title => string.IsNullOrWhiteSpace(_template.Label) ? BlockName : _template.Label;

    /// <summary>False for lists whose blocks are named by another block's values
    /// (.siege teams); adding or removing such blocks would leave dangling names.</summary>
    public bool CanModify => _template.BlockNamesFrom == null;

    public ObservableCollection<FormBlockInstanceViewModel> Instances { get; }

    public ReactiveCommand<RxVoid, RxVoid> AddInstanceCommand { get; }

    public ReactiveCommand<FormBlockInstanceViewModel, RxVoid> RemoveInstanceCommand { get; }

    /// <summary>Raised after a new instance is created (M10: lets the form hook
    /// visibility rules on the instance's fields).</summary>
    public event Action<FormBlockInstanceViewModel>? InstanceAdded;

    public void Rebuild()
    {
        Instances.Clear();
        foreach (var block in TemplateBlocks.Find(_file.Document, _template, _parent))
        {
            Instances.Add(new FormBlockInstanceViewModel(_file, block, _template, _enums, _assets, _changed, _lastWins));
        }
    }

    public void AddInstance()
    {
        using var documentLock = _file.DocumentLock.EnterScope();
        if (!CanModify)
        {
            return;
        }

        string key = BlockName + TemplateBlocks.FirstFreeNumber(Instances.Select(i => i.Block), _template);
        var block = _file.Document.AddBlock(key, _parent);
        var instance = new FormBlockInstanceViewModel(_file, block, _template, _enums, _assets, _changed, _lastWins);
        Instances.Add(instance);
        InstanceAdded?.Invoke(instance);
        _file.LabelNextEdit($"Add {key}", null);
        _file.MarkEdited();
        _changed();
    }

    public void RemoveInstance(FormBlockInstanceViewModel instance)
    {
        using var documentLock = _file.DocumentLock.EnterScope();
        if (!CanModify)
        {
            return;
        }

        string removedKey = instance.Block.Key;
        _file.Document.RemoveBlock(instance.Block, _parent);
        Instances.Remove(instance);
        if (TemplateBlocks.NumberOf(instance.Block, _template) is { } number)
        {
            TemplateBlocks.CloseGap(Instances.Select(i => i.Block), _template, number);
            foreach (var remaining in Instances)
            {
                remaining.RefreshTitle();
            }
        }

        _file.LabelNextEdit($"Remove {removedKey}", null);
        _file.MarkEdited();
        _changed();
    }

    public bool Commit(FaDocument document, EnumDataService enums)
    {
        bool changed = false;
        foreach (var instance in Instances)
        {
            changed |= instance.Commit(document, enums);
        }

        return changed;
    }
}

public sealed class FormBlockInstanceViewModel : ViewModelBase
{
    public FormBlockInstanceViewModel(GameFile file, FaBlockToken block, FieldTemplate template, EnumDataService enums,
        AssetIndex assets, Action changed, bool lastWins = false)
    {
        Block = block;
        Fields = [];
        BlockLists = [];

        foreach (var fieldTemplate in template.Fields.Where(f => f.IsScalar))
        {
            foreach (var field in FormFieldBinding.CreateFields(block.Children, fieldTemplate, enums, assets, false, () => { }, lastWins))
            {
                Fields.Add(field);
            }
        }

        foreach (var listTemplate in template.Fields.Where(f => f.Type == "blockList" && !f.HideInForm))
        {
            BlockLists.Add(new FormBlockListViewModel(file, listTemplate, enums, assets, changed, Block, lastWins));
        }
    }

    public FaBlockToken Block { get; }
    public string Title => Block.Key;

    internal void RefreshTitle() => this.RaisePropertyChanged(nameof(Title));

    public ObservableCollection<FieldViewModel> Fields { get; }
    public ObservableCollection<FormBlockListViewModel> BlockLists { get; }

    public bool Commit(FaDocument document, EnumDataService enums)
    {
        bool changed = false;
        foreach (var field in Fields)
        {
            changed |= field.Commit(document, Block.Key, enums, Block);
        }

        foreach (var list in BlockLists)
        {
            changed |= list.Commit(document, enums);
        }

        return changed;
    }
}
