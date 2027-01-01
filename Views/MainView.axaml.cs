using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Avalonia.Threading;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class MainView : UserControl
{
    private MainViewModel? _vm;

    public MainView()
    {
        InitializeComponent();
        BlankPresets.Click += async (_, _) =>
        {
            if (_vm != null && TopLevel.GetTopLevel(this) is Window owner)
                await new PresetDialog(_vm, null).ShowDialog(owner);
        };
        ConfigureMd3Playback();
        ModelArea.SizeChanged += (_, e) =>
        {
            double height = e.NewSize.Height;
            ModelControls.MaxHeight = System.Math.Clamp(height - 300, height * .34, height * .5);
            CameraHint.IsVisible = height >= 500;
            UpdateModelOptions();
        };
        ModelOptions.IsCheckedChanged += (_, _) => UpdateModelOptions();
        ModelViewport.PropertyChanged += (_, e) =>
        {
            if (e.Property == PreviewViewport.ModelProperty) UpdateModelOptions();
        };
        ModelViewport.StatusChanged += status => ModelBackend.Text = status;
        ModelRenderer.ItemsSource = System.Enum.GetValues<GameRenderer>();
        ModelRenderer.SelectedItem = ModelViewport.Target;
        ModelRenderer.SelectionChanged += (_, _) =>
        {
            if (ModelRenderer.SelectedItem is not GameRenderer target) return;
            ModelViewport.Target = target;
            if (_vm != null) _vm.ModelPreview.Target = target;
        };
        // Bubbling lets an open dropdown or menu consume Escape first.
        AddHandler(KeyDownEvent, OnRelatedEscape, RoutingStrategies.Bubble);
        // The raw editor consumes Alt+Left as word navigation while bubbling,
        // so the diagnostic return shortcut is claimed on the way down.
        AddHandler(KeyDownEvent, OnReturnShortcut, RoutingStrategies.Tunnel);
        // Rebuilding the pane rows while the tab is shown replaces containers
        // made while it was hidden; those can keep a stale disabled state
        // from a jump command that was executing at the time (AUD-01).
        // Lists inside the tabs raise the same event.
        EditorTabs.SelectionChanged += (_, e) =>
        {
            if (e.Source == EditorTabs && EditorTabs.SelectedItem == DiagnosticsTab) _vm?.ShowDiagnosticsPane();
        };
        DataContextChanged += (_, _) => HookViewModel();
        HookViewModel();
    }

    /// <summary>In a short pane the controls would leave the model a narrow strip, so they
    /// wait behind Options. Without a model they stay, because they hold the loading and error text.</summary>
    private void UpdateModelOptions()
    {
        const double roomForControls = 560;
        bool focused = ModelControls.IsKeyboardFocusWithin;
        ModelOptions.IsVisible = ModelViewport.Model != null && ModelArea.Bounds.Height < roomForControls;
        ModelControls.IsVisible = !ModelOptions.IsVisible || ModelOptions.IsChecked == true;
        // Hiding the focused control would drop keyboard focus altogether.
        if (focused && !ModelControls.IsVisible) ModelOptions.Focus();
        ModelWarnings.MaxHeight = System.Math.Min(108, ModelArea.Bounds.Height * (ModelControls.IsVisible ? .1 : .2));
    }

    private void ReplayModelEffects(object? sender, RoutedEventArgs e) => ModelViewport.ReplayEffects();

    private void ConfigureMd3Playback()
    {
        var timeline = ModelViewport.Timeline;
        bool updating = false;
        ModelPreviewScene? scene = null;
        ClipPicker.SelectionChanged += (_, _) =>
        {
            if (updating || timeline.Queued || scene == null || ClipPicker.SelectedItem is not string name) return;
            var clip = scene.Clips.FirstOrDefault(c => c.Name == name);
            if (clip == null || clip == timeline.Clip) return;
            timeline.Reset(scene.FrameCount, clip);
            string repeat = clip.LoopFrames switch
            {
                -1 => "once",
                0 => "full loop",
                _ => $"loop last {clip.LoopFrames} frames"
            };
            ClipDetails.Text = $"{clip.Name} · GLA {clip.Start}–{clip.Start + clip.Count - 1} · {clip.Fps} fps · default {repeat}";
            ModelViewport.RefreshTimeline();
        };
        RawFrames.Click += (_, _) =>
        {
            ClipPicker.Text = "";
            timeline.Reset(scene?.FrameCount ?? 0);
            ModelViewport.RefreshTimeline();
        };

        ModelViewport.TimelineChanged += () =>
        {
            updating = true;
            try
            {
                if (!ReferenceEquals(scene, ModelViewport.Model))
                {
                    scene = ModelViewport.Model;
                    ClipPicker.ItemsSource = scene?.Clips.Select(c => c.Name).ToArray();
                    ClipPicker.Text = timeline.Clip?.Name ?? "";
                    ClipBrowser.IsVisible = scene?.Clips.IsEmpty == false;
                }
                ClipPicker.IsEnabled = RawFrames.IsEnabled = Md3Loop.IsEnabled = ForceWrap.IsEnabled = !timeline.Queued;
                if (timeline.Queued) ClipDetails.Text = $"Queue · {timeline.Clip?.Name} · {timeline.Rate} fps";
                Md3Loop.IsChecked = timeline.Loop;
                ForceWrap.IsChecked = timeline.ForceWrap;
                Md3Play.IsEnabled = timeline.Count > 1;
                ClipDetails.IsVisible = timeline.Clip != null;
                Md3Slider.Maximum = System.Math.Max(0, timeline.Count - 1);
                Md3Slider.Value = System.Math.Min(Md3Slider.Maximum, timeline.Frame);
                Md3Frame.Text = $"Frame {(int)timeline.Frame + 1} / {timeline.Count}";
                Md3Play.Content = timeline.IsPlaying ? "Pause" : "Play";
            }
            finally { updating = false; }
        };

        void Seek(double frame)
        {
            timeline.Seek(frame);
            ModelViewport.RefreshTimeline();
        }

        Md3Slider.ValueChanged += (_, _) => { if (!updating) Seek(Md3Slider.Value); };
        Md3First.Click += (_, _) => Seek(0);
        Md3Previous.Click += (_, _) => { timeline.Step(-1); ModelViewport.RefreshTimeline(); };
        Md3Play.Click += (_, _) => { timeline.Toggle(); ModelViewport.RefreshTimeline(); };
        Md3Next.Click += (_, _) => { timeline.Step(1); ModelViewport.RefreshTimeline(); };
        Md3Last.Click += (_, _) => Seek(timeline.Count - 1);
        Md3Loop.IsCheckedChanged += (_, _) =>
        {
            if (updating) return;
            timeline.Loop = Md3Loop.IsChecked == true;
            ModelViewport.RefreshTimeline();
        };
        InterpolatePose.IsCheckedChanged += (_, _) =>
        {
            timeline.Interpolate = InterpolatePose.IsChecked == true;
            ModelViewport.RefreshTimeline();
        };
        ForceWrap.IsCheckedChanged += (_, _) =>
        {
            if (updating) return;
            timeline.ForceWrap = ForceWrap.IsChecked == true;
            ModelViewport.RefreshTimeline();
        };
        int?[] fps = [null, 15, 20, 40];
        PoseFps.ItemsSource = new[] { "Authored FPS", "15 FPS", "20 FPS", "40 FPS" };
        PoseFps.SelectedIndex = 0;
        PoseFps.SelectionChanged += (_, _) =>
        {
            if (PoseFps.SelectedIndex < 0) return;
            timeline.FpsOverride = fps[PoseFps.SelectedIndex];
            ModelViewport.RefreshTimeline();
        };
        double[] rates = [0.25, 0.5, 1, 1.5, 2, 4];
        Md3Speed.ItemsSource = System.Array.ConvertAll(rates, rate => $"{rate}×");
        Md3Speed.SelectedIndex = 2;
        Md3Speed.SelectionChanged += (_, _) =>
        {
            if (Md3Speed.SelectedIndex < 0) return;
            timeline.Speed = rates[Md3Speed.SelectedIndex];
            ModelViewport.RefreshTimeline();
        };
    }

    public bool IsFileListFocused => FileList.IsKeyboardFocusWithin;
    public bool IsEditorFocused => EditorTabs.IsKeyboardFocusWithin;

    public async Task FocusFilterAsync()
    {
        if (_vm is { IsShowingRelated: true }) await _vm.ClearRelatedAsync();
        FileList.UpdateLayout();
        FileList.FocusFilter();
    }

    public void FocusFileList() => FileList.FocusList();

    public void FocusEditor() => (EditorTabs.SelectedItem as TabItem)?.Focus(NavigationMethod.Tab);

    public void ShowTab(ShortcutAction action)
    {
        var tab = action switch
        {
            ShortcutAction.FormTab => FormTab,
            ShortcutAction.RawTab => RawTab,
            ShortcutAction.PreviewTab => PreviewTab,
            ShortcutAction.DiagnosticsTab => DiagnosticsTab,
            ShortcutAction.ReferencesTab => ReferencesTab,
            _ => DuplicatesTab
        };
        // Moving focus first commits the field being left, which can hide a tab.
        if (tab.IsVisible) tab.Focus(NavigationMethod.Tab);
        if (tab.IsVisible) EditorTabs.SelectedItem = tab;
        else _vm?.ShowTransientStatus($"The {tab.Header} tab is not available for this file.");
    }

    private async void EditVehicle(object? sender, RoutedEventArgs e)
    {
        if (_vm == null || TopLevel.GetTopLevel(ModelViewport) is not Window owner || sender is not Button button) return;
        button.IsEnabled = false;
        try
        {
            var edit = await _vm.ModelPreview.OpenEditorAsync();
            await new VehicleEditorWindow { DataContext = new VehicleEditorViewModel(edit) }.ShowDialog(owner);
        }
        catch (System.Exception ex)
        {
            await new ConfirmDialog { Title = "Cannot edit vehicle", Message = ex.Message, IsNotice = true }.ShowDialog(owner);
        }
        finally { button.IsEnabled = true; }
    }

    private PreviewWindow? _previewWindow;

    private void OnOpenPreviewWindow(object? sender, RoutedEventArgs e)
    {
        if (_vm == null || TopLevel.GetTopLevel(this) is not Window owner) return;
        if (_previewWindow != null)
        {
            _previewWindow.Activate();
            return;
        }

        _previewWindow = new PreviewWindow(_vm.SelectionPreview, ModelArea, ModelHost, ModelViewport);
        _previewWindow.Closed += (_, _) => _previewWindow = null;
        _previewWindow.Show(owner);
    }

    private ProfileDiagnosticsWindow? _profileDiagnosticsWindow;

    /// <summary>Opens the problems of every file, or brings their window to the front.</summary>
    public ProfileDiagnosticsWindow? ShowProfileDiagnostics(bool focusFilter = true)
    {
        if (_vm == null || TopLevel.GetTopLevel(this) is not Window owner) return null;
        if (_profileDiagnosticsWindow is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return open;
        }

        var window = new ProfileDiagnosticsWindow(_vm) { FocusFilterOnOpen = focusFilter };
        _profileDiagnosticsWindow = window;
        window.Closed += (_, _) => _profileDiagnosticsWindow = null;
        window.Show(owner);
        return window;
    }

    private void ResetModelCamera(object? sender, RoutedEventArgs e) => ModelViewport.ResetCamera();

    private void OnShowDuplicates(object? sender, RoutedEventArgs e) => _vm?.ShowAllDuplicates();

    private void OnReturnShortcut(object? sender, KeyEventArgs e)
    {
        // Without a jump to return from, the key stays with the focused text box.
        if (_vm is not { IsBusy: false, HasDiagnosticReturn: true }) return;
        var shortcut = Shortcuts.All.FirstOrDefault(s => s.Action == ShortcutAction.ReturnToDiagnostics);
        if (shortcut == null || !shortcut.Matches(e)) return;
        e.Handled = true;
        ReturnToDiagnostics();
    }

    private async void OnRelatedEscape(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _vm is { IsShowingRelated: true, IsBusy: false })
        {
            e.Handled = true;
            await _vm.ClearRelatedAsync();
        }
    }

    private async void OnAssetRequested(AssetSource source)
    {
        if (_vm != null && TopLevel.GetTopLevel(this) is Window owner)
            await AssetBrowserDialog.OpenAsync(_vm, owner, source);
    }

    private void OnAssetOpened(AssetTarget target)
    {
        if (_vm is not { } vm) return;
        var tab = target.File == null ? PreviewTab : vm.Form != null ? FormTab : RawTab;
        EditorTabs.SelectedItem = tab;
        // The closed dialog first gives focus back to where it was opened from.
        Dispatcher.UIThread.Post(() =>
        {
            if (tab == RawTab && vm.IsRawEditable) RawEditor.FocusText();
            else tab.Focus(NavigationMethod.Tab);
        }, DispatcherPriority.Background);
    }

    private void HookViewModel()
    {
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
            _vm.AssetRequested -= OnAssetRequested;
            _vm.AssetOpened -= OnAssetOpened;
            _vm.DiagnosticNavigationRequested -= OnDiagnosticNavigationRequested;
            _vm.ReferenceNavigationRequested -= OnReferenceNavigation;
            _vm.PreviewNavigationRequested -= OnPreviewNavigation;
        }

        _vm = DataContext as MainViewModel;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnViewModelPropertyChanged;
            _vm.AssetRequested += OnAssetRequested;
            _vm.AssetOpened += OnAssetOpened;
            _vm.DiagnosticNavigationRequested += OnDiagnosticNavigationRequested;
            _vm.ReferenceNavigationRequested += OnReferenceNavigation;
            _vm.PreviewNavigationRequested += OnPreviewNavigation;
            SelectionPane.Navigation = _vm.SelectionPreview;
            _vm.ModelPreview.Target = ModelViewport.Target;
        }
    }

    private async void PreviousReference(object? sender, RoutedEventArgs e)
    {
        if (_vm != null) await _vm.NavigateReferenceAsync(-1);
    }

    private async void NextReference(object? sender, RoutedEventArgs e)
    {
        if (_vm != null) await _vm.NavigateReferenceAsync(1);
    }

    private async void BackToReferences(object? sender, RoutedEventArgs e)
    {
        if (_vm != null) await _vm.BackToReferencesAsync();
    }

    private void OnPreviewNavigation(bool raw)
    {
        if (TopLevel.GetTopLevel(this) is Window owner) owner.Activate();
        if (raw) ShowRawSelection();
        else
        {
            EditorTabs.SelectedItem = FormTab;
            FormTab.Focus(NavigationMethod.Tab);
        }
    }

    private void OnReferenceNavigation(bool back, FieldViewModel? field)
    {
        if (back)
        {
            EditorTabs.SelectedItem = ReferencesTab;
            ReferencesTab.Focus(NavigationMethod.Tab);
        }
        else if (field != null && FormTab.IsVisible && _vm?.Form is { } form)
        {
            EditorTabs.SelectedItem = FormTab;
            var tab = form.SelectedTab;
            Dispatcher.UIThread.Post(() =>
            {
                if (_vm?.Form != form || form.SelectedTab != tab || EditorTabs.SelectedItem != FormTab ||
                    form.HasPendingEdits || form.HasRejectedValue) return;
                var pane = this.GetVisualDescendants().OfType<EntryFormPane>().FirstOrDefault();
                if (pane?.FocusField(field, editorOnly: true) != true) ShowRawSelection();
            }, DispatcherPriority.Background);
        }
        else ShowRawSelection();
    }

    private void ShowRawSelection()
    {
        if (RawTab.IsVisible) EditorTabs.SelectedItem = RawTab;
        Dispatcher.UIThread.Post(RawEditor.FocusText, DispatcherPriority.Background);
    }

    /// <summary>After a diagnostic jump (EDIT-02) show the form field or the
    /// raw occurrence and move focus there once the tab is attached.</summary>
    private void OnDiagnosticNavigationRequested(DiagnosticJumpKind kind, FieldViewModel? field)
    {
        // The jump can come from the profile diagnostics window.
        if (TopLevel.GetTopLevel(this) is Window { IsActive: false } owner) owner.Activate();
        if (kind == DiagnosticJumpKind.FormField && field != null)
        {
            if (FormTab.IsVisible) EditorTabs.SelectedItem = FormTab;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                this.GetVisualDescendants().OfType<EntryFormPane>().FirstOrDefault()?.FocusField(field);
            }, Avalonia.Threading.DispatcherPriority.Background);
        }
        else if (kind == DiagnosticJumpKind.RawText)
        {
            ShowRawSelection();
        }
    }

    /// <summary>Alt+Left: back to the location button the user jumped from, in the
    /// Diagnostics tab (EDIT-02) or the profile diagnostics window (AUD-01).</summary>
    public void ReturnToDiagnostics()
    {
        if (_vm is not { } vm || !vm.TakeDiagnosticReturn(out var issue, out var profile) || issue == null)
        {
            _vm?.ShowTransientStatus("No diagnostic to return to.");
            return;
        }

        if (profile != null)
        {
            ReturnToProfileDiagnostics(vm, profile);
            return;
        }

        // Moving focus first commits the field being left, which can resolve the
        // issue and hide the tab.
        if (DiagnosticsTab.IsVisible) DiagnosticsTab.Focus(NavigationMethod.Tab);
        if (DiagnosticsTab.IsVisible) EditorTabs.SelectedItem = DiagnosticsTab;
        FocusWhenReady(() => DiagnosticsTab.IsVisible, () => Diagnostics.FocusIssue(issue), () =>
        {
            FocusEditor();
            vm.ShowTransientStatus($"{issue.Location} is no longer reported.");
        });
    }

    private void ReturnToProfileDiagnostics(MainViewModel vm, ProfileDiagnosticIssue profile)
    {
        // Commit the field being left first. If that fixed the issue, stay in the editor.
        FocusEditor();
        vm.CommitPendingEditorEdits();
        if (!vm.IsStillReported(profile))
        {
            vm.ShowTransientStatus($"{profile.Issue.Location} is no longer reported.");
            return;
        }

        if (ShowProfileDiagnostics(focusFilter: false) is not { } window) return;
        // Unlike a hidden tab, a window that is not ready yet is worth another try.
        FocusWhenReady(() => true, () => window.FocusIssue(profile), () =>
        {
            // Closed again, or shown but unable to take focus: the filters are not the cause.
            if (window.IsVisible && !window.Lists(profile))
                vm.ShowTransientStatus($"{profile.Issue.Location} is hidden by the filters of the profile diagnostics.");
        });
    }

    /// <summary>Retries a few times, because a tab or window that was just shown may not
    /// have created its rows yet.</summary>
    private static void FocusWhenReady(System.Func<bool> isShown, System.Func<bool> focus, System.Action failed)
    {
        int attempts = 0;
        Dispatcher.UIThread.Post(Try, DispatcherPriority.Background);
        return;

        void Try()
        {
            if (isShown())
            {
                if (focus()) return;
                if (attempts++ < 5)
                {
                    Dispatcher.UIThread.Post(Try, DispatcherPriority.Background);
                    return;
                }
            }

            failed();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ShowFormTab) ||
            e.PropertyName == nameof(MainViewModel.ShowDiagnosticsTab) ||
            e.PropertyName == nameof(MainViewModel.ShowDuplicatesTab) ||
            e.PropertyName == nameof(MainViewModel.ShowReferencesTab))
        {
            Dispatcher.UIThread.Post(EnsureVisibleTabSelected, DispatcherPriority.Background);
        }
    }

    private void EnsureVisibleTabSelected()
    {
        if (EditorTabs.SelectedItem is TabItem selected && selected.IsVisible)
        {
            return;
        }

        if (RawTab.IsVisible)
        {
            EditorTabs.SelectedItem = RawTab;
        }
        else if (FormTab.IsVisible)
        {
            EditorTabs.SelectedItem = FormTab;
        }
    }
}
