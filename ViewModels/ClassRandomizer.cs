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
    public bool ShowRandomizer => _file.Extension is ".mbch" or ".scl" or ".jkb" || _file.Extension is ".npc" or ".veh" or ".wpn" && TargetBlock != null;

    internal EntryFormViewModel CopyForGeneration(GameFile copy) =>
        new(copy, _template, _enums, _assets, () => { }, _mapLinks, _profile,
            blockPath: BlockPath, blockIndex: TopLevelBlockIndex(_file.Document, TargetBlock),
            power: _power, weapons: _weapons);

    internal ClassRandomizer CreateRandomizer() =>
        new(this, _file, _profile, _power ?? PowerProfile.ForFormat(_file.Extension[1..]), _enums, _template.HeaderBlock);
}

public sealed class RandomField : ViewModelBase
{
    internal RandomField(FieldViewModel field, int min, int max, int floor, int ceiling)
    {
        Field = field;
        DefaultMinimum = Minimum = min.ToString(CultureInfo.InvariantCulture);
        DefaultMaximum = Maximum = max.ToString(CultureInfo.InvariantCulture);
        Floor = floor;
        Ceiling = ceiling;
    }

    internal FieldViewModel Field { get; }
    internal string Key => Field.FieldTemplate.Field;
    public string Id => Block == null ? Key : (Block.HeaderValue.Length > 0 ? Block.HeaderValue.ToLowerInvariant() : Block.Key) + "." + Key;
    internal string[] Choices { get; init; } = [];
    internal FaBlockToken? Block { get; init; }
    public bool Powers => Key == "forcepowers";
    internal AssetKind? Equipment => Key switch
    {
        "saber" or "saber2" => AssetKind.Saber,
        "weapon" => AssetKind.Weapon,
        _ => null
    };
    public bool Numeric => Equipment == null;
    public string Label => Key == "forceinfo" ? "Force rank" :
        (Block == null ? "" : (Block.HeaderValue.Length > 0 ? Block.HeaderValue : Block.Key) + " · ") + Field.Label + (Numeric && Choices.Length > 0 || Powers ? " (count)" : "");
    public string Step { get; set => this.RaiseAndSetIfChanged(ref field, value); } = "1";
    public override string ToString() => Label;
    public string MinimumName => Label + " minimum";
    public string MaximumName => Label + " maximum";
    internal string DefaultMinimum { get; }
    internal string DefaultMaximum { get; }
    internal int Floor { get; }
    internal int Ceiling { get; }

    public bool Selected { get; set => this.RaiseAndSetIfChanged(ref field, value); }
    public string Minimum { get; set => this.RaiseAndSetIfChanged(ref field, value); }
    public string Maximum { get; set => this.RaiseAndSetIfChanged(ref field, value); }
}

public sealed partial class ClassRandomizer : ViewModelBase
{
    private readonly EntryGeneration _session;
    private readonly EntryFormViewModel _form;
    private readonly GameFile _file;
    private readonly PowerProfile _power;
    private readonly string? _header;
    private readonly GameProfile? _profile;
    private readonly EnumDataService _enums;
    private readonly string[] _powers = [];
    private readonly int _maxLevel;
    private Dictionary<FieldViewModel, string> Values => _session.Values;
    private int? _score;
    private int _cap;

    internal ClassRandomizer(EntryFormViewModel form, GameFile file, GameProfile? profile,
        PowerProfile power, EnumDataService enums, string? header)
    {
        _form = form;
        _file = file;
        _session = new(form, file, header, AllFields);
        _power = power;
        _header = header;
        _profile = profile;
        _enums = enums;
        CurrentScore = Estimate(file.Document);
        Cap = !IsMbch ? "" : CurrentScore?.ToString(CultureInfo.InvariantCulture) ?? "";
        Seed = Random.Shared.Next().ToString(CultureInfo.InvariantCulture);

        var classes = (profile?.Files ?? [file]).Where(f => IsMbch && f.Extension == ".mbch")
            .Select(f => new ClassInfoValues(f.Document)).ToList();
        foreach (var field in form.Sections.SelectMany(s => s.Fields).Where(f => f.CanEdit && f.IsVisible))
        {
            var template = field.FieldTemplate;
            if (file.Extension is ".mbch" or ".scl" && field.Key == "forcepowers" && field is LevelsFieldViewModel)
            {
                _powers = enums.GetFieldValues(template).Where(v => !v.IsIncomplete && !template.IsStandalone(v.Value) && (IsMbch || v.Value is not ("FP_JUMP" or "0")))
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
                Add(field, counts, IsMbch ? 1 : 0, _powers.Length, 1, 3);
            }
            else if (file.Extension is ".mbch" or ".scl" && field.Key is ("maxhealth" or "maxarmor" or "forcepool") && field is NumberFieldViewModel)
            {
                int floor = (int)Math.Ceiling(template.Min ?? 0);
                int ceiling = (int)Math.Floor(template.Max ?? int.MaxValue);
                var observed = classes.Select(c => c.Int(field.Key, -1)).Where(n => n >= floor && n <= ceiling);
                if (floor <= ceiling) Add(field, observed, floor, ceiling, field.Key == "maxhealth" ? 50 : 0, 100);
            }
        }

        AddFormatFields();
        foreach (var row in AllFields) row.PropertyChanged += (_, _) => Clear();

        void Add(FieldViewModel field, IEnumerable<int> observations, int floor, int ceiling, int low, int high)
        {
            var sample = observations.ToArray();
            int min = sample.Length > 0 ? sample.Min() : low;
            int max = sample.Length > 0 ? sample.Max() : high;
            // A single loaded class should still offer a range to roll.
            if (min == max) (min, max) = (Math.Min(low, min), Math.Max(high, max));
            var row = new RandomField(field, Math.Clamp(min, floor, ceiling), Math.Clamp(max, floor, ceiling), floor, ceiling);
            Fields.Add(row);
        }
    }

    public List<RandomField> Fields { get; } = [];
    private List<RandomField> ExtraFields { get; } = [];
    public IEnumerable<RandomField> AllFields => Fields.Concat(ExtraFields);
    public string Format => _file.Extension.TrimStart('.');
    public bool IsMbch => Format == "mbch";
    public bool IsSiege => Format == "scl";
    public bool IsWeapon => Format == "wpn";
    public bool HasScore => IsMbch || IsSiege || IsWeapon || Format is "npc" or "veh";
    public string ScoreLabel => $"Current {Format.ToUpperInvariant()} power   {CurrentScore?.ToString() ?? "–"}";
    public string CapLabel => !IsMbch ? "Power cap (optional)" : "Power cap";
    public bool IsBot => _file.Extension == ".jkb";
    public string Side { get; set { this.RaiseAndSetIfChanged(ref field, value); Clear(); } } = "1";
    private GenerationPreset? _duelist;
    public GenerationPreset? Preset
    {
        get;
        set
        {
            field = value;
            this.RaisePropertyChanged(nameof(UseDuelist));
            this.RaisePropertyChanged(nameof(PresetLabel));
            Clear();
        }
    }
    public string PresetLabel => Preset?.Name ?? "Uniform sampling";
    public bool UseDuelist
    {
        get => Preset != null && ReferenceEquals(Preset, _duelist);
        set => Preset = value ? _duelist ??= GenerationPreset.Duelist(
            AllFields.FirstOrDefault(r => r.Key == "attributes")?.Choices ?? []) : null;
    }
    public int? CurrentScore { get; }
    public bool HasAll { get; }
    public bool HasPowers => Fields.Any(f => f.Powers);
    public string Seed { get; set { this.RaiseAndSetIfChanged(ref field, value); Clear(); } }
    public string Cap { get; set { this.RaiseAndSetIfChanged(ref field, value); Clear(); } }
    public string LevelMin { get; set { this.RaiseAndSetIfChanged(ref field, value); Clear(); } } = "1";
    public string LevelMax { get; set { this.RaiseAndSetIfChanged(ref field, value); Clear(); } } = "";
    public bool AllowAll { get; set { this.RaiseAndSetIfChanged(ref field, value); Clear(); } }
    public string Result { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = "";
    public bool CanApply { get; private set => this.RaiseAndSetIfChanged(ref field, value); }

    private void Clear(string message = "")
    {
        Values.Clear();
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
        if (HasScore && _form.ActivePower != null && _form.ActivePower != _power ||
            !_session.IsCurrent())
        {
            Clear("The entry changed or has pending edits. Close and reopen the randomizer after committing them.");
            return false;
        }
        return true;
    }

    private Func<Random, string?> Compile(RandomField row)
    {
        if (!row.Numeric)
        {
            if (row.Choices.Length == 0)
                throw new ArgumentException(row.Equipment == AssetKind.Saber
                    ? "No compatible sabers in this profile." : "No compatible weapons in this profile.");
            return random => row.Choices[random.Next(row.Choices.Length)];
        }

        static decimal Parse(string value) => decimal.Parse(value, NumberStyles.AllowDecimalPoint |
            NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        decimal min = Parse(row.Minimum), max = Parse(row.Maximum);
        if (min < row.Floor || max > row.Ceiling || min > max)
            throw new ArgumentException($"{row.Label} needs an ordered range from {row.Floor} to {row.Ceiling}.");

        var rule = Preset?.Rules.GetValueOrDefault(row.Id) ?? new SamplingRule(Parse(row.Step));
        rule = rule with { Step = Parse(row.Step) };
        if ((row.Field.FieldTemplate.Type != "float" || row.Key == "runSpeed") &&
            (rule.Step % 1 != 0 || min % 1 != 0 || max % 1 != 0))
            throw new ArgumentException($"{row.Label} requires whole numbers.");
        var draw = GenerationSampler.Numbers(rule, min, max);
        var choices = row.Powers ? _powers : row.Choices;
        var pick = rule.Choices == null ? null : GenerationSampler.Abilities(rule.Choices, choices, (int)min, (int)max);
        int low = 1, high = row.Field.FieldTemplate.MaxLevel ?? 1;
        if (row.Powers && (!int.TryParse(LevelMin, out low) || !int.TryParse(LevelMax, out high) ||
            low < (IsMbch ? 1 : 0) || high > _maxLevel || low > high))
            throw new ArgumentException($"Choose levels from {(IsMbch ? 1 : 0)} to {_maxLevel}, minimum first.");
        int side = 0;
        if (row.Key == "forceinfo" && (!int.TryParse(Side, out side) || !ForceInfo.Sides.Any(s => s.Value == side)))
            throw new ArgumentException("Choose side 1 (light) or 2 (dark).");

        return random =>
        {
            if (rule.Probability < 1 && random.NextDouble() >= rule.Probability) return row.Field.Value;
            decimal value = draw(random);
            if (row.Key == "forceinfo") return RollForce(random, (int)value, side);
            if (choices.Length == 0) return value.ToString("G29", CultureInfo.InvariantCulture);
            int count = (int)value;
            if (row.Powers && pick == null && count == 1 && HasAll && AllowAll && random.Next(choices.Length + 1) == 0)
                return "FP_ALL";
            string[]? tokens;
            if (pick != null) tokens = pick(random, count);
            else
            {
                var pool = choices.ToArray();
                random.Shuffle(pool);
                tokens = pool[..count];
            }
            if (tokens == null) return null;
            if (count == 0) return "0";
            return string.Join('|', tokens.Select(t => row.Field is LevelsFieldViewModel
                ? $"{t},{random.NextInt64(low, (long)high + 1)}" : t));
        };
    }

    private WeaponCatalog? _previewWeapons;
    private string? _powerSnapshot;
    private int? Estimate(FaDocument document)
    {
        var target = _form.TargetBlock;
        if (target != null && document != _file.Document)
        {
            int index = _file.Document.Tokens.OfType<FaBlockToken>().TakeWhile(b => b != target).Count();
            target = document.Tokens.OfType<FaBlockToken>().ElementAtOrDefault(index);
            if (target == null) return null;
        }
        return PowerEstimate.Estimate(Format, document, _power, target, IsWeapon ? _profile?.Weapons : null);
    }

    private string PowerState() => System.Text.Json.JsonSerializer.Serialize(_power);

    public void Preview() => Preview(false);

    internal void Preview(bool allowUnchanged)
    {
        Clear();
        using var documentLock = _file.DocumentLock.EnterScope();
        if (!Ready()) return;
        bool capped = IsMbch || HasScore && !string.IsNullOrWhiteSpace(Cap);
        _cap = int.MaxValue;
        if (!int.TryParse(Seed, out int seed) || capped && !int.TryParse(Cap, out _cap))
        {
            Result = "Enter whole numbers for the seed and power cap.";
            return;
        }
        if (Preset != null && (Preset.Format != Format || Preset.Version != 1 || !Preset.HasValidStructure() ||
            Preset.Rules.Keys.Any(k => !AllFields.Any(r => r.Id == k))))
        {
            Result = "Unsupported preset version or field.";
            return;
        }
        var rolls = new List<(RandomField Row, Func<Random, string?> Sample)>();
        try
        {
            foreach (var row in AllFields.Where(r => r.Selected)) rolls.Add((row, Compile(row)));
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException)
        {
            Result = ex is ArgumentException ? ex.Message : "Use valid numbers and steps with a decimal point.";
            return;
        }
        if (rolls.Count == 0)
        {
            Result = "Select at least one field.";
            return;
        }
        if (_header != null && _file.Document.FindBlock(_header) == null)
        {
            Result = $"Missing {_header} block.";
            return;
        }

        int best = int.MaxValue;
        string? problem = null;
        foreach (bool complete in _session.Candidates(seed, rolls))
        {
            if (!complete) { problem = "No compatible ability combination."; continue; }
            if ((problem = Conflict()) != null) continue;
            var copy = _session.PreviewCopy();
            if (_file.Extension == ".scl" && copy.FileSize(copy.Serialize()) >= 4096)
            {
                problem = "Siege classes must be smaller than 4096 bytes.";
                continue;
            }
            _score = Estimate(copy);
            if (capped && _score == null)
            {
                problem = "A power cap requires resolved main damage and a positive fire interval.";
                continue;
            }
            if (_score is int score) best = Math.Min(best, score);
            if (HasScore && _score > _cap || !allowUnchanged && Values.All(p => p.Key.Value == p.Value)) continue;
            _previewWeapons = IsWeapon ? _profile?.Weapons : null;
            _powerSnapshot = HasScore ? PowerState() : null;
            Result = (HasScore ? $"Estimated {Format.ToUpperInvariant()} power  {CurrentScore?.ToString() ?? "–"} → {_score?.ToString() ?? "–"}  {(capped ? $"(cap {_cap})" : "")}\n" : "") +
                _session.DescribeChanges();
            CanApply = true;
            return;
        }
        Clear(problem ?? (!HasScore || best <= _cap ? "Only unchanged values fit. Adjust the ranges." :
            $"No estimate met the cap of {_cap} in {EntryGeneration.Attempts} attempts. Lowest estimate was {best}. Lower the ranges or raise the cap."));
    }

    public bool Apply()
    {
        using var documentLock = _file.DocumentLock.EnterScope();
        if (!CanApply || !Ready()) return false;
        if (IsWeapon && _previewWeapons != _profile?.Weapons)
        {
            Clear("Loaded weapons changed. Preview again.");
            return false;
        }
        if (HasScore && _powerSnapshot != PowerState())
        {
            Clear("The power profile changed. Preview again.");
            return false;
        }
        if (AllFields.Any(r => r.Equipment is { } kind && Values.TryGetValue(r.Field, out var name) &&
            _profile?.Assets.GetNames(kind).Contains(name) != true))
        {
            Clear("The selected equipment is no longer available.");
            return false;
        }
        var committed = _session.SimulateCommit();
        if (committed == null || HasScore && Estimate(committed) != _score ||
            IsSiege && committed.FileSize(committed.Serialize()) >= 4096)
        {
            Clear("The edit no longer matches the preview. Review the fields and preview again.");
            return false;
        }
        _session.Commit();
        Clear();
        return true;
    }
}
