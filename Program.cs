using System;

using Avalonia;

namespace JediEdit;

class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--mcp", ..])
            return Services.McpHost.Run(args).GetAwaiter().GetResult();
        if (args is ["--check" or "--list" or "--json" or "--game" or "--model-report" or "--player-notes" or "--stats" or "--help", ..])
            return Services.CommandLine.Run(args, Console.Out, limits: Services.SettingsStore.Load(out _).FileLimits);

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
