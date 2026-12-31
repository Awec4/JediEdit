using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class MainViewModel
{
    internal Models.Game.GameEntry[] ProfileEntries => _allRows.Select(r => r.Entry).ToArray();
    internal EnumDataService ReportEnums => ActiveEnums;
    internal EntryTheme? ActiveEntryTheme => _activeTheme;
    public IReadOnlyList<EntryTheme> EntryThemes => Settings.EntryThemes;

    private sealed record ThemeDraft(string Name, string Format, string Rules, string Includes, string Excludes);
    private readonly Dictionary<EntryTheme, ThemeDraft> _themeDrafts = [];
    private static readonly EntryTheme NewTheme = new("", "mbch", "", [], []);

    public EntryTheme? EditingTheme
    {
        get;
        set
        {
            if (field == value) return;
            _themeDrafts[field ?? NewTheme] = new(ThemeName, ThemeFormat, ThemeRules, ThemeIncludes, ThemeExcludes);
            this.RaiseAndSetIfChanged(ref field, value);
            var draft = _themeDrafts.GetValueOrDefault(value ?? NewTheme);
            ThemeName = draft?.Name ?? value?.Name ?? "";
            ThemeFormat = draft?.Format ?? value?.Format ?? "mbch";
            ThemeRules = draft?.Rules ?? value?.Conditions ?? "";
            ThemeIncludes = draft?.Includes ?? string.Join("\n", value?.Include ?? []);
            ThemeExcludes = draft?.Excludes ?? string.Join("\n", value?.Exclude ?? []);
            ThemeMessage = "";
        }
    }

    public string ThemeName { get; set => this.RaiseAndSetIfChanged(ref field, value); } = "";
    public string ThemeFormat { get; set => this.RaiseAndSetIfChanged(ref field, value); } = "mbch";
    public string ThemeRules { get; set => this.RaiseAndSetIfChanged(ref field, value); } = "";
    public string ThemeIncludes { get; set => this.RaiseAndSetIfChanged(ref field, value); } = "";
    public string ThemeExcludes { get; set => this.RaiseAndSetIfChanged(ref field, value); } = "";
    public string ThemeMessage { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = "";
    private EntryTheme? _activeTheme;

    public void IncludeSelected() => AddMember(true);
    public void ExcludeSelected() => AddMember(false);
    private void AddMember(bool include)
    {
        if (SelectedRow is not { } row || !row.Extension.TrimStart('.').Equals(ThemeFormat.TrimStart('.'), StringComparison.OrdinalIgnoreCase))
        {
            ThemeMessage = "Select a row of this format first.";
            return;
        }
        string id = EntryTheme.Reference(row.Entry);
        string Update(string text, bool add) => string.Join("\n", EntryTheme.Lines(text).Where(s =>
            !s.Equals(id, StringComparison.OrdinalIgnoreCase)).Concat(add ? [id] : Array.Empty<string>()));
        ThemeIncludes = Update(ThemeIncludes, include);
        ThemeExcludes = Update(ThemeExcludes, !include);
        ThemeMessage = "";
    }

    public void SaveEntryTheme()
    {
        var theme = new EntryTheme(ThemeName.Trim(), ThemeFormat.Trim().TrimStart('.').ToLowerInvariant(),
            ThemeRules.Trim(), EntryTheme.Lines(ThemeIncludes), EntryTheme.Lines(ThemeExcludes));
        if (theme.Validate() is { } error) { ThemeMessage = error; return; }
        if (_templateService.FindForExtension("." + theme.Format) == null)
        {
            ThemeMessage = "Unknown format.";
            return;
        }
        var original = EditingTheme;
        if (EntryThemes.Any(t => t != original && t.Name.Equals(theme.Name, StringComparison.OrdinalIgnoreCase) && t.Format == theme.Format))
        {
            ThemeMessage = "That name is already used for this format.";
            return;
        }
        Settings.EntryThemes = [.. EntryThemes.Where(t => t != original), theme];
        SaveSettings();
        this.RaisePropertyChanged(nameof(EntryThemes));
        EditingTheme = theme;
        _themeDrafts.Remove(original ?? NewTheme);
        ApplyEntryTheme();
    }

    public void NewEntryTheme() => EditingTheme = null;
    public void ApplyEntryTheme()
    {
        if (EditingTheme == null) { ThemeMessage = "Choose or save a theme first."; return; }
        _activeTheme = EditingTheme;
        EndRelatedView();
        ChangeFilter();
    }

    private void ClearEntryTheme()
    {
        _activeTheme = null;
        ThemeMessage = "";
        ChangeFilter();
    }

    private void CheckThemeMembers()
    {
        if (_activeTheme == null) return;
        var available = _allRows.Select(r => EntryTheme.Reference(r.Entry)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = _activeTheme.Include.Concat(_activeTheme.Exclude).Where(id => !available.Contains(id));
        ThemeMessage = string.Join("\n", missing.Select(id => $"Missing member: {id}"));
    }
}
