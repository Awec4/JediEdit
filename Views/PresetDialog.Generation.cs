using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Automation;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class PresetDialog
{
    internal PresetDialog(ClassRandomizer draft, MainViewModel main) : this()
    {
        Title = "Generation presets";
        ApplyTab.Header = $"Generation presets (.{draft.Format})";
        CaptureTab.IsVisible = Empty.IsVisible = FixedPreview.IsVisible = NewCategory.IsVisible = false;
        GeneratorEditor.IsVisible = true;
        Rename.Content = "Save";
        AutomationProperties.SetName(CategoryFilter, "Generation preset scope");
        AutomationProperties.SetName(SectionFilter, "Starter copies");
        AutomationProperties.SetName(NewName, "Generation preset name");
        var culture = CultureInfo.InvariantCulture;
        RuleField.ItemsSource = draft.AllFields.Where(f => f.Numeric).ToArray();
        InclusionMode.ItemsSource = Enum.GetValues<Inclusion>();
        Apply.Content = "Load and preview";
        var profile = main.ActiveProfileSettings;
        CategoryFilter.ItemsSource = profile == null ? ["Global"] : new[] { "Global", "Profile: " + profile.Name };
        CategoryFilter.SelectedIndex = 0;
        var starters = draft.Starters().ToArray();
        SectionFilter.ItemsSource = starters.Prepend(null).Select(p => p?.Name ?? "Starter copies").ToArray();
        SectionFilter.IsVisible = starters.Length > 0;
        SectionFilter.SelectedIndex = 0;
        Guid? Scope() => CategoryFilter.SelectedIndex == 1 ? profile?.Id : null;
        GenerationPreset? original = null;

        void ShowDestination()
        {
            Destination.Text = original != null && Saved.SelectedItem == null
                ? $"Editing {original.Name} in {CategoryFilter.SelectedItem} (hidden by search)."
                : $"Save to {CategoryFilter.SelectedItem}. Loading previews without editing the file.";
        }

        void Fill(GenerationPreset preset, bool existing)
        {
            original = existing ? preset : null;
            Delete.IsEnabled = existing;
            ShowDestination();
            RuleField.SelectedIndex = -1;
            Rules.Text = ClassRandomizer.Export(preset);
            RuleField.SelectedItem = draft.AllFields.FirstOrDefault(f => f.Numeric && preset.Rules.ContainsKey(f.Id));
            NewName.Text = preset.Name;
            Feedback.Text = "";
        }
        void Refresh()
        {
            var visible = main.SavedGenerators(Scope(), draft.Format)
                .Where(p => p.Name.Contains(Search.Text ?? "", StringComparison.OrdinalIgnoreCase)).ToArray();
            Saved.ItemsSource = visible;
            Saved.SelectedItem = visible.FirstOrDefault(p => ReferenceEquals(p, original));
            Delete.IsEnabled = original != null;
            ShowDestination();
        }
        async Task RunAsync(Func<Task> action)
        {
            try { await action(); }
            catch (Exception e) { Feedback.Text = e.Message; }
        }
        void Run(Action action)
        {
            try { action(); }
            catch (Exception e) { Feedback.Text = e.Message; }
        }
        GenerationPreset Read()
        {
            if (string.IsNullOrWhiteSpace(NewName.Text)) throw new ArgumentException("Enter a name.");
            return draft.Import(Rules.Text ?? "") with { Name = NewName.Text.Trim() };
        }
        void New()
        {
            Saved.SelectedItem = null;
            Fill(draft.Capture("New preset"), false);
        }

        void ShowChoice()
        {
            if (RuleField.SelectedItem is not RandomField field || Ability.SelectedIndex < 0) return;
            var rule = ClassRandomizer.ParsePreset(Rules.Text ?? "").Rules.GetValueOrDefault(field.Id);
            bool token = Ability.SelectedIndex > 0;
            var choice = token ? rule?.Choices?.FirstOrDefault(c => c.Token == (string?)Ability.SelectedItem) : null;
            InclusionMode.IsEnabled = Weight.IsEnabled = token;
            InclusionMode.SelectedItem = choice?.Mode ?? Inclusion.Optional;
            Weight.Text = token ? (choice?.Weight ?? 1).ToString(culture) : "";
            Chance.Text = (token ? choice?.Probability ?? 1 : rule?.Probability ?? 1).ToString(culture);
        }
        RuleField.SelectionChanged += (_, _) => Run(() =>
        {
            if (RuleField.SelectedItem is not RandomField field) return;
            var rule = ClassRandomizer.ParsePreset(Rules.Text ?? "").Rules.GetValueOrDefault(field.Id);
            RuleMin.Text = rule?.Minimum?.ToString(culture) ?? field.Minimum;
            RuleMax.Text = rule?.Maximum?.ToString(culture) ?? field.Maximum;
            RuleStep.Text = rule?.Step.ToString(culture) ?? field.Step;
            Ability.ItemsSource = draft.AbilityNames(field).Prepend("Entire field").ToArray();
            Ability.SelectedIndex = 0;
            ShowChoice();
        });
        Ability.SelectionChanged += (_, _) => Run(ShowChoice);
        RemoveRule.Click += (_, _) => Run(() =>
        {
            if (RuleField.SelectedItem is not RandomField field) return;
            var preset = ClassRandomizer.ParsePreset(Rules.Text ?? "");
            preset.Rules.Remove(field.Id);
            Rules.Text = ClassRandomizer.Export(preset);
            Feedback.Text = $"Removed {field.Id} from the draft.";
        });
        UpdateRule.Click += (_, _) => Run(() =>
        {
            if (RuleField.SelectedItem is not RandomField field) return;
            var preset = ClassRandomizer.ParsePreset(Rules.Text ?? "");
            draft.UpdateRule(preset, field, RuleMin.Text, RuleMax.Text, RuleStep.Text, Chance.Text,
                Ability.SelectedIndex > 0 ? Ability.SelectedItem as string : null, Weight.Text,
                InclusionMode.SelectedItem is Inclusion mode ? mode : Inclusion.Optional);
            Rules.Text = ClassRandomizer.Export(preset);
            Feedback.Text = $"Updated {field.Id} in the draft.";
        });
        Saved.SelectionChanged += (_, _) =>
        {
            if (Saved.SelectedItem is GenerationPreset preset && !ReferenceEquals(original, preset)) Fill(preset, true);
        };
        CategoryFilter.SelectionChanged += (_, _) => { original = null; Refresh(); };
        Search.TextChanged += (_, _) => Refresh();
        SectionFilter.SelectionChanged += (_, _) =>
        {
            if (SectionFilter.SelectedIndex <= 0) return;
            Saved.SelectedItem = null;
            Fill(starters[SectionFilter.SelectedIndex - 1], false);
            SectionFilter.SelectedIndex = 0;
        };
        Current.Click += (_, _) => Run(New);
        Duplicate.Click += (_, _) => Run(() =>
        {
            var copy = Read();
            Saved.SelectedItem = null;
            Fill(copy with { Name = copy.Name + " copy" }, false);
        });
        Rename.Click += (_, _) => Run(() =>
        {
            var preset = Read();
            if (main.SaveGenerator(Scope(), original, preset) is { } problem) { Feedback.Text = problem; return; }
            original = preset;
            Search.Text = "";
            Refresh();
            Saved.SelectedItem = preset;
            Feedback.Text = "Preset saved.";
        });
        Delete.Click += async (_, _) => await RunAsync(async () =>
        {
            if (original is not { } selected || !await new ConfirmDialog
                { Title = Title, Message = $"Delete {selected.Name}?", Action = "Delete", IsDestructive = true }
                .ShowDialog<bool>(this)) return;
            if (main.SaveGenerator(Scope(), selected, null) is { } error) { Feedback.Text = error; return; }
            original = null;
            Refresh();
            New();
        });
        ImportJson.Click += async (_, _) => await RunAsync(async () =>
        {
            if (await EditorExchange.ReadPreset(this) is not { } json) return;
            var preset = draft.Import(json);
            Saved.SelectedItem = null;
            Fill(preset, false);
            Feedback.Text = "Imported a draft. Save to keep it.";
        });
        ExportJson.Click += async (_, _) => await RunAsync(async () =>
        {
            if (await EditorExchange.Save(this, "generation-preset", "json", ClassRandomizer.Export(Read())))
                Feedback.Text = "Preset exported.";
        });
        Apply.Click += (_, _) => Run(() =>
        {
            draft.LoadPreset(Read());
            draft.Preview();
            Close();
        });
        Refresh();
        Run(New);
    }
}
