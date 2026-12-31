using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

/// <summary>
/// One editable row of the power-heuristic editor (M11): weight, optional cap
/// and the level assumed for tokens written without one. Invalid input keeps
/// the last good value — the text box snaps back to the stored number.
/// </summary>
public sealed class PowerComponentRowViewModel : ViewModelBase
{
    private readonly Action _changed;

    public PowerComponentRowViewModel(PowerComponentDefinition definition, PowerComponentSetting setting, Action changed)
    {
        Definition = definition;
        _changed = changed;
        _weight = NumberText(setting.Weight);
        _cap = setting.Cap == null ? string.Empty : NumberText(setting.Cap.Value);
        _defaultLevel = setting.DefaultLevel.ToString(CultureInfo.InvariantCulture);
    }

    public PowerComponentDefinition Definition { get; }

    public string Id => Definition.Id;

    public string Label => Definition.Label;

    /// <summary>Only level-based components (force powers, attributes) use a default level.</summary>
    public bool UsesLevels => Definition.Kind == PowerComponentKind.Levels;

    private string _weight;
    public string Weight
    {
        get => _weight;
        set
        {
            if (TryParseNumber(value, out double parsed))
            {
                _weight = NumberText(parsed);
                this.RaisePropertyChanged();
                _changed();
            }
            else
            {
                // Keep the last good value: re-push it into the text box.
                this.RaisePropertyChanged();
            }
        }
    }

    private string _cap;
    public string Cap
    {
        get => _cap;
        set
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                _cap = string.Empty; // empty cap = uncapped
                this.RaisePropertyChanged();
                _changed();
            }
            else if (TryParseNumber(value, out double parsed))
            {
                _cap = NumberText(parsed);
                this.RaisePropertyChanged();
                _changed();
            }
            else
            {
                this.RaisePropertyChanged();
            }
        }
    }

    private string _defaultLevel;
    public string DefaultLevel
    {
        get => _defaultLevel;
        set
        {
            if (int.TryParse(value?.Trim(), out int parsed) && parsed >= 0)
            {
                _defaultLevel = parsed.ToString(CultureInfo.InvariantCulture);
                this.RaisePropertyChanged();
                _changed();
            }
            else
            {
                this.RaisePropertyChanged();
            }
        }
    }

    public PowerComponentSetting ToSetting() => new()
    {
        Weight = double.Parse(_weight, CultureInfo.InvariantCulture),
        Cap = _cap.Length == 0 ? null : double.Parse(_cap, CultureInfo.InvariantCulture),
        DefaultLevel = int.Parse(_defaultLevel, CultureInfo.InvariantCulture)
    };

    /// <summary>Restores the catalog defaults for this row (Reset to defaults).</summary>
    public void ResetToDefinition()
    {
        _weight = NumberText(Definition.Weight);
        _cap = Definition.Cap == null ? string.Empty : NumberText(Definition.Cap.Value);
        _defaultLevel = Definition.DefaultLevel.ToString(CultureInfo.InvariantCulture);
        this.RaisePropertyChanged(nameof(Weight));
        this.RaisePropertyChanged(nameof(Cap));
        this.RaisePropertyChanged(nameof(DefaultLevel));
    }

    private static bool TryParseNumber(string? text, out double value)
    {
        value = 0;
        return double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
               double.IsFinite(value) && value >= 0;
    }

    private static string NumberText(double value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// Hosts the M11 power-heuristic editor inside the settings dialog: one row per
/// catalog component, a live score preview for the currently selected entry
/// (recomputed on every accepted edit), and "Reset to defaults".
/// </summary>
public sealed class PowerSettingsViewModel : ViewModelBase
{
    private readonly FaDocument? _selectedDocument;
    private readonly FaBlockToken? _targetBlock;
    private readonly Models.Game.AssetIndex? _assets;
    internal WeaponAttack? Attack { get; }
    internal int? Score { get; private set; }
    internal Dictionary<string, double> Contributions { get; } = [];
    internal List<string> Notes { get; } = [];
    private readonly string _format;
    private readonly int _slotsPerArchetype;
    private readonly int _maxArchetypes;

    public PowerSettingsViewModel(PowerProfile profile, FaDocument? selectedDocument,
        FaBlockToken? targetBlock = null, Models.Game.AssetIndex? assets = null, WeaponCatalog? weapons = null)
    {
        _targetBlock = targetBlock ?? selectedDocument?.Tokens.OfType<FaBlockToken>().FirstOrDefault();
        _assets = assets;
        _format = profile.Format;
        if (_format == "wpn" && AssetReferences.WeaponClass(_targetBlock) != null)
            Attack = (weapons ?? WeaponCatalog.Empty).Resolve(_targetBlock!);
        _selectedDocument = selectedDocument;
        _slotsPerArchetype = Math.Max(1, profile.SlotsPerArchetype);
        _maxArchetypes = Math.Max(1, profile.MaxArchetypes);

        Components = new ObservableCollection<PowerComponentRowViewModel>(
            profile.Definitions
                .Select(d => new PowerComponentRowViewModel(d, profile.EffectiveComponent(d), RefreshPreview))
                .ToList());

        ResetToDefaultsCommand = ReactiveCommand.Create(ResetToDefaults);
        RefreshPreview();
    }

    public ObservableCollection<PowerComponentRowViewModel> Components { get; }

    public ReactiveCommand<RxVoid, RxVoid> ResetToDefaultsCommand { get; }

    private string _preview = string.Empty;

    /// <summary>Live estimate for the entry that was selected when the dialog opened.</summary>
    public string Preview
    {
        get => _preview;
        private set => this.RaiseAndSetIfChanged(ref _preview, value);
    }

    public string Breakdown { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = "";

    public void ResetToDefaults()
    {
        foreach (var row in Components)
        {
            row.ResetToDefinition();
        }

        RefreshPreview();
    }

    /// <summary>Snapshots the edited rows into a profile (slots/archetypes stay as loaded).</summary>
    public PowerProfile BuildProfile()
    {
        var profile = new PowerProfile
        {
            Format = _format,
            SlotsPerArchetype = _slotsPerArchetype,
            MaxArchetypes = _maxArchetypes
        };
        profile.Components = Components.ToDictionary(r => r.Id, r => r.ToSetting(), StringComparer.Ordinal);
        return profile;
    }

    private void RefreshPreview()
    {
        if (_selectedDocument == null || _format is "npc" or "veh" && _targetBlock == null)
        {
            Preview = "(no entry selected)";
            return;
        }

        var profile = BuildProfile();
        Contributions.Clear();
        Notes.Clear();
        var parts = new List<string>();
        void Report(string key, double amount, bool missing)
        {
            Contributions[key] = amount;
            parts.Add($"{key} {amount:0.##}" + (missing ? " (omitted)" : ""));
        }
        if (_format == "wpn")
        {
            if (Attack == null)
            {
                Preview = "(no weapon selected)";
                return;
            }
            Score = WeaponPower.Score(Attack, profile, Report);
            Preview = $"Damage/s (est.) {Attack.RateText} · WPN score {Score?.ToString() ?? "–"}";
            Breakdown = $"Main damage {Attack.Damage.Display} / interval (ms) {Attack.FireTime.Display} / " +
                $"ammo per shot {Attack.Energy.Display} / spread {Attack.Spread.Display}" +
                (Score == null ? "" : "\nContributions · " + string.Join(" / ", parts));
            return;
        }
        if (_format is "npc" or "veh" && _targetBlock != null)
        {
            Score = CombatPower.Score(_targetBlock, profile, Report, _assets, Notes.Add);
            parts.AddRange(Notes);
            Preview = $"{_format.ToUpperInvariant()} {_targetBlock.Key} score {Score}";
            Breakdown = string.Join(" / ", parts);
            return;
        }
        if (_format == "scl")
        {
            Score = SiegePower.Score(_selectedDocument, profile, Report);
            Preview = $"SCL score {Score}";
            Breakdown = string.Join(" / ", parts);
            return;
        }
        Score = PowerEstimate.ComputeHeuristicScore(_selectedDocument, profile, Report);
        Breakdown = string.Join(" · ", parts);
        var budget = PowerEstimate.ComputeBudget(_selectedDocument, profile);
        string budgetText = budget.IsCustomBuild
            ? $" · build {budget.PointsSpent}/{budget.PointsTotal} pts" + (budget.PointsRemaining < 0 ? " OVER" : string.Empty)
            : string.Empty;

        Preview = $"score {Score}{budgetText}";
    }
}
