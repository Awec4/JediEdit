using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

public sealed class SkillTableViewModel : ViewModelBase
{
    private bool _showEmpty;
    private readonly FieldViewModel _line;

    private SkillTableViewModel(Dictionary<string, FieldViewModel> fields, FaDocument document, PowerProfile? power)
    {
        _line = fields["c_att_0"];
        _line.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FieldViewModel.IsVisible)) this.RaisePropertyChanged(nameof(IsVisible));
        };
        Rows = Enumerable.Range(0, ClassInfoValues.SkillSlots).Select(i =>
            new SkillRowViewModel(i, fields)).ToList();
        Refresh(document, power);
    }

    internal static SkillTableViewModel? Create(FormSectionViewModel section, FaDocument document, PowerProfile? power)
    {
        var fields = section.Fields.Where(f => f.Key.StartsWith("c_att_", StringComparison.OrdinalIgnoreCase))
            .ToLookup(f => f.Key, StringComparer.OrdinalIgnoreCase);
        if (!Enumerable.Range(0, ClassInfoValues.SkillSlots).All(i =>
            SkillRowViewModel.Keys(i).All(k => fields[k].Count() == 1))) return null;
        return new(fields.ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase), document, power);
    }

    public bool IsVisible => _line.IsVisible;
    public IReadOnlyList<SkillRowViewModel> Rows { get; }
    public string Summary { get; private set; } = "";
    public bool ShowEmpty
    {
        get => _showEmpty;
        set
        {
            this.RaiseAndSetIfChanged(ref _showEmpty, value);
            foreach (var row in Rows) row.UpdateVisibility(value);
        }
    }

    internal void Refresh(FaDocument document, PowerProfile? power)
    {
        var budget = PowerEstimate.ComputeBudget(document, power);
        Summary = $"Points {budget.PointsTotal}   ·   Highest price {budget.PointsSpent}   ·   Slots used {budget.SlotsUsed}";
        this.RaisePropertyChanged(nameof(Summary));
        var scope = document.FindBlock("ClassInfo")?.Children ?? document.Tokens;
        var keys = scope.OfType<FaKeyValueToken>().Select(t => t.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Rows) row.Refresh(keys, ShowEmpty);
    }
}

public sealed class SkillRowViewModel : ViewModelBase
{
    private readonly FieldViewModel _line;
    private readonly FieldViewModel[] _parts;
    private List<string>? _draft;
    public FieldViewModel CombinedField => _line;
    private bool _visible;
    public int Slot { get; }
    private bool _lineOnly;
    public bool Mixed { get; private set; }
    public bool Visible => _visible;
    public string Skill { get => Read(0); set => Write(0, value); }
    public string Title { get => Read(1); set => Write(1, value); }
    public string Costs { get => Read(2); set => Write(2, value); }
    public string Description { get => Read(3); set => Write(3, value); }
    public int Total => Empty ? 0 : PowerEstimate.TotalCost(Costs);
    private bool Empty => Skill.Trim() is "" or "-1" || Skill.Trim().Equals("MB_ATT_INVALID", StringComparison.OrdinalIgnoreCase);
    private bool Packed => _lineOnly || !string.IsNullOrWhiteSpace(_line.Value);
    internal FieldViewModel Editor(string part) => Packed ? _line :
        _parts[part switch { "Title" => 1, "Costs" => 2, "Description" => 3, _ => 0 }];
    internal static string[] Keys(int i) => [$"c_att_{i}", $"c_att_skill_{i}", $"c_att_names_{i}", $"c_att_ranks_{i}", $"c_att_descs_{i}"];

    internal SkillRowViewModel(int slot, Dictionary<string, FieldViewModel> fields)
    {
        Slot = slot;
        var editors = Keys(slot).Select(k => fields[k]).ToArray();
        _line = editors[0];
        _parts = editors[1..];
        foreach (var editor in editors)
            editor.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(FieldViewModel.Value)) return;
                if (editor == _line && _draft != null)
                {
                    _draft = null;
                    _line.SetInputError(null);
                }
                this.RaisePropertyChanged(nameof(Skill));
                this.RaisePropertyChanged(nameof(Title));
                this.RaisePropertyChanged(nameof(Costs));
                this.RaisePropertyChanged(nameof(Description));
                this.RaisePropertyChanged(nameof(Total));
            };
    }

    internal void Refresh(HashSet<string> keys, bool showEmpty)
    {
        bool hasLine = keys.Contains(_line.Key);
        Mixed = hasLine && _parts.Any(f => keys.Contains(f.Key));
        _lineOnly = hasLine && !Mixed;
        this.RaisePropertyChanged(nameof(Mixed));
        UpdateVisibility(showEmpty);
    }

    internal void UpdateVisibility(bool showEmpty)
    {
        this.RaiseAndSetIfChanged(ref _visible, showEmpty || !Empty || Mixed || _draft != null, nameof(Visible));
    }

    private string Read(int index) => Packed
        ? _draft?.ElementAtOrDefault(index) ?? _line.Value.Split('|', 4).ElementAtOrDefault(index) ?? ""
        : _parts[index].Value;

    private void Write(int index, string value)
    {
        if (Read(index) == value) return;
        if (!Packed)
        {
            _parts[index].Value = value;
            return;
        }
        // Keep every other component, including authored spaces and optional suffixes.
        var parts = _draft ?? _line.Value.Split('|', 4).ToList();
        while (parts.Count <= index) parts.Add("");
        parts[index] = value;
        if (parts.Take(3).Any(p => p.Contains('|')))
        {
            _draft = parts;
            _line.SetInputError("Remove | from the skill, title or rank costs. It separates fields on a combined line.");
            return;
        }
        // Correcting an invalid draft back to blank must not add omitted suffixes.
        if (_draft != null)
        {
            int originalCount = _line.Value.Split('|', 4).Length;
            while (parts.Count > originalCount && parts[^1].Length == 0) parts.RemoveAt(parts.Count - 1);
        }
        _draft = null;
        _line.SetInputError(null);
        _line.Value = string.Join('|', parts);
    }
}
