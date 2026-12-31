using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class AutoFillDialog : Window
{
    public AutoFillDialog() => InitializeComponent();

    internal AutoFillDialog(MainViewModel main, EntryFormViewModel form) : this()
    {
        var draft = new AutoFill(main, form);
        Cancel.Click += (_, _) => Close();
        if (draft.Fields.Length == 0)
        {
            Summary.Text = "There are no editable fields available for auto-fill in this entry.";
            Suggest.IsEnabled = Accept.IsEnabled = false;
            Opened += (_, _) => Cancel.Focus();
            return;
        }
        ThemeChoice.ItemsSource = draft.Themes;
        ThemeChoice.SelectedIndex = 0;
        Mode.ItemsSource = draft.Modes;
        Mode.SelectedIndex = 0;
        Target.IsVisible = TargetLabel.IsVisible = draft.Scored;
        void Clear()
        {
            Accept.IsEnabled = false;
            Alternatives.ItemsSource = null;
            Summary.Text = draft.Themes.Length == 0 && Broaden.IsChecked != true
                ? "No matching theme. Select the checkbox to broaden the sample." : "";
        }
        var presets = main.SavedGenerators(null, form.PresetTemplate.Format)
            .Select(p => (Name: "Global / " + p.Name, Preset: p))
            .Concat(main.SavedGenerators(main.ActiveProfileSettings?.Id, form.PresetTemplate.Format)
                .Select(p => (Name: "Profile / " + p.Name, Preset: p))).ToArray();
        Steps.SelectionChanged += (_, _) =>
        {
            if (Field.SelectedItem is not RandomField field || Steps.SelectedIndex < 0) return;
            Step.Text = Steps.SelectedIndex == 0 ? field.Step :
                presets[Steps.SelectedIndex - 1].Preset.Rules.GetValueOrDefault(field.Id)?.Step.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? field.Step;
            Clear();
        };
        Field.SelectionChanged += (_, _) =>
        {
            if (Field.SelectedItem is not RandomField field) return;
            Step.IsEnabled = field.Field.FieldTemplate.Type is "float" or "int";
            Steps.IsVisible = Step.IsEnabled && presets.Length > 0;
            Steps.ItemsSource = presets.Select(p => p.Name + (p.Preset.Rules.ContainsKey(field.Id) ? "" : " (default step)"))
                .Prepend("Default step").ToArray();
            Steps.SelectedIndex = 0;
            Step.Text = Step.IsEnabled ? field.Step : "";
            Clear();
        };
        Field.ItemsSource = draft.Fields;
        Field.SelectedIndex = 0;
        Broaden.IsCheckedChanged += (_, _) => { ThemeChoice.IsEnabled = Broaden.IsChecked != true; Clear(); };
        ThemeChoice.SelectionChanged += (_, _) => Clear();
        Mode.SelectionChanged += (_, _) => Clear();
        Target.TextChanging += (_, _) => Clear();
        Step.TextChanging += (_, _) => Clear();
        Alternatives.SelectionChanged += (_, _) => Accept.IsEnabled = Alternatives.SelectedItem is Suggestion;
        Suggest.Click += (_, _) =>
        {
            if (Field.SelectedItem is not RandomField field || Mode.SelectedItem is not string mode) return;
            try
            {
                draft.Preview(field, ThemeChoice.SelectedItem as EntryTheme, Broaden.IsChecked == true,
                    mode, Target.Text ?? "", Step.Text ?? "");
            }
            catch (System.Exception ex)
            {
                Clear();
                Summary.Text = ex.Message;
                return;
            }
            Summary.Text = draft.Summary;
            Target.PlaceholderText = draft.DefaultTarget ?? "Peer median";
            Alternatives.ItemsSource = draft.Alternatives;
            Alternatives.SelectedIndex = 0;
        };
        Accept.Click += (_, _) =>
        {
            if (Alternatives.SelectedItem is not Suggestion selected) return;
            if (draft.Accept(selected)) Close();
            else { Clear(); Summary.Text = draft.Summary; }
        };
        Opened += (_, _) => Field.Focus();
    }
}
