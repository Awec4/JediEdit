using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace JediEdit.Tests;

/// <summary>Finds the pk3 archives used by corpus tests. An optional, gitignored
/// <c>corpus.local.json</c> in the repository root names archives to read from installed
/// games; all other archives come from ExampleFiles.</summary>
public static class CorpusArchives
{
    public const string SettingsFileName = "corpus.local.json";

    private static readonly Lazy<Lookup> Current = new(() => Load(
        Path.Combine(TestPaths.RepoRoot, SettingsFileName), TestPaths.ExampleFiles));

    /// <summary>Every archive that whole-corpus tests scan.</summary>
    public static IReadOnlyCollection<string> All => Current.Value.Paths.Values;

    /// <summary>Archives named in the settings file that no folder contains.</summary>
    public static IReadOnlyList<string> Missing => Current.Value.Missing;

    public static string? Find(string name) => Current.Value.Paths.GetValueOrDefault(name);

    public static string Get(string name) => Find(name)
        ?? throw new FileNotFoundException($"Corpus archive {name} was not found.");

    internal static Lookup Load(string settingsPath, string exampleFiles)
    {
        var paths = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(exampleFiles))
        {
            foreach (string path in Directory.EnumerateFiles(exampleFiles, "*.pk3", SearchOption.AllDirectories))
                paths.TryAdd(Path.GetFileName(path), path);
        }

        var missing = new List<string>();
        if (File.Exists(settingsPath))
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(settingsPath)) ?? new Settings();
            foreach (string name in settings.Archives)
            {
                // The installed copy wins, so a leftover duplicate cannot hide a wrong folder.
                string? installed = settings.Folders.Select(f => Path.Combine(f, name)).FirstOrDefault(File.Exists);
                if (installed != null) paths[name] = installed;
                else if (!paths.ContainsKey(name)) missing.Add(name);
            }
        }

        return new Lookup(paths, missing);
    }

    internal sealed record Lookup(SortedDictionary<string, string> Paths, IReadOnlyList<string> Missing);

    private sealed class Settings
    {
        public string[] Folders { get; set; } = [];
        public string[] Archives { get; set; } = [];
    }
}

public sealed class CorpusArchivesTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("jediedit-corpus-");

    public void Dispose() => _root.Delete(true);

    [CorpusFact]
    public void ConfiguredArchives_Exist() => Assert.Empty(CorpusArchives.Missing);

    [Fact]
    public void WithoutSettings_UsesExampleFiles()
    {
        string bundled = Touch("examples/base/assets1.pk3");
        var lookup = CorpusArchives.Load(Path.Combine(_root.FullName, "absent.json"), Folder("examples"));
        Assert.Equal(bundled, Assert.Single(lookup.Paths).Value);
        Assert.Empty(lookup.Missing);
    }

    [Fact]
    public void Settings_TakeOnlyNamedArchivesAndReportMissingOnes()
    {
        Touch("examples/base/assets1.pk3");
        string onlyBundled = Touch("examples/MBII/legends.pk3");
        string fallback = Touch("examples/MBII/moved.pk3");
        string installed = Touch("game/assets1.pk3");
        Touch("game/legends.pk3");
        Touch("game/unlisted.pk3");
        string settings = Path.Combine(_root.FullName, CorpusArchives.SettingsFileName);
        File.WriteAllText(settings, JsonSerializer.Serialize(new
        {
            Folders = new[] { Folder("absent"), Folder("game") },
            Archives = new[] { "Assets1.pk3", "moved.pk3", "gone.pk3" }
        }));

        var lookup = CorpusArchives.Load(settings, Folder("examples"));

        Assert.Equal(["assets1.pk3", "legends.pk3", "moved.pk3"], lookup.Paths.Keys);
        Assert.Equal(installed, lookup.Paths["assets1.pk3"], ignoreCase: true);
        Assert.Equal(onlyBundled, lookup.Paths["legends.pk3"]);
        Assert.Equal(fallback, lookup.Paths["moved.pk3"]);
        Assert.Equal("gone.pk3", Assert.Single(lookup.Missing));
    }

    private string Folder(string name) => Path.Combine(_root.FullName, name);

    private string Touch(string relative)
    {
        string path = Path.GetFullPath(Path.Combine(_root.FullName, relative));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, []);
        return path;
    }
}
