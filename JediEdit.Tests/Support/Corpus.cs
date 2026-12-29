using System.IO.Compression;
using System.Text.Json;

namespace JediEdit.Tests;

/// <summary>Optional real game files for <see cref="CorpusScanTests"/>: everything under the
/// gitignored ExampleFiles folder, plus pk3 archives from the folders in the gitignored
/// <c>corpus.local.json</c>. No test may depend on a particular file being present.</summary>
public static class Corpus
{
    public const string SettingsFileName = "corpus.local.json";

    /// <summary>Set to 1 to run as if there were no game files. A test filter is not enough for that,
    /// because the files are already looked up while the tests are discovered.</summary>
    public const string DisableVariable = "JEDIEDIT_NO_CORPUS";

    private static readonly Lazy<Lookup> Current = new(() => Find(
        Environment.GetEnvironmentVariable(DisableVariable), () => Load(
            Path.Combine(TestPaths.RepoRoot, SettingsFileName), Path.Combine(TestPaths.RepoRoot, "ExampleFiles"))));

    internal static Lookup Find(string? disabled, Func<Lookup> load) => disabled == "1" ? new Lookup([], []) : load();

    public static bool Available => Current.Value.Files.Count + Current.Value.Archives.Count > 0;

    public static IReadOnlyList<string> Archives => Current.Value.Archives;

    /// <summary>Reads loose files and archive entries with one of <paramref name="extensions"/>.</summary>
    public static IEnumerable<(string Name, byte[] Bytes)> Read(params string[] extensions) =>
        ReadLoose(extensions).Concat(Archives.SelectMany(a => ReadArchive(a, extensions)));

    public static IEnumerable<(string Name, byte[] Bytes)> ReadLoose(params string[] extensions) =>
        Current.Value.Files.Where(f => Matches(f, extensions)).Select(f => (f, File.ReadAllBytes(f)));

    public static IEnumerable<(string Name, byte[] Bytes)> ReadArchive(string path, params string[] extensions)
    {
        using var archive = ZipFile.OpenRead(path);
        foreach (var entry in archive.Entries.Where(e => Matches(e.Name, extensions)))
        {
            using var stream = entry.Open();
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            yield return ($"{Path.GetFileName(path)}/{entry.FullName}", bytes.ToArray());
        }
    }

    private static bool Matches(string name, string[] extensions) =>
        extensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);

    internal static Lookup Load(string settingsPath, string exampleFiles)
    {
        var files = Directory.Exists(exampleFiles)
            ? Directory.EnumerateFiles(exampleFiles, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList()
            : [];
        var archives = files.Where(f => Matches(f, [".pk3"])).ToList();
        if (File.Exists(settingsPath))
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(settingsPath)) ?? new Settings();
            var installed = (settings.Folders ?? []).Where(Directory.Exists)
                .SelectMany(f => Directory.EnumerateFiles(f, "*.pk3").Order(StringComparer.Ordinal))
                .Where(f => settings.Archives == null ||
                    settings.Archives.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase));
            archives = archives.Concat(installed)
                .DistinctBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).ToList();
        }

        return new Lookup(files, archives);
    }

    internal sealed record Lookup(IReadOnlyList<string> Files, IReadOnlyList<string> Archives);

    private sealed class Settings
    {
        public string[]? Folders { get; set; }

        /// <summary>Limits what is taken from <see cref="Folders"/> to these file names. Archives in
        /// ExampleFiles are always read, and names that are not found are ignored.</summary>
        public string[]? Archives { get; set; }
    }
}
