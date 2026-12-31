using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class StatisticsDialog : Window
{
    public StatisticsDialog() => InitializeComponent();

    internal StatisticsDialog(MainViewModel main, GameEntry[] selected) : this()
    {
        var themes = main.EntryThemes;
        First.ItemsSource = themes.Select(t => t.ToString()).Prepend("All entries").ToArray();
        Second.ItemsSource = themes.Select(t => t.ToString()).Prepend("No comparison").ToArray();
        First.SelectedIndex = Second.SelectedIndex = 0;
        if (selected.Length > 1) SourceRange.SelectedIndex = 1;
        StatisticsReport? report = null;
        StatisticsReport? displayed = null;
        int version = 0;

        void Filter()
        {
            displayed = report == null ? null : report with
            {
                Fields = report.Fields.Where(f => f.Field.Contains(Search.Text ?? "", StringComparison.OrdinalIgnoreCase)).ToArray()
            };
            Csv.IsEnabled = Json.IsEnabled = displayed != null;
            Fields.ItemsSource = displayed?.Fields;
            Fields.SelectedIndex = displayed?.Fields.Length > 0 ? 0 : -1;
            Status.Text = displayed?.Fields.Length == 0 ? "No matching fields." : "";
        }

        void Invalidate()
        {
            version++;
            report = null;
            Filter();
            Summary.Text = "Refresh to apply the new selection.";
            LeftTitle.Text = RightTitle.Text = CombinedTitle.Text = "";
            RunReport.IsEnabled = true;
        }

        GameEntry[] Selection() => SourceRange.SelectedIndex switch
        {
            1 => selected,
            2 => main.ProfileEntries,
            _ => main.Rows.Select(r => r.Entry).ToArray()
        };

        Review.Click += async (_, _) =>
        {
            if (SourceRange.SelectedItem is not ComboBoxItem range) { Status.Text = "Choose a report selection."; return; }
            try
            {
                var chosen = new[] { First.SelectedIndex - 1, Second.SelectedIndex - 1 };
                await new HeuristicReviewDialog(main, Selection(), chosen, Effective.IsChecked == true,
                    Shadows.IsChecked == true, range.Content?.ToString()).ShowDialog(this);
            }
            catch (Exception ex) { Status.Text = ex.Message; }
        };

        async Task Refresh()
        {
            Invalidate();
            int pending = version;
            RunReport.IsEnabled = false;
            Summary.Text = "Computing distributions...";
            try
            {
                if (SourceRange.SelectedItem is not ComboBoxItem range) { Summary.Text = "Choose a report selection."; return; }
                var source = Selection();
                string selection = $"{range.Content} ({source.Length})";
                var a = themes.ElementAtOrDefault(First.SelectedIndex - 1);
                var b = themes.ElementAtOrDefault(Second.SelectedIndex - 1);
                bool effective = Effective.IsChecked == true, shadows = Shadows.IsChecked == true;
                var enums = main.ReportEnums;
                var result = await Task.Run(() => StatisticsReport.Create(main.Templates, enums, source, selection, a, b, effective, shadows));
                if (pending != version) return;
                report = result;
                Summary.Text = $"{result.Selection} · {result.Mode} · {result.Counting}";
                LeftTitle.Text = $"{result.LeftName} ({result.LeftCount})";
                RightTitle.Text = $"{result.RightName} ({result.RightCount})";
                CombinedTitle.Text = $"Combined ({result.CombinedCount})";
                Filter();
            }
            catch (Exception ex) { if (pending == version) Summary.Text = ex.Message; }
            finally { if (pending == version) RunReport.IsEnabled = true; }
        }

        async Task Export(bool json)
        {
            if (displayed == null) return;
            try
            {
                if (await EditorExchange.Save(this, "field-statistics", json ? "json" : "csv", json ? displayed.Json() : displayed.Csv()))
                    Status.Text = "Report exported.";
            }
            catch (Exception ex) { Status.Text = ex.Message; }
        }

        Fields.SelectionChanged += (_, _) =>
        {
            var field = Fields.SelectedItem as ReportField;
            LeftDetails.Content = field?.Left;
            RightDetails.Content = field?.Right;
            CombinedDetails.Content = field?.Combined;
        };
        foreach (var choice in new[] { First, Second, SourceRange }) choice.SelectionChanged += (_, _) => Invalidate();
        Effective.IsCheckedChanged += (_, _) => Invalidate();
        Shadows.IsCheckedChanged += (_, _) => Invalidate();
        Search.TextChanged += (_, _) => Filter();
        RunReport.Click += async (_, _) => await Refresh();
        Csv.Click += async (_, _) => await Export(false);
        Json.Click += async (_, _) => await Export(true);
        Dismiss.Click += (_, _) => Close();
        Closed += (_, _) => version++;
        Opened += async (_, _) => { SourceRange.Focus(); await Refresh(); };
    }
}
