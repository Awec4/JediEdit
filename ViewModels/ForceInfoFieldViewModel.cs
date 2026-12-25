using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

/// <summary>
/// Interactive .jkb forceinfo editor. OpenJK stores a packed 22-character
/// string ("rank-side-" plus 18 level digits in FP_* enum order); this editor
/// exposes rank, side, and each power level as controls while keeping the
/// authored token byte-exact until the user changes a control.
/// </summary>
public sealed class ForceInfoFieldViewModel : FieldViewModel
{
    public ForceInfoFieldViewModel(FieldTemplate template, string value, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        RankOptions = ForceInfo.Ranks
            .Select(r => new ForceChoiceViewModel(r.Value.ToString(CultureInfo.InvariantCulture), $"{r.Value} - {r.Label}"))
            .ToList();
        SideOptions = ForceInfo.Sides
            .Select(s => new ForceChoiceViewModel(s.Value.ToString(CultureInfo.InvariantCulture), s.Label))
            .ToList();
        LevelOptions = Enumerable.Range(0, 4)
            .Select(level => new ForceChoiceViewModel(
                level.ToString(CultureInfo.InvariantCulture),
                level == 0 ? "0 (none)" : level.ToString(CultureInfo.InvariantCulture)))
            .ToList();

        bool strictValid = ForceInfo.TryParse(value, out var parsed, out string? formatError);
        FormatError = strictValid ? string.Empty : formatError ?? string.Empty;

        _selectedRank = FindChoice(RankOptions, parsed.Rank);
        _selectedSide = FindChoice(SideOptions, parsed.Side);

        Powers = [];
        for (int i = 0; i < ForceInfo.Powers.Count; i++)
        {
            var definition = ForceInfo.Powers[i];
            Powers.Add(new ForcePowerRowViewModel(
                definition,
                FindChoice(LevelOptions, parsed.Levels[i]),
                LevelOptions,
                OnRowChanged));
        }

        RefreshDerived();
        EndInit();
    }

    public ObservableCollection<ForcePowerRowViewModel> Powers { get; }

    public IReadOnlyList<ForceChoiceViewModel> RankOptions { get; }

    public IReadOnlyList<ForceChoiceViewModel> SideOptions { get; }

    public IReadOnlyList<ForceChoiceViewModel> LevelOptions { get; }

    private ForceChoiceViewModel _selectedRank;

    public ForceChoiceViewModel SelectedRank
    {
        get => _selectedRank;
        set
        {
            if (value == null || ReferenceEquals(_selectedRank, value))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _selectedRank, value);
            UpdateValue();
        }
    }

    private ForceChoiceViewModel _selectedSide;

    public ForceChoiceViewModel SelectedSide
    {
        get => _selectedSide;
        set
        {
            if (value == null || ReferenceEquals(_selectedSide, value))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _selectedSide, value);
            UpdateValue();
        }
    }

    public string Description => FieldTemplate.Description ?? string.Empty;

    public bool HasDescription => Description.Length > 0;

    private string _formatError = string.Empty;

    public string FormatError
    {
        get => _formatError;
        private set
        {
            bool wasVisible = HasFormatError;
            this.RaiseAndSetIfChanged(ref _formatError, value);
            if (wasVisible != HasFormatError)
            {
                this.RaisePropertyChanged(nameof(HasFormatError));
            }
        }
    }

    public bool HasFormatError => FormatError.Length > 0;

    private int _usedPoints;

    public int UsedPoints
    {
        get => _usedPoints;
        private set => this.RaiseAndSetIfChanged(ref _usedPoints, value);
    }

    private int _allowedPoints;

    public int AllowedPoints
    {
        get => _allowedPoints;
        private set => this.RaiseAndSetIfChanged(ref _allowedPoints, value);
    }

    public string PointsText => $"Points used: {UsedPoints} / {AllowedPoints}";

    private string _budgetWarning = string.Empty;

    public string BudgetWarning
    {
        get => _budgetWarning;
        private set
        {
            bool wasVisible = HasBudgetWarning;
            this.RaiseAndSetIfChanged(ref _budgetWarning, value);
            if (wasVisible != HasBudgetWarning)
            {
                this.RaisePropertyChanged(nameof(HasBudgetWarning));
            }
        }
    }

    public bool HasBudgetWarning => BudgetWarning.Length > 0;

    private string _mismatchWarning = string.Empty;

    public string MismatchWarning
    {
        get => _mismatchWarning;
        private set
        {
            bool wasVisible = HasMismatchWarning;
            this.RaiseAndSetIfChanged(ref _mismatchWarning, value);
            if (wasVisible != HasMismatchWarning)
            {
                this.RaisePropertyChanged(nameof(HasMismatchWarning));
            }
        }
    }

    public bool HasMismatchWarning => MismatchWarning.Length > 0;

    public string PackedValue => Value;

    public override string EditorKind => "forceInfo";

    private void OnRowChanged()
    {
        UpdateValue();
    }

    private void UpdateValue()
    {
        int rank = int.Parse(SelectedRank.Value, CultureInfo.InvariantCulture);
        int side = int.Parse(SelectedSide.Value, CultureInfo.InvariantCulture);
        Value = ForceInfo.Format(rank, side, Powers.Select(p => p.Level));
        FormatError = string.Empty;
        RefreshDerived();
        this.RaisePropertyChanged(nameof(PackedValue));
    }

    private void RefreshDerived()
    {
        int rank = int.Parse(SelectedRank.Value, CultureInfo.InvariantCulture);
        int side = int.Parse(SelectedSide.Value, CultureInfo.InvariantCulture);
        int[] levels = Powers.Select(p => p.Level).ToArray();

        UsedPoints = ForceInfo.ComputeUsedPoints(levels);
        AllowedPoints = ForceInfo.AllowedPoints(rank);
        this.RaisePropertyChanged(nameof(PointsText));

        BudgetWarning = UsedPoints > AllowedPoints
            ? $"Powers cost {UsedPoints} points but rank {rank} ({ForceInfo.Ranks[rank].Label}) allows {AllowedPoints}; OpenJK trims excess powers when the bot spawns."
            : string.Empty;

        var mismatched = ForceInfo.MismatchedPowers(side, levels);
        if (mismatched.Count > 0)
        {
            string sideLabel = side == ForceInfo.LightSide ? "Light-side" : "Dark-side";
            string opposite = side == ForceInfo.LightSide ? "Dark-side" : "Light-side";
            MismatchWarning = $"{sideLabel} bot ignores {opposite} powers: {string.Join(", ", mismatched)}.";
        }
        else
        {
            MismatchWarning = string.Empty;
        }

        foreach (var power in Powers)
        {
            power.IsMismatched = power.Level > 0 &&
                power.Definition.Alignment != ForceAlignment.Neutral &&
                !ForceInfo.MatchesSide(power.Definition.Alignment, side);
        }
    }

    private static ForceChoiceViewModel FindChoice(IReadOnlyList<ForceChoiceViewModel> options, int value)
    {
        string text = value.ToString(CultureInfo.InvariantCulture);
        return options.FirstOrDefault(o => o.Value == text) ?? options[0];
    }
}

public sealed class ForceChoiceViewModel
{
    public ForceChoiceViewModel(string value, string label)
    {
        Value = value;
        Label = label;
    }

    public string Value { get; }

    public string Label { get; }

    // Screen readers get a dropdown's value from here.
    public override string ToString() => Label;
}

public sealed class ForcePowerRowViewModel : ViewModelBase
{
    private readonly Action _changed;

    public ForcePowerRowViewModel(
        ForcePowerDefinition definition,
        ForceChoiceViewModel selectedLevel,
        IReadOnlyList<ForceChoiceViewModel> levelOptions,
        Action changed)
    {
        Definition = definition;
        LevelOptions = levelOptions;
        _selectedLevel = selectedLevel;
        _changed = changed;
    }

    public ForcePowerDefinition Definition { get; }

    public string Label => Definition.Label;

    public string Alignment => Definition.Alignment switch
    {
        ForceAlignment.Light => "Light",
        ForceAlignment.Dark => "Dark",
        _ => "Neutral",
    };

    public IReadOnlyList<ForceChoiceViewModel> LevelOptions { get; }

    private ForceChoiceViewModel _selectedLevel;

    public ForceChoiceViewModel SelectedLevel
    {
        get => _selectedLevel;
        set
        {
            if (value == null || ReferenceEquals(_selectedLevel, value))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _selectedLevel, value);
            _changed();
        }
    }

    public int Level => int.Parse(SelectedLevel.Value, CultureInfo.InvariantCulture);

    private bool _isMismatched;

    public bool IsMismatched
    {
        get => _isMismatched;
        set => this.RaiseAndSetIfChanged(ref _isMismatched, value);
    }
}
