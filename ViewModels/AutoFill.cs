using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.ViewModels;

public sealed partial class ClassRandomizer
{
    internal bool EvaluateSingle(RandomField row, string text, out int? score, bool accept = false)
    {
        Clear();
        score = null;
        if (!Ready() || row.Field.Value == text || MbchValidator.ValidateValue(row.Field.Key, text,
                row.Field.FieldTemplate, _enums) is { IsError: true }) return false;
        Values[row.Field] = text;
        try
        {
            if (Conflict() != null) return false;
            var copy = _session.PreviewCopy();
            if (IsSiege && copy.FileSize(copy.Serialize()) >= 4096) return false;
            score = Estimate(copy);
            if (!accept) return true;
            _previewWeapons = IsWeapon ? _profile?.Weapons : null;
            _powerSnapshot = HasScore ? PowerState() : null;
            _score = score;
            CanApply = true;
            return Apply();
        }
        finally { Values.Clear(); }
    }
}

internal sealed record Suggestion(string Value, int? Score, double Distance, double Error, int Frequency)
{
    public override string ToString() => $"{Value}    ·    {Frequency} exact samples" +
        (Score.HasValue ? $"    ·    estimated power {Score}    ·    target error {Error:0.##}" : "");
}

internal sealed class AutoFill
{
    private const int ExhaustiveLimit = 200;
    // Allow three neighbors per observation and room for up to 52 binary search probes.
    private const int FrequentValues = 45;

    private readonly MainViewModel _main;
    private readonly EntryFormViewModel _form;
    private readonly GameEntry _entry;
    private readonly ClassRandomizer _draft;
    private string? _snapshot;
    private (GameFile File, int Revision)[] _revisions = [];
    private RandomField? _field;
    internal RandomField[] Fields { get; }
    internal EntryTheme[] Themes { get; }
    internal bool Scored => _draft.HasScore && _draft.CurrentScore.HasValue;
    internal string[] Modes => Scored ? ["Balanced", "Typical value", "Target power"] : ["Typical value"];
    internal Suggestion[] Alternatives { get; private set; } = [];
    internal string Summary { get; private set; } = "";
    internal string? DefaultTarget { get; private set; }

    internal AutoFill(MainViewModel main, EntryFormViewModel form)
    {
        _main = main;
        _form = form;
        _entry = main.SelectedRow!.Entry;
        _draft = form.CreateRandomizer();
        Fields = _draft.AllFields.Where(f => f.Numeric && f.Key != "forceinfo").ToArray();
        Themes = main.EntryThemes.Where(t => t.Matches(_entry)).OrderByDescending(t => t == main.ActiveEntryTheme).ToArray();
    }

    private string State() => JsonSerializer.Serialize(new
    {
        _main.EntryThemes, _main.ActiveEntryTheme, _main.ActiveProfileSettings?.Id,
        Profile = Scored ? _main.Settings.ForFormat(_draft.Format) : null
    });

    private (GameFile, int)[] Revisions() => _main.ProfileEntries.Where(e => e.File.Extension == _entry.File.Extension ||
        _draft.IsWeapon && WeaponCatalog.IsSource(e.File))
        .Select(e => e.File).Distinct().Select(f => (f, f.Revision)).ToArray();

    internal void Preview(RandomField field, EntryTheme? theme, bool broaden, string mode, string target, string stepText)
    {
        Alternatives = [];
        DefaultTarget = null;
        _snapshot = null;
        if (_main.Form != _form || !Fields.Contains(field) || !Modes.Contains(mode))
        { Summary = "Selection changed. Reopen auto-fill."; return; }
        if (!broaden && (theme == null || !_main.EntryThemes.Contains(theme) || !theme.Matches(_entry)))
        { Summary = "No matching theme. Explicitly include all same-format peers to broaden the sample."; return; }
        var peers = _main.ProfileEntries.Where(e => !e.IsShadowed && !e.File.IsUnavailable &&
            e.File.Extension == _entry.File.Extension && (e.File != _entry.File || e.BlockIndex != _entry.BlockIndex) &&
            (broaden || theme!.Matches(e))).ToArray();
        string path = field.Key == "customAmmo" ? "WeaponInfo.customAmmo" :
            field.Block != null && _draft.IsBot ? "BotWeaponWeights." + field.Key : field.Id;
        var distribution = new FieldStatistics(_main.Templates).Analyze(peers, enums: _main.ReportEnums, onlyPath: path)
            .FirstOrDefault(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase))?.Authored;
        if (distribution == null || distribution.SampleSize < 2 || distribution.Entries < 2)
        {
            Summary = $"Only {distribution?.SampleSize ?? 0} valid samples. Need two peers. " +
                (broaden ? "Load more entries." : "Broaden to all same-format entries.");
            return;
        }
        double goal = 0;
        if (Scored)
        {
            var scores = NumericDistribution.From(peers.Select(e => PowerEstimate.Estimate(e, _main.Settings))
                .OfType<int>().Select(n => (double)n));
            if (scores == null && mode != "Typical value") { Summary = "No peer scores available."; return; }
            DefaultTarget = scores?.Median.ToString(CultureInfo.InvariantCulture);
            if (DefaultTarget != null && (!double.TryParse(string.IsNullOrWhiteSpace(target) ? DefaultTarget : target, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out goal) || !double.IsFinite(goal)))
            { Summary = "Enter a finite target or leave it blank for the peer median."; return; }
        }

        var candidates = new List<Suggestion>();
        var numbers = distribution.Numbers;
        var values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string range = "Ranked by frequency";
        if (numbers != null)
        {
            if (!decimal.TryParse(stepText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var step) ||
                step <= 0 || step > int.MaxValue || step < 0.000001m ||
                (field.Field.FieldTemplate.Type == "int" || field.Key == "runSpeed") && step % 1 != 0)
            { Summary = "Use a positive step compatible with this field."; return; }
            decimal lower = Math.Max(field.Floor, (decimal)Math.Clamp(numbers.Sorted[0], int.MinValue, int.MaxValue));
            decimal upper = Math.Min(field.Ceiling, (decimal)Math.Clamp(numbers.Sorted[^1], int.MinValue, int.MaxValue));
            long first = (long)Math.Ceiling(lower / step), last = (long)Math.Floor(upper / step);
            void Add(long n)
            {
                if (n >= first && n <= last) values.Add((n * step).ToString("G29", CultureInfo.InvariantCulture));
            }
            // Exhaust small intervals. For large ones retain observed and median neighbors
            // plus the score crossing for monotone power components.
            if (last - first < ExhaustiveLimit)
                for (long i = first; i <= last; i++) Add(i);
            else
            {
                Add(first);
                Add(last);
                foreach (var value in numbers.Sorted.GroupBy(n => n).OrderByDescending(g => g.Count())
                    .ThenBy(g => Math.Abs(g.Key - numbers.Median)).Take(FrequentValues).Select(g => g.Key).Append(numbers.Median))
                {
                    long slot = (long)Math.Floor((decimal)Math.Clamp(value, int.MinValue, int.MaxValue) / step);
                    Add(slot - 1);
                    Add(slot);
                    Add(slot + 1);
                }
                if (Scored)
                {
                    bool decreasing = field.Id is "main.fireTime" or "main.spread";
                    long low = first, high = last;
                    while (low < high)
                    {
                        long mid = low + (high - low) / 2;
                        string text = (mid * step).ToString("G29", CultureInfo.InvariantCulture);
                        // The current value is not an alternative, but it is a valid search pivot.
                        int? score = _draft.CurrentScore;
                        if (text != field.Field.Value) _draft.EvaluateSingle(field, text, out score);
                        if (score == null || (decreasing ? score > goal : score < goal)) low = mid + 1;
                        else high = mid;
                    }
                    Add(low - 1);
                    Add(low);
                    Add(low + 1);
                }
            }
            range = $"Peer range {lower}–{upper}, median {numbers.Median:0.####}. Rounded to multiples of {step}.";
        }
        else values.UnionWith(distribution.Common.Take(ExhaustiveLimit).Select(p => p.Key));

        foreach (string value in values)
        {
            if (!_draft.EvaluateSingle(field, value, out int? score) ||
                mode != "Typical value" && score == null) continue;
            int frequency = distribution.Frequencies.GetValueOrDefault(value);
            double distance = numbers == null ? -frequency :
                Math.Abs(double.Parse(value, CultureInfo.InvariantCulture) - numbers.Median);
            candidates.Add(new(value, score, distance, Math.Abs((score ?? 0) - goal), frequency));
        }
        static Dictionary<double, int> Ranks(IEnumerable<double> metrics) =>
            metrics.Distinct().Order().Select((x, i) => (x, i)).ToDictionary(p => p.x, p => p.i);
        var typical = Ranks(candidates.Select(c => c.Distance));
        var power = Ranks(candidates.Select(c => c.Error));
        double Rank(Suggestion c) => mode switch
        {
            "Typical value" => typical[c.Distance],
            "Target power" => power[c.Error],
            _ => typical[c.Distance] / Math.Max(1d, typical.Count - 1) + power[c.Error] / Math.Max(1d, power.Count - 1)
        };
        Alternatives = candidates.OrderBy(Rank).ThenBy(c => c.Distance).ThenByDescending(c => c.Frequency)
            .ThenBy(c => c.Value, StringComparer.Ordinal).Take(20).ToArray();
        Summary = $"{distribution.SampleSize} samples. {range}\nCurrent value: {(field.Field.Value.Length == 0 ? "(unset)" : field.Field.Value)}" +
            (DefaultTarget != null ? $" · {_draft.Format.ToUpperInvariant()} estimate {_draft.CurrentScore} · target {goal}" : "") +
            (Alternatives.Length == 0 ? "\nNo legal change fits the range and step." : "");
        _field = field;
        _snapshot = State();
        _revisions = Revisions();
    }

    internal bool Accept(Suggestion selected)
    {
        if (_main.Form == _form && _field != null && Alternatives.Contains(selected) &&
            _snapshot == State() && _revisions.SequenceEqual(Revisions()) &&
            _draft.EvaluateSingle(_field, selected.Value, out _, true)) return true;
        Summary = "The entry, peers, theme or power profile changed. Reopen auto-fill.";
        Alternatives = [];
        return false;
    }
}
