using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class PresetDialog : Window
{
    public PresetDialog() => InitializeComponent();

    public PresetDialog(MainViewModel main, EntryFormViewModel? form) : this()
    {
        var store = main.Presets;
        var drafts = new Dictionary<string, PresetDraft>();
        var formats = main.Templates.Templates.Where(t => t.Sections.Any(s => s.Fields.Any(key =>
            t.ScalarFieldsByName.TryGetValue(key, out var field) && PresetDraft.Supports(field))))
            .OrderBy(t => t.Format).ToList();
        Format.ItemsSource = formats.Select(t => t.Format).ToList();
        Format.SelectionChanged += (_, _) =>
        {
            if (Format.SelectedItem is not string id) return;
            if (!drafts.TryGetValue(id, out var draft))
            {
                var template = formats.First(t => t.Format == id);
                drafts[id] = draft = new PresetDraft(main, template, form?.PresetTemplate == template ? form : null);
            }
            Draft.DataContext = Summary.DataContext = draft;
            Scope.SelectedItem = draft.InitialScope;
            if (draft.InitialScope != null) Scope.ScrollIntoView(draft.InitialScope);
            ShowFields();
        };
        Scope.SelectionChanged += (_, _) => ShowFields();
        SelectAll.Click += (_, _) => (Scope.SelectedItem as PresetScope)?.SetAllSelected(true);
        UnselectAll.Click += (_, _) => (Scope.SelectedItem as PresetScope)?.SetAllSelected(false);
        AddWeapon.Click += (_, _) => AddBlock("WeaponInfo");
        AddForce.Click += (_, _) => AddBlock("ForceInfo");
        Format.SelectedItem = form?.PresetTemplate.Format ?? "mbch";
        if (Format.SelectedIndex < 0) Format.SelectedIndex = 0;
        Saved.SelectionChanged += (_, _) => ShowPreview();
        SectionFilter.SelectionChanged += (_, _) => Filter();
        CategoryFilter.SelectionChanged += (_, _) => Filter();
        Search.TextChanged += (_, _) => Filter();
        Refresh();
        Modes.SelectedIndex = form == null || store.Items.Count == 0 ? 1 : 0;
        Save.Click += (_, _) =>
        {
            if (Draft.DataContext is not PresetDraft draft) return;
            var preset = draft.Capture(PresetName.Text ?? "", Category.Text ?? "");
            Feedback.Text = store.Save(preset);
            if (Feedback.Text != null) return;
            Refresh(preset.Name.Trim());
            Modes.SelectedIndex = 0;
            Feedback.Text = "Preset saved.";
        };
        Rename.Click += (_, _) =>
        {
            if (Saved.SelectedItem is not FormPreset preset) return;
            string name = NewName.Text?.Trim() ?? "";
            Feedback.Text = store.Rename(preset, name, NewCategory.Text ?? "");
            if (Feedback.Text == null) Refresh(name);
        };
        Delete.Click += async (_, _) =>
        {
            if (Saved.SelectedItem is not FormPreset preset) return;
            var confirm = new ConfirmDialog
            {
                Title = "Form presets", Action = "Delete", Message = $"Delete preset “{preset.Name}”?", IsDestructive = true
            };
            if (!await confirm.ShowDialog<bool>(this)) return;
            Feedback.Text = store.Delete(preset);
            if (Feedback.Text == null) Refresh();
        };
        Apply.Click += (_, _) =>
        {
            if (Saved.SelectedItem is not FormPreset preset || form == null || main.Form != form) return;
            Feedback.Text = form.ApplyPreset(preset);
            if (Feedback.Text == null) Close();
            else ShowPreview();
        };

        void AddBlock(string prefix)
        {
            if (Draft.DataContext is not PresetDraft draft || draft.AddBlock(prefix) is not { } block) return;
            Scope.SelectedItem = block;
            Scope.ScrollIntoView(block);
        }

        void ShowFields()
        {
            SectionActions.IsEnabled = Scope.SelectedItem is PresetScope;
            Fields.ItemsSource = (Scope.SelectedItem as PresetScope)?.Choices;
            FieldScroll.Offset = default;
        }

        void Refresh(string? name = null)
        {
            Search.Text = "";
            SetFilter(CategoryFilter, "All categories", store.Items.Select(p => p.Category));
            SetFilter(SectionFilter, "All sections", store.Items.SelectMany(p => p.Groups).Select(g => g.Section));
            Filter();
            if (name != null) Saved.SelectedItem = store.Items.First(p => p.Name == name);
            ShowPreview();
        }

        void Filter()
        {
            string? category = CategoryFilter.SelectedIndex > 0 ? (string?)CategoryFilter.SelectedItem : null;
            string? section = SectionFilter.SelectedIndex > 0 ? (string?)SectionFilter.SelectedItem : null;
            var previous = Saved.SelectedItem as FormPreset;
            var matches = store.Items.Where(p => p.Matches(category, section, Search.Text)).OrderBy(p => p.Name).ToList();
            Saved.ItemsSource = matches;
            Saved.SelectedItem = previous != null && matches.Contains(previous) ? previous : matches.FirstOrDefault();
            ShowPreview();
        }

        void ShowPreview()
        {
            var preset = Saved.SelectedItem as FormPreset;
            var changes = preset == null ? [] : form?.PreviewPreset(preset) ?? preset.Groups.SelectMany(g =>
                g.Fields.Select(p => new PresetChange(g, p, null, null))).ToList();
            Preview.ItemsSource = changes;
            NewName.Text = preset?.Name;
            NewCategory.Text = preset?.Category;
            Empty.Text = store.Items.Count == 0 ? "No presets yet. Choose Save as preset to create one." : "No matching presets.";
            Empty.IsVisible = preset == null;
            Manage.IsVisible = preset != null;
            Destination.Text = form == null ? "Open a form to apply a preset." : $"Destination: {form.BlockPath ?? form.FileName}";
            Apply.IsEnabled = form != null && changes.Any(c => c.Changes);
        }
    }

    private static void SetFilter(ComboBox filter, string title, IEnumerable<string> values)
    {
        filter.ItemsSource = values.Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order().Prepend(title).ToList();
        filter.SelectedIndex = 0;
    }

    private void Dismiss(object? sender, RoutedEventArgs e) => Close();
}
