using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class HeuristicReviewDialog : Window
{
    public HeuristicReviewDialog() => InitializeComponent();

    internal HeuristicReviewDialog(MainViewModel main, GameEntry[] source, int[] selected,
        bool effective, bool shadows, string? scope) : this()
    {
        ScopeLabel.Text = $"{scope} ({source.Length}) · {(effective ? "Effective" : "Authored")} values · " +
            (shadows ? "Includes shadows" : "Winners only") + " · Choose themes of the same format.";
        var themes = main.EntryThemes.ToArray();
        bool pair = selected.Distinct().Count(i => i >= 0) >= 2;
        var choices = themes.Select((theme, index) =>
        {
            var choice = new CheckBox
            {
                Content = new TextBlock { Text = theme.ToString() },
                IsChecked = !pair || selected.Contains(index),
                Margin = new Thickness(0, 0, 12, 0)
            };
            AutomationProperties.SetName(choice, theme.ToString());
            return choice;
        }).ToArray();
        ReviewField[] fields = [];
        int version = 0;
        void Clear()
        {
            version++;
            fields = [];
            Results.ItemsSource = null;
            Details.Text = "";
            Summary.Text = "Run Review to apply the new selection.";
            Analyze.IsEnabled = true;
        }
        foreach (var choice in choices)
        {
            Themes.Children.Add(choice);
            choice.IsCheckedChanged += (_, _) => Clear();
        }
        foreach (var input in new[] { Samples, Coverage, Groups, Variation, Dominance })
            input.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) Clear(); };

        void Filter()
        {
            string text = Search.Text ?? "";
            Results.ItemsSource = fields.Where(f => f.Field.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                f.Finding.Contains(text, StringComparison.OrdinalIgnoreCase)).ToArray();
            Results.SelectedIndex = Results.ItemCount == 0 ? -1 : 0;
        }

        async Task Refresh()
        {
            Clear();
            int pending = version;
            var active = themes.Where((_, i) => choices[i].IsChecked == true).ToArray();
            if (!int.TryParse(Samples.Text, out int samples) || !int.TryParse(Groups.Text, out int groups) ||
                !double.TryParse(Coverage.Text, out double coverage) || !double.TryParse(Variation.Text, out double variation) ||
                !double.TryParse(Dominance.Text, out double dominance))
            {
                Summary.Text = "Enter numeric thresholds with whole counts.";
                return;
            }
            if (active.Length < 2)
            {
                Summary.Text = "Select at least two themes. You can define more themes in the editor.";
                return;
            }
            Analyze.IsEnabled = false;
            Summary.Text = "Comparing themes…";
            try
            {
                var limits = new ReviewThresholds(samples, coverage / 100, groups, variation / 100, dominance / 100);
                var profiles = main.Settings.PowerProfiles.ToDictionary(p => p.Key, p => p.Value);
                var enums = main.ReportEnums;
                var result = await Task.Run(() => HeuristicReview.Create(main.Templates, enums, source, active, limits,
                    effective, shadows, profiles));
                if (pending != version) return;
                fields = result.Fields;
                Summary.Text = result.Summary;
                Filter();
            }
            catch (Exception ex) { if (pending == version) Summary.Text = ex.Message; }
            finally { if (pending == version) Analyze.IsEnabled = true; }
        }

        Results.SelectionChanged += (_, _) =>
        {
            Details.Text = (Results.SelectedItem as ReviewField)?.Details;
            DetailScroll.ScrollToHome();
        };
        Search.TextChanged += (_, _) => Filter();
        Analyze.Click += async (_, _) => await Refresh();
        Dismiss.Click += (_, _) => Close();
        Closed += (_, _) => version++;
        Opened += async (_, _) => { (choices.FirstOrDefault() as Control ?? Samples).Focus(); await Refresh(); };
    }
}
