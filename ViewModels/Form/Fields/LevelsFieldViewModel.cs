using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>
/// enumLevels editor mirroring mbii-foundry's attribute grid: every enum value
/// renders as a toggle row with a level entry; the value is the pipe-joined
/// "TOKEN,level" list of enabled rows.
/// </summary>
public sealed class LevelsFieldViewModel : FieldViewModel
{
    private readonly string _emptyValue;

    public LevelsFieldViewModel(FieldTemplate template, string value, EnumDataService enums, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        var options = enums.GetFieldValues(template);
        Rows = [];
        _emptyValue = !string.IsNullOrWhiteSpace(value) && template.IsStandalone("0") ? "0" : string.Empty;

        // Authored tokens in file order, deduplicated case-insensitively, with
        // whether each authored level was explicit (TOKEN,level) or omitted
        // (bare TOKEN). Untouched rows keep their authored form when the value
        // is rebuilt; the old dictionary-enumeration code lost the file order
        // and rewrote every bare token as TOKEN,1 (including FP_ALL).
        var authoredOrder = new List<string>();
        var authored = new Dictionary<string, (string Level, bool HasExplicitLevel)>(StringComparer.OrdinalIgnoreCase);
        foreach (string token in value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int comma = token.IndexOf(',');
            string id = (comma > 0 ? token[..comma] : token).Trim();
            string level = (comma > 0 ? token[(comma + 1)..].Trim() : string.Empty);
            if (id.Length == 0 || authored.ContainsKey(id))
            {
                continue;
            }

            authoredOrder.Add(id);
            authored[id] = (level.Length > 0 ? level : "1", HasExplicitLevel: comma > 0 && level.Length > 0);
        }

        foreach (string id in authoredOrder)
        {
            var (level, hasExplicitLevel) = authored[id];
            var match = options.FirstOrDefault(v => v.Value.Equals(id, StringComparison.OrdinalIgnoreCase));
            var row = new LevelRowViewModel(match?.Value ?? id, match?.DisplayLabel ?? id, true, level,
                hasExplicitLevel, match?.IsIncomplete == true) { Documentation = match };
            Rows.Add(row);
        }

        foreach (var enumValue in options)
        {
            if (authored.ContainsKey(enumValue.Value))
            {
                continue;
            }

            var row = new LevelRowViewModel(enumValue.Value, enumValue.DisplayLabel, false,
                isIncomplete: enumValue.IsIncomplete) { Documentation = enumValue };
            Rows.Add(row);
        }

        HasIncompleteOptions = Rows.Any(row => row.IsIncomplete);
        foreach (var row in Rows)
        {
            row.IsStandalone = template.IsStandalone(row.Token);
            row.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(LevelRowViewModel.Enabled))
                {
                    row.IsVisible = !row.IsIncomplete || row.Enabled || ShowIncomplete;
                    RefreshChoices();
                }
                if (args.PropertyName is nameof(LevelRowViewModel.Enabled) or nameof(LevelRowViewModel.Level))
                    OnLevelsChanged();
            };
        }
        RefreshChoices();
        EndInit();
    }

    private void RefreshChoices()
    {
        if (FieldTemplate.StandaloneValues is not { Count: > 0 })
            return;

        bool standalone = Rows.Any(r => r.Enabled && r.IsStandalone);
        bool individual = Rows.Any(r => r.Enabled && !r.IsStandalone);
        foreach (var row in Rows)
        {
            // Authored conflicts can always be unchecked without discarding other choices.
            row.CanToggle = row.Enabled || (!standalone && (!row.IsStandalone || !individual));
        }
    }

    public ObservableCollection<LevelRowViewModel> Rows { get; }

    public bool HasIncompleteOptions { get; }

    private bool _showIncomplete;
    public bool ShowIncomplete
    {
        get => _showIncomplete;
        set
        {
            this.RaiseAndSetIfChanged(ref _showIncomplete, value);
            foreach (var row in Rows.Where(r => r.IsIncomplete))
                row.IsVisible = row.Enabled || value;
        }
    }

    public override string EditorKind => "levels";

    private void OnLevelsChanged()
    {
        // Bare-authored tokens (and FP_ALL) stay bare unless the user edited
        // their level; explicit TOKEN,level forms are preserved as authored.
        string joined = string.Join("|", Rows
            .Where(r => r.Enabled)
            .Select(r => !r.IsStandalone && (r.HasExplicitLevel || r.LevelEdited)
                ? r.Token + "," + (string.IsNullOrWhiteSpace(r.Level) ? "1" : r.Level)
                : r.Token));
        Value = joined.Length > 0 ? joined : _emptyValue;
    }
}

public sealed class LevelRowViewModel : ViewModelBase
{
    public LevelRowViewModel(string token, string label, bool enabled, string level = "1",
        bool hasExplicitLevel = false, bool isIncomplete = false)
    {
        Token = token;
        Label = isIncomplete ? $"{label} (incomplete)" : label;
        IsIncomplete = isIncomplete;
        _isVisible = enabled || !isIncomplete;
        _enabled = enabled;
        _level = level;
        _hasExplicitLevel = hasExplicitLevel;
    }

    public string Token { get; }
    public string Label { get; }
    public bool IsIncomplete { get; }
    internal EnumValue? Documentation { get; init; }

    public string HelpText
    {
        get
        {
            var lines = new List<string> { Token };
            if (!string.IsNullOrWhiteSpace(Documentation?.Description))
                lines.Add(Documentation.Description);
            foreach (var level in Documentation?.Levels ?? [])
            {
                if (!string.IsNullOrWhiteSpace(level.Effect))
                    lines.Add($"{level.Name ?? $"Level {level.Level}"} — {level.Effect}");
            }
            return string.Join(Environment.NewLine, lines);
        }
    }

    private bool _isVisible;
    public bool IsVisible
    {
        get => _isVisible;
        internal set => this.RaiseAndSetIfChanged(ref _isVisible, value);
    }
    public bool IsStandalone { get; internal set; }

    private bool _canToggle = true;
    public bool CanToggle
    {
        get => _canToggle;
        internal set => this.RaiseAndSetIfChanged(ref _canToggle, value);
    }

    private bool _enabled;
    public bool Enabled
    {
        get => _enabled;
        set => this.RaiseAndSetIfChanged(ref _enabled, value);
    }

    private readonly bool _hasExplicitLevel;

    /// <summary>True when the authored token carried an explicit ",level" part.</summary>
    public bool HasExplicitLevel => _hasExplicitLevel;

    private string _level;

    /// <summary>True once the user edited the level box after construction.</summary>
    public bool LevelEdited { get; private set; }

    public string Level
    {
        get => _level;
        set
        {
            if (string.Equals(_level, value, StringComparison.Ordinal))
            {
                return;
            }

            LevelEdited = true;
            this.RaiseAndSetIfChanged(ref _level, value);
        }
    }
}
