using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JediEdit;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using JediEdit.Views;

if (args.FirstOrDefault() == "--model") return await ModelShot.RunAsync(args);

string[] tabs = ["form", "raw", "preview", "diagnostics", "duplicates", "references"];
string[] windows = ["window", "compare", "settings", "theme-editor", "shortcuts", "profile-diagnostics", "presets"];

if (args.Length < 7 || !int.TryParse(args[3], out int width) || !int.TryParse(args[4], out int height))
{
    Console.Error.WriteLine("Expected repo root, output directory, theme, width, height, views, files. " +
        "Use tools/screenshot.ps1.");
    return 2;
}

string root = args[0], output = args[1], theme = args[2];
string row = Environment.GetEnvironmentVariable("JEDIEDIT_SHOT_ROW") ?? "";
string section = Environment.GetEnvironmentVariable("JEDIEDIT_SHOT_SECTION") ?? "";
string[] views = args[5].ToLowerInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries);
bool reduced = args[6] == "--reduce-decoration";
string[] files = args[(reduced ? 7 : 6)..];
if (views.FirstOrDefault(v => !tabs.Contains(v) && !windows.Contains(v)) is { } unknown)
    return Fail($"Unknown view '{unknown}'. Use {string.Join(", ", tabs.Concat(windows))}.", 2);
if (ThemeManager.All.All(t => !t.Id.Equals(theme, StringComparison.OrdinalIgnoreCase)))
    return Fail($"Unknown theme '{theme}'. Use {string.Join(", ", ThemeManager.All.Select(t => t.Id))}.", 2);

int exitCode;
try
{
    var session = HeadlessUnitTestSession.StartNew(typeof(ScreenshotApp));
    exitCode = await session.Dispatch(CaptureAsync, CancellationToken.None);
}
catch (Exception ex)
{
    exitCode = Fail(ex.ToString(), 1);
}

// The headless session keeps a foreground thread.
Environment.Exit(exitCode);
return exitCode;

async Task<int> CaptureAsync()
{
    if (ThemeManager.Apply(Application.Current!, theme, reduced) is { } error)
        return Fail(error, 1);
    var profile = new GameProfile(new ProfileSettings { Name = "Screenshots" });
    var service = new FileService();
    var pk3s = files.Where(f => f.EndsWith(".pk3", StringComparison.OrdinalIgnoreCase)).ToArray();
    foreach (string pk3 in pk3s) service.LoadPk3(profile, pk3);
    service.LoadLooseFiles(profile, files.Except(pk3s).ToArray());

    // The defaults of these arguments would read and write the real settings.
    var settings = new AppSettings { Theme = theme, ReduceDecoration = reduced };
    var vm = new MainViewModel(root, settings, [], _ => true, (_, _) => Task.FromResult(false),
        settingsSaver: _ => true, notify: (_, _) => Task.CompletedTask,
        pickSaveTarget: (_, _, _) => Task.FromResult<string?>(null), presets: new PresetStore(null));
    vm.SetActiveProfile(profile);
    var main = new MainWindow { Width = width, Height = height, DataContext = vm };
    main.Show();
    Dispatcher.UIThread.RunJobs();

    var selected = vm.Rows.FirstOrDefault(r => r.DisplayName.Contains(row, StringComparison.OrdinalIgnoreCase));
    if (selected == null)
        return Fail(row.Length == 0 ? "The files have no rows." :
            $"No row contains '{row}'. Rows include {string.Join(", ", vm.Rows.Take(10).Select(r => r.DisplayName))}.", 1);
    await vm.TrySelectRowAsync(selected);
    await SettleAsync(vm);

    if (section.Length > 0)
    {
        // The tab view models share a title, which the view binds by name, but no type.
        var titles = vm.Form?.AllTabs.Select(t => (Tab: t, Title: t.GetType().GetProperty("Title")?.GetValue(t) as string ?? ""))
            .ToArray() ?? [];
        var match = titles.FirstOrDefault(t => t.Title.Equals(section, StringComparison.OrdinalIgnoreCase));
        if (match.Tab == null)
            return Fail($"No form section '{section}'. Sections are {string.Join(", ", titles.Select(t => t.Title))}.", 1);
        vm.Form!.SelectedTab = match.Tab;
    }

    int failures = 0;
    foreach (string view in views)
    {
        if (tabs.Contains(view))
        {
            var editor = main.GetVisualDescendants().OfType<TabControl>().Single(t => t.Name == "EditorTabs");
            var tab = editor.Items.OfType<TabItem>().Single(t => t.Name!.Equals(view + "Tab", StringComparison.OrdinalIgnoreCase));
            if (!tab.IsVisible)
            {
                failures += Fail($"The {view} tab is not available for {selected.DisplayName}.", 1);
                continue;
            }
            editor.SelectedItem = tab;
            await SettleAsync(vm, main);
            Save(main, view);
            continue;
        }

        if (CreateWindow(view, vm, profile, settings) is not { } window)
        {
            failures += Fail($"The {view} window is not available for {selected.DisplayName}.", 1);
            continue;
        }
        window.Show();
        await SettleAsync(vm, window);
        Save(window, view);
        window.Close();
    }
    return failures == 0 ? 0 : 1;
}

static Window? CreateWindow(string view, MainViewModel vm, GameProfile profile, AppSettings settings)
{
    switch (view)
    {
        case "window":
            if (!vm.SelectionPreview.HasPlayer) return null;
            return new PreviewWindow(vm.SelectionPreview);
        case "compare":
            return new ComparisonDialog(vm, vm.SelectedRow!.Entry.File);
        case "profile-diagnostics":
            return new ProfileDiagnosticsWindow(vm);
        case "presets":
            return new PresetDialog(vm, vm.Form);
        case "theme-editor":
            var appearance = new SettingsDialogViewModel(settings, [], null);
            return new ThemeEditorDialog(appearance, new ThemeEditorViewModel(appearance.CurrentFile, settings.ReduceDecoration));
        case "settings":
            return new SettingsDialog
            {
                DataContext = new SettingsDialogViewModel(settings, [profile.Settings], profile.Settings, vm.SelectedRow?.Entry.File.Document)
            };
        default:
            return new ShortcutsDialog();
    }
}

static async Task SettleAsync(MainViewModel vm, Window? window = null)
{
    // Work can start more work, so wait for a few idle rounds in a row.
    var timeout = System.Diagnostics.Stopwatch.StartNew();
    for (int idle = 0; idle < 5;)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        await Task.Delay(20);
        idle = vm.IsBusy || vm.IsFormLoading || !vm.ModelPreview.Loading.IsCompleted ||
            window?.GetVisualDescendants().OfType<PreviewPane>().Any(p => !p.Loading.IsCompleted) == true ? 0 : idle + 1;
        if (timeout.Elapsed > TimeSpan.FromSeconds(30)) throw new TimeoutException("The UI did not finish loading in 30 seconds.");
    }
}

void Save(Window window, string view)
{
    Directory.CreateDirectory(output);
    string path = Path.Combine(output, view + ".png");
    using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException($"Nothing was drawn for {view}.");
    frame.Save(path, PngBitmapEncoderOptions.Default);
    Console.WriteLine($"{path} | {frame.PixelSize.Width}x{frame.PixelSize.Height}");
}

static int Fail(string message, int code)
{
    Console.Error.WriteLine(message);
    return code;
}

public static class ScreenshotApp
{
    // The app's own Program picks a real display. Skia is needed to draw without one.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .WithInterFont();
}
