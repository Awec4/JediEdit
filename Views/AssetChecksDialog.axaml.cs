using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class AssetChecksDialog : Window
{
    private readonly GameProfile _profile = null!;
    private readonly FileSizeLimits _limits = FileSizeLimits.Default;
    private readonly TemplateService _templates = null!;
    private readonly ModelPreviewViewModel _models = new();
    private bool _closed;
    private readonly List<Func<PackageChoice>> _choices = [];
    private WinnerPins? _pins;
    private List<PinCheck> _checks = [];
    private ConflictSearch? _search;

    public AssetChecksDialog() => InitializeComponent();

    internal AssetChecksDialog(MainViewModel main, bool search, WinnerPins? pins = null) : this()
    {
        _pins = pins;
        _profile = main.GridProfile!;
        _limits = main.Settings.FileLimits;
        _templates = main.Templates;
        Title = search ? "Conflict search" : "Check pinned assets";
        var targets = new List<WinnerTarget>();
        if (main.SelectedRow?.Entry is { } entry) targets.Add(WinnerTarget.From(entry, _profile.Settings));
        if (main.ModelPreview.Path is { Length: > 0 } path) targets.Add(new(path, Model: true));
        Target.ItemsSource = targets;
        Target.SelectedIndex = targets.Count > 0 ? 0 : -1;
        PinButton.IsEnabled = targets.Count > 0;
        Pins.IsVisible = !search;
        Setup.IsVisible = search;
        ModelArea.DataContext = _models;
        Closed += (_, _) =>
        {
            _closed = true;
            _models.SetContext(null, null, active: false);
        };
        if (!search)
        {
            Opened += async (_, _) => await RunAsync(RefreshPins);
            return;
        }
        Status.Text = "Start with the full profile. Choose a grid entry or a Preview model above to follow it through the search.";
        foreach (var archive in _profile.Settings.Pk3Paths)
        {
            var always = new CheckBox { Content = "Always" };
            var group = new TextBox { PlaceholderText = "Optional group", Width = 160 };
            AutomationProperties.SetName(always, "Always load " + archive);
            AutomationProperties.SetName(group, "Group for " + archive);
            always.IsCheckedChanged += (_, _) => group.IsEnabled = always.IsChecked != true;
            var row = new DockPanel { Children = { always, group, new TextBlock
                { Text = archive, Margin = new(10, 6), TextWrapping = Avalonia.Media.TextWrapping.Wrap } } };
            Packages.Children.Add(row);
            _choices.Add(() => new(archive, always.IsChecked == true, group.Text ?? ""));
        }
    }

    private async Task RunAsync(Func<Task> work)
    {
        Body.IsEnabled = false;
        Status.Text = "Checking…";
        try { await work(); }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally { Body.IsEnabled = true; }
    }

    private async Task RefreshPins()
    {
        _pins ??= new WinnerPins(_profile.Settings.Id);
        _checks = await Task.Run(() => _pins.Check(_profile, _templates));
        Results.ItemsSource = _checks;
        Status.Text = _checks.Count == 0 ? "Select a grid entry or model in Preview, then pin its winner here." :
            "Review the loaded profile. Accepting a removed asset unpins it. Failed checks keep their previous state.";
    }

    private async void OnCheck(object? sender, RoutedEventArgs e) => await RunAsync(RefreshPins);
    private async void OnPin(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        if (Target.SelectedItem is not WinnerTarget target || _pins == null) throw new InvalidOperationException("No target available.");
        if (_checks.Any(c => c.Original.Target == target)) throw new InvalidOperationException("Already pinned. Review changes below.");
        var state = await Task.Run(() => target.Inspect(_profile, _templates)) ?? throw new InvalidOperationException("Asset not found.");
        if (_closed) return;
        _pins.Accept([new(new(target, state), state)]);
        await RefreshPins();
    });

    private async void OnAccept(object? sender, RoutedEventArgs e) => await Update(false, false);
    private async void OnAcceptAll(object? sender, RoutedEventArgs e) => await Update(true, false);
    private async void OnRemove(object? sender, RoutedEventArgs e) => await Update(false, true);
    private Task Update(bool all, bool remove) => RunAsync(async () =>
    {
        if (all) _pins?.Accept(_checks);
        else if (Results.SelectedItem is PinCheck check)
            _pins?.Accept([remove ? new(check.Original, null) : check]);
        else throw new InvalidOperationException("Select a pinned asset first.");
        await RefreshPins();
    });

    private async void OnStart(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        if (_choices.Count == 0) throw new InvalidOperationException("Open packages in this profile first.");
        _search = new(_profile, _choices.Select(read => read()).ToArray());
        Target.IsEnabled = Setup.IsVisible = false;
        Trial.IsVisible = true;
        await ShowTrial();
    });

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
    private async void OnBack(object? sender, RoutedEventArgs e) => await Step(null);
    private async void OnGood(object? sender, RoutedEventArgs e) => await Step(Verdict.Good);
    private async void OnBad(object? sender, RoutedEventArgs e) => await Step(Verdict.Bad);
    private async void OnUnknown(object? sender, RoutedEventArgs e) => await Step(Verdict.Unknown);
    private Task Step(Verdict? answer) => RunAsync(async () =>
    {
        if (answer == null) _search!.Back();
        else _search!.Answer(answer.Value);
        await ShowTrial();
    });

    private async Task ShowTrial()
    {
        var search = _search!;
        Back.IsEnabled = search.CanGoBack;
        Answers.IsVisible = !search.Finished;
        Paths.Text = string.Join(Environment.NewLine, search.Current.Concat(_profile.Settings.LoosePaths).DefaultIfEmpty("(No files)"));
        ModelArea.IsVisible = Player.IsVisible = false;
        _models.SetContext(null, null, active: false);
        var trial = await Task.Run(() =>
        {
            var profile = search.Load(_profile.Settings, out var failures, _limits);
            return (profile, failures);
        });
        if (_closed) return;
        Status.Text = !search.Finished ? "Test the listed files together in the game, then rate this subset." :
            !search.Found ? "The full profile was not confirmed bad. Use Back to revise." :
            $"Smallest failing set found · {search.Current.Length} packages." + (search.Uncertain ? " Some trials were inconclusive." : "");
        if (trial.failures.Count > 0) Status.Text += " Load problem · " + trial.failures[0];
        if (Target.SelectedItem is not WinnerTarget target) return;
        var entry = target.Model ? null : target.Entry(trial.profile);
        if (!target.Model && entry == null) { Status.Text += " Selected entry absent."; return; }
        var preview = new SelectionPreviewViewModel(_models) { TabActive = true };
        preview.SetContext(trial.profile, entry);
        if (target.Model) preview.OpenModel(target.Path);
        Player.IsVisible = preview.ShowPlayer;
        ModelArea.IsVisible = preview.ShowModels;
        Player.Preview = preview.Content;
        if (entry != null) Status.Text += " " + entry.File.OriginDescription;
    }
}
