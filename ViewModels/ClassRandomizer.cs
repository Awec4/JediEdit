using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class EntryFormViewModel
{
    public bool ShowRandomizer => _file.Extension == ".mbch";

    internal ClassRandomizer CreateRandomizer() =>
        new(this, _file, _profile, _power ?? new(), _enums, _template.HeaderBlock);
}

public sealed class RandomField : ViewModelBase
{
    internal RandomField(FieldViewModel field, int min, int max, int floor, int ceiling)
    {
        Field = field;
        Minimum = min.ToString(CultureInfo.InvariantCulture);
        Maximum = max.ToString(CultureInfo.InvariantCulture);
        Floor = floor;
        Ceiling = ceiling;
    }

    internal FieldViewModel Field { get; }
    public bool Powers => Field is LevelsFieldViewModel;
    public string Label => Powers ? "Force powers (count)" : Field.Label;
    public string MinimumName => Label + " minimum";
    public string MaximumName => Label + " maximum";
    internal int Floor { get; }
    internal int Ceiling { get; }

    public bool Selected { get; set => this.RaiseAndSetIfChanged(ref field, value); }
    public string Minimum { get; set => this.RaiseAndSetIfChanged(ref field, value); }
    public string Maximum { get; set => this.RaiseAndSetIfChanged(ref field, value); }
}

public sealed class ClassRandomizer : ViewModelBase
{
    private const int Attempts = 100;
    private readonly EntryFormViewModel _form;
    private readonly GameFile _file;
    private readonly int _revision;
    private readonly PowerProfile _power;
    private readonly string? _header;
    private readonly string[] _powers = [];
    private readonly int _maxLevel;
    private readonly Dictionary<FieldViewModel, string> _values = [];
    private int _score;
    private int _cap;

    internal ClassRandomizer(EntryFormViewModel form, GameFile file, GameProfile? profile,
        PowerProfile power, EnumDataService enums, string? header)
    {
        _form = form;
        _file = file;
        _revision = file.Revision;
        _power = power;
        _header = header;
        CurrentScore = PowerEstimate.ComputeHeuristicScore(file.Document, power);
        Cap = CurrentScore.ToString(CultureInfo.InvariantCulture);
        Seed = Random.Shared.Next().ToString(CultureInfo.InvariantCulture);

        var classes = (profile?.Files ?? [file]).Where(f => f.Extension == ".mbch")
            .Select(f => new ClassInfoValues(f.Document)).ToList();
        foreach (var field in form.Sections.SelectMany(s => s.Fields).Where(f => f.CanEdit && f.IsVisible))
        {
            var template = field.FieldTemplate;
            if (field.Key == "forcepowers" && field is LevelsFieldViewModel)
            {
                _powers = enums.GetFieldValues(template).Where(v => !v.IsIncomplete && !template.IsStandalone(v.Value))
                    .Select(v => v.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                _maxLevel = template.MaxLevel ?? 3;
                if (_powers.Length == 0 || _maxLevel < 1) continue;
                var levels = classes.SelectMany(c => c.List(field.Key))
                    .Where(p => _powers.Contains(p.Name, StringComparer.OrdinalIgnoreCase))
                    .Select(p => p.Level.Length == 0 ? template.OmittedLevel ?? 1 :
                        int.TryParse(p.Level, out int level) ? level : 0)
                    .Where(n => n >= 1 && n <= _maxLevel).Distinct().ToArray();
                LevelMin = (levels.Length > 1 ? levels.Min() : 1).ToString(CultureInfo.InvariantCulture);
                LevelMax = (levels.Length > 1 ? levels.Max() : _maxLevel).ToString(CultureInfo.InvariantCulture);
                HasAll = template.IsStandalone("FP_ALL");
                var counts = classes.Select(c => c.List(field.Key).Count()).Where(n => n > 0);
                Add(field, counts, 1, _powers.Length, 1, 3);
            }
            else if (field.Key is ("maxhealth" or "maxarmor" or "forcepool") && field is NumberFieldViewModel)
            {
                int floor = (int)Math.Ceiling(template.Min ?? 0);
                int ceiling = (int)Math.Floor(template.Max ?? int.MaxValue);
                var observed = classes.Select(c => c.Int(field.Key, -1)).Where(n => n >= floor && n <= ceiling);
                if (floor <= ceiling) Add(field, observed, floor, ceiling, field.Key == "maxhealth" ? 50 : 0, 100);
            }
        }

        void Add(FieldViewModel field, IEnumerable<int> observations, int floor, int ceiling, int low, int high)
        {
            var sample = observations.ToArray();
            int min = sample.Length > 0 ? sample.Min() : low;
            int max = sample.Length > 0 ? sample.Max() : high;
            // A single loaded class should still offer a range to roll.
            if (min == max) (min, max) = (Math.Min(low, min), Math.Max(high, max));
            var row = new RandomField(field, Math.Clamp(min, floor, ceiling), Math.Clamp(max, floor, ceiling), floor, ceiling);
            row.PropertyChanged += (_, _) => Clear();
            Fields.Add(row);
        }
    }

    public List<RandomField> Fields { get; } = [];
    public int CurrentScore { get; }
    public bool HasAll { get; }
    public bool HasPowers => Fields.Any(f => f.Powers);
    public string Seed { get; set { this.RaiseAndSetIfChanged(ref field, value); Clear(); } }
    public string Cap { get; set { this.RaiseAndSetIfChanged(ref field, value); Clear(); } }
    public string LevelMin { get; set { field = value; Clear(); } } = "1";
    public string LevelMax { get; set { field = value; Clear(); } } = "";
    public bool AllowAll { get; set { field = value; Clear(); } }
    public string Result { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = "";
    public bool CanApply { get; private set => this.RaiseAndSetIfChanged(ref field, value); }

    private void Clear(string message = "")
    {
        _values.Clear();
        CanApply = false;
        Result = message;
    }

    public void TryAgain()
    {
        Seed = (int.TryParse(Seed, out int seed) && seed < int.MaxValue ? seed + 1 : 0)
            .ToString(CultureInfo.InvariantCulture);
        Preview();
    }

    private bool Ready()
    {
        if (_file.Revision != _revision || _form.HasPendingEdits || _form.HasRejectedValue ||
            Fields.Any(row => !_form.Sections.Any(s => s.Fields.Contains(row.Field))))
        {
            Clear("The class changed or has pending edits. Close and reopen the randomizer after committing them.");
            return false;
        }
        return true;
    }

    public void Preview()
    {
        Clear();
        if (!Ready()) return;
        if (!int.TryParse(Seed, out int seed) || !int.TryParse(Cap, out _cap))
        {
            Result = "Enter whole numbers for the seed and power cap.";
            return;
        }

        var ranges = new List<(RandomField Row, int Min, int Max)>();
        int low = 1, high = 1;
        foreach (var row in Fields.Where(f => f.Selected))
        {
            if (!int.TryParse(row.Minimum, out int min) || !int.TryParse(row.Maximum, out int max) ||
                min < row.Floor || max > row.Ceiling || min > max)
            {
                Result = $"{row.Label} needs an ordered range from {row.Floor} to {row.Ceiling}.";
                return;
            }
            if (row.Powers && (!int.TryParse(LevelMin, out low) || !int.TryParse(LevelMax, out high) ||
                low < 1 || high > _maxLevel || low > high))
            {
                Result = $"Choose levels from 1 to {_maxLevel}, minimum first.";
                return;
            }
            ranges.Add((row, min, max));
        }
        if (ranges.Count == 0)
        {
            Result = "Select at least one field.";
            return;
        }

        var random = new Random(seed);
        int Draw(int min, int max) => (int)random.NextInt64(min, (long)max + 1);
        string RollPowers(int count)
        {
            if (count == 1 && HasAll && AllowAll && random.Next(_powers.Length + 1) == 0) return "FP_ALL";
            var pool = _powers.ToArray();
            random.Shuffle(pool);
            return string.Join('|', pool.Take(count).Select(p => $"{p},{Draw(low, high)}"));
        }

        var copy = _file.ParseCopy(_file.EditedText);
        if (_header != null && copy.FindBlock(_header) == null)
        {
            Result = $"Missing {_header} block.";
            return;
        }
        int best = int.MaxValue;
        for (int attempt = 0; attempt < Attempts; attempt++)
        {
            foreach (var (row, min, max) in ranges)
            {
                int n = Draw(min, max);
                _values[row.Field] = row.Powers ? RollPowers(n) : n.ToString(CultureInfo.InvariantCulture);
            }
            _score = ScoreCopy(copy);
            best = Math.Min(best, _score);
            if (_score > _cap || _values.All(p => p.Key.Value == p.Value)) continue;
            Result = $"Estimated power  {CurrentScore} → {_score}  (cap {_cap})\n" +
                string.Join("\n", _values.Select(pair =>
                    $"{pair.Key.Label}   {(pair.Key.Value.Length == 0 ? "(unset)" : pair.Key.Value)} → {pair.Value}"));
            CanApply = true;
            return;
        }
        Clear(best <= _cap ? "Only the unchanged class fit the cap. Adjust the ranges or raise the cap." :
            $"No estimate met the cap of {_cap} in {Attempts} attempts. Lowest estimate was {best}. Lower the ranges or raise the cap.");
    }

    private int ScoreCopy(FaDocument copy)
    {
        foreach (var (field, value) in _values)
            copy.SetValue(field.IsTopLevel ? null : _header, field.Key, value, quoted: true, lastWins: field.LastValueWins);
        return PowerEstimate.ComputeHeuristicScore(copy, _power);
    }

    public bool Apply()
    {
        using var documentLock = _file.DocumentLock.EnterScope();
        if (!CanApply || !Ready()) return false;
        if (ScoreCopy(_file.ParseCopy(_file.EditedText)) != _score)
        {
            Clear("The power estimate changed. Preview again.");
            return false;
        }
        foreach (var (field, value) in _values) field.Value = value;
        _form.Commit();
        _form.RebuildFromDocument();
        int actual = PowerEstimate.ComputeHeuristicScore(_file.Document, _power);
        if (actual != _score || actual > _cap)
        {
            Clear($"Applied estimate {actual} differs from the preview. Undo the edit and review the class.");
            return false;
        }
        Clear();
        return true;
    }
}
