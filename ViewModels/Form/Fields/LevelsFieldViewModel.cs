using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>
/// Editor for a pipe list of names with optional levels (<c>NAME,2|NAME</c>). Every entry of the
/// file gets its own row, followed by the unused names of the enum. An entry the user did not
/// change is written back exactly as it was read, including unknown and repeated names.
/// </summary>
public sealed class LevelsFieldViewModel : FieldViewModel
{
    // A blank value would make the parser read the next line, so fields that know "0" fall back to it.
    private readonly string _emptyValue;

    public LevelsFieldViewModel(FieldTemplate template, string value, EnumDataService enums, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        _emptyValue = !string.IsNullOrWhiteSpace(value) && template.IsStandalone("0") ? "0" : string.Empty;

        string omittedLevel = (template.OmittedLevel ?? 1).ToString(CultureInfo.InvariantCulture);
        var known = enums.GetFieldValues(template);
        var rows = value.Split('|').Where(entry => !string.IsNullOrWhiteSpace(entry))
            .Select(entry => LevelRowViewModel.FromFile(entry, known, omittedLevel)).ToList();
        var used = rows.Select(row => row.Token).ToHashSet(StringComparer.OrdinalIgnoreCase);
        rows.AddRange(known.Where(v => !used.Contains(v.Value))
            .Select(v => LevelRowViewModel.Unused(v, omittedLevel)));

        Rows = new ObservableCollection<LevelRowViewModel>(rows);
        HasIncompleteOptions = rows.Any(row => row.IsIncomplete);
        foreach (var row in rows)
        {
            row.IsStandalone = template.IsStandalone(row.Token);
            row.PropertyChanged += (_, e) => OnRowChanged(row, e.PropertyName);
        }

        UpdateAvailability();
        EndInit();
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
            foreach (var row in Rows)
            {
                UpdateVisibility(row);
            }
        }
    }

    public override string EditorKind => "levels";

    protected override string? GlossaryValue => Rows.FirstOrDefault(r => r.Enabled)?.Token;

    private void OnRowChanged(LevelRowViewModel row, string? property)
    {
        switch (property)
        {
            case nameof(LevelRowViewModel.Enabled):
                UpdateVisibility(row);
                UpdateAvailability();
                WriteValue();
                break;
            case nameof(LevelRowViewModel.Level):
                WriteValue();
                break;
        }
    }

    private void UpdateVisibility(LevelRowViewModel row) =>
        row.IsVisible = row.Enabled || !row.IsIncomplete || ShowIncomplete;

    /// <summary>A standalone choice excludes all others. Checked rows stay available, so that a
    /// conflicting list from a file can be fixed one entry at a time.</summary>
    private void UpdateAvailability()
    {
        var chosen = Rows.Where(r => r.Enabled).ToList();
        bool standaloneChosen = chosen.Any(r => r.IsStandalone);
        foreach (var row in Rows)
        {
            row.CanToggle = row.Enabled || chosen.Count == 0 || !(standaloneChosen || row.IsStandalone);
        }
    }

    private void WriteValue()
    {
        string text = string.Join('|', Rows.Where(r => r.Enabled).Select(r => r.EntryText));
        Value = text.Length > 0 ? text : _emptyValue;
    }
}

public sealed class LevelRowViewModel : ViewModelBase
{
    private readonly string _sourceText;
    private readonly string _omittedLevel;
    private readonly EnumValue? _enumValue;

    private LevelRowViewModel(string sourceText, string token, string? level, string omittedLevel, bool enabled, EnumValue? enumValue)
    {
        _sourceText = sourceText;
        _omittedLevel = omittedLevel;
        _enumValue = enumValue;
        _level = level ?? omittedLevel;
        _enabled = enabled;
        Token = token;
        HasExplicitLevel = level != null;
        IsIncomplete = enumValue?.IsIncomplete == true;
        Label = (enumValue?.DisplayLabel ?? token) + (IsIncomplete ? " (incomplete)" : string.Empty);
        _isVisible = enabled || !IsIncomplete;
    }

    internal static LevelRowViewModel FromFile(string entry, IReadOnlyList<EnumValue> known, string omittedLevel)
    {
        var (name, level) = Split(entry);
        var match = known.FirstOrDefault(v => v.Value.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        return new LevelRowViewModel(entry, match?.Value ?? name.Trim(),
            string.IsNullOrWhiteSpace(level) ? null : level.Trim(), omittedLevel, true, match);
    }

    internal static LevelRowViewModel Unused(EnumValue value, string omittedLevel) =>
        new(value.Value, value.Value, null, omittedLevel, false, value);

    private static (string Name, string? Level) Split(string entry)
    {
        int comma = entry.IndexOf(',');
        return comma > 0 ? (entry[..comma], entry[(comma + 1)..]) : (entry, null);
    }

    /// <summary>Name in the spelling of the enum, or as written when the enum does not list it.</summary>
    public string Token { get; }
    public string Label { get; }
    public bool IsIncomplete { get; }
    public bool IsStandalone { get; internal set; }

    /// <summary>True when the file gave a level. A name without one has the field's
    /// <see cref="FieldTemplate.OmittedLevel"/>.</summary>
    public bool HasExplicitLevel { get; }

    /// <summary>True after the first change to <see cref="Level"/>.</summary>
    public bool LevelEdited { get; private set; }

    internal EnumValue? Documentation => _enumValue;

    public string HelpText => _enumValue == null
        ? Token
        : string.Join(Environment.NewLine, _enumValue.HelpLines().Prepend(Token));

    internal string EntryText => LevelEdited && !IsStandalone
        ? $"{Split(_sourceText).Name.TrimEnd()},{(string.IsNullOrWhiteSpace(Level) ? _omittedLevel : Level)}"
        : _sourceText;

    private bool _isVisible;
    public bool IsVisible
    {
        get => _isVisible;
        internal set => this.RaiseAndSetIfChanged(ref _isVisible, value);
    }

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

    private string _level;
    public string Level
    {
        get => _level;
        set
        {
            if (!string.Equals(_level, value, StringComparison.Ordinal))
            {
                LevelEdited = true;
                this.RaiseAndSetIfChanged(ref _level, value);
            }
        }
    }
}
