using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia.OpenGL.Egl;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services;

internal static class ModelShot
{
    // Avalonia's Windows ANGLE build exports the EGL entry point under this name.
    [DllImport("av_libglesv2", EntryPoint = "EGL_GetProcAddress")]
    private static extern IntPtr GetProcAddress(string name);

    public static async Task<int> RunAsync(string[] args)
    {
        try
        {
            string output = args[1], model = args[2], skin = args[3];
            int frame = int.Parse(args[4]), width = int.Parse(args[7]), height = int.Parse(args[8]);
            float yaw = float.Parse(args[5], CultureInfo.InvariantCulture);
            float pitch = float.Parse(args[6], CultureInfo.InvariantCulture);
            bool transparent = bool.Parse(args[9]);
            bool overwrite = bool.Parse(args[11]);
            if (!output.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Expected a .png output path.");
            if (!overwrite && File.Exists(output))
                throw new IOException($"Image already exists. Use -Force to replace {output}.");
            if (width is < 1 or > 4000 || height is < 1 or > 3000)
                throw new ArgumentException("Expected dimensions from 1 × 1 to 4000 × 3000.");
            var profile = new GameProfile(SelectProfile(args[10]));
            var loader = new ProfileLoader();
            var failures = loader.LoadSavedPaths(profile);
            failures.AddRange(loader.LoadPaths(profile, args.Skip(12), []));
            foreach (var failure in failures.Take(5)) Console.Error.WriteLine(failure);
            var session = await ModelCapture.PrepareAsync(profile, model, skin, frame, yaw, pitch,
                warn: Console.Error.WriteLine);
            byte[] png = Render(session, width, height, transparent);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
            SaveService.WriteAtomically(output, overwrite, temp => File.WriteAllBytes(temp, png));
            Console.WriteLine($"{output} ({width} × {height}, {skin}, frame {frame})");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Model capture failed. {ex.Message}");
            return 1;
        }
    }

    private static ProfileSettings SelectProfile(string name)
    {
        if (name == "-") return new() { Name = "Screenshots" };
        var profiles = ProfileStore.Load(out string? problem);
        if (problem != null) throw new InvalidDataException(problem);
        var matches = profiles.Where(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase) ||
            p.Id.ToString().Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1)
            throw new ArgumentException($"Expected one profile named '{name}'. Use a profile ID for duplicate names.");
        return matches[0];
    }

    private static byte[] Render(PreviewSession session, int width, int height, bool transparent)
    {
        try
        {
            using var display = OperatingSystem.IsWindows()
                ? new EglDisplay(new EglDisplayCreationOptions { Egl = new EglInterface(GetProcAddress) })
                : new EglDisplay();
            using var context = display.CreateContext(new());
            using var current = context.MakeCurrent();
            using var backend = new OpenGlBackend(context.GlInterface, context.Version);
            backend.Initialize();
            return backend.Capture(session.BuildFrame(width, height), transparent);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Offscreen OpenGL rendering unavailable. {ex.Message}", ex);
        }
    }
}
