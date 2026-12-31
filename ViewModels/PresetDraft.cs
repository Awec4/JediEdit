using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

public sealed class PresetChoice : ViewModelBase
{
    private bool _selected;
    public FieldViewModel Editor { get; }
    public string Label => Editor.AccessibleName;
    public PresetValue Pair => new(Editor.FieldTemplate.Field, Editor.Value);
    public bool Selected
    {
        get => _selected;
        set => this.RaiseAndSetIfChanged(ref _selected, value);
    }

    internal PresetChoice(FieldViewModel editor)
    {
        Editor = editor;
        Editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Editor.Value)) Selected = true;
        };
    }
}

public sealed class PresetScope : ViewModelBase
{
    public string Name { get; }
    public int Occurrence { get; }
    public IReadOnlyList<PresetChoice> Choices { get; }
    public int Count => Choices.Count(c => c.Selected);
    public string Title => Name + (Occurrence > 1 ? $" (#{Occurrence})" : "") + (Count > 0 ? $"  ·  {Count}" : "");

    internal PresetScope(string name, int occurrence, IReadOnlyList<PresetChoice> choices)
    {
        Name = name;
        Occurrence = occurrence;
        Choices = choices;
        foreach (var choice in choices)
            choice.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(PresetChoice.Selected)) return;
                this.RaisePropertyChanged(nameof(Count));
                this.RaisePropertyChanged(nameof(Title));
            };
    }

    internal void SetAllSelected(bool selected)
    {
        foreach (var choice in Choices) choice.Selected = selected;
    }

    internal PresetGroup Capture() => new(Name, Occurrence, Choices.Where(c => c.Selected).Select(c => c.Pair).ToList());
}

/// <summary>Owns fresh field editors. No change callback can reach the entry being used as a starting point.</summary>
public sealed class PresetDraft : ViewModelBase
{
    private readonly FormatTemplate _template;
    private readonly AssetIndex _assets;
    private readonly EnumDataService _enums;
    private readonly string _game;
    public ObservableCollection<PresetScope> Scopes { get; } = [];
    public PresetScope? InitialScope { get; }
    public string Summary
    {
        get
        {
            int fields = Scopes.Sum(s => s.Count);
            int sections = Scopes.Count(s => s.Count > 0);
            return $"{fields} {(fields == 1 ? "field" : "fields")} selected in {sections} {(sections == 1 ? "section" : "sections")}";
        }
    }
    public bool HasOverrides => Scopes.Any(s => s.Occurrence > 0);

    internal static bool Supports(FieldTemplate field) =>
        field is { IsScalar: true, PerOccurrence: false, Type: not ("list" or "directive" or "presence") };

    internal PresetDraft(MainViewModel main, FormatTemplate template, EntryFormViewModel? source = null)
    {
        _template = template;
        var game = main.GridProfile?.Kind ?? Enum.GetValues<GameKind>().FirstOrDefault(g => template.Games.Contains(g.TemplateId()));
        _game = game.TemplateId();
        _assets = main.GridProfile?.Assets ?? new AssetIndex();
        _enums = main.Templates.Enums.ForGame(game);
        var targets = source?.PresetTargets().ToList() ?? [];
        foreach (var section in template.Sections)
        {
            var target = targets.FirstOrDefault(t => t.Occurrence == 0 && t.Name == section.Title);
            var fields = section.Fields.Select(key => template.ScalarFieldsByName.GetValueOrDefault(key)).OfType<FieldTemplate>();
            var scope = Add(section.Title, 0, fields, target);
            if (target != null && target.Tab == source?.SelectedTab) InitialScope = scope;
        }

        foreach (var block in template.Fields.Where(f => f.BlockName is "WeaponInfo" or "ForceInfo"))
        {
            var instances = targets.Where(t => t.Tab is FormBlockListViewModel list && list.BlockName == block.BlockName).ToList();
            if (instances.Count == 0)
            {
                var scope = AddBlock(block.BlockName!);
                if (source?.SelectedTab is FormBlockListViewModel list && list.BlockName == block.BlockName)
                    InitialScope = scope;
            }
            foreach (var target in instances)
            {
                var scope = Add(target.Name, target.Occurrence, block.Fields, target);
                if (target.Tab == source?.SelectedTab) InitialScope ??= scope;
            }
        }
        InitialScope ??= Scopes.FirstOrDefault();
    }

    internal PresetScope? AddBlock(string prefix)
    {
        var block = _template.Fields.First(f => f.BlockName == prefix);
        int number = block.StartIndex;
        while (Scopes.Any(s => s.Name.Equals(prefix + number, StringComparison.OrdinalIgnoreCase))) number++;
        return Add(prefix + number, 1, block.Fields, null);
    }

    private PresetScope? Add(string name, int occurrence, IEnumerable<FieldTemplate> fields, PresetTarget? target)
    {
        var choices = new List<PresetChoice>();
        foreach (var field in fields.Where(f => Supports(f) && f.IsForGame(_game)))
        {
            var original = target?.Fields.FirstOrDefault(f => f.FieldTemplate.Field == field.Field);
            string value = original is { IsVisible: true, IsRejected: false } ? original.Value : field.Default ?? "";
            choices.Add(new(FieldViewModelFactory.Create(field, value, _enums, _assets, false, () => { })));
        }
        if (choices.Count == 0) return null;
        var scope = new PresetScope(name, occurrence, choices);
        scope.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PresetScope.Count)) this.RaisePropertyChanged(nameof(Summary));
        };
        Scopes.Add(scope);
        return scope;
    }

    internal FormPreset Capture(string name, string category = "") =>
        new(name, _template.Format, Scopes.Where(s => s.Count > 0).Select(s => s.Capture()).ToList(), category);
}
