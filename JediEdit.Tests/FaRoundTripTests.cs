using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using Xunit;

namespace JediEdit.Tests;

public static class TestPaths
{
    public static string RepoRoot { get; } = FindRepoRoot();

    public static string ExampleFiles => Path.Combine(RepoRoot, "ExampleFiles");

    public static bool ExampleFilesAvailable => Directory.Exists(ExampleFiles);

    /// <summary>Corpus files for tests that expect clean diagnostics. TextAssets holds bulk
    /// extracts of shipped and community packs with real authoring faults, so it is left out.</summary>
    public static IEnumerable<string> CleanExampleFiles(string pattern)
    {
        string textAssets = Path.Combine(ExampleFiles, "TextAssets") + Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(ExampleFiles, pattern, SearchOption.AllDirectories)
            .Where(path => !path.StartsWith(textAssets, StringComparison.OrdinalIgnoreCase));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "JediEdit.sln")))
        {
            dir = dir.Parent;
        }

        if (dir == null)
        {
            throw new InvalidOperationException("Could not locate the JediEdit repository root (JediEdit.sln missing).");
        }

        return dir.FullName;
    }

}

public static class ExampleFileLocator
{
    /// <summary>
    /// Extensions covered by the M1 round-trip goldens: every format the editor
    /// targets, plus .dat/.cfg/.txt/.ent side formats that reuse the same grammar.
    /// .menu is a script language with its own parser (parked, milestone M11) and
    /// .c/.h are vendored reference code — both are excluded from the corpus for now
    /// (the parser still round-trips them via Unknown tokens, but they are not
    /// editable formats).
    /// </summary>
    public static readonly string[] TextExtensions =
    [
        ".mbch", ".mbtc", ".npc", ".veh", ".sab", ".jkb", ".scl", ".team", ".siege",
        ".wpn", ".itm", ".vwp", ".efx", ".shader", ".dat", ".txt", ".cfg", ".ent"
    ];

    public static List<string> FindTextFiles(string root)
    {
        return Directory
            .EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(f => TextExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();
    }
}

public class FaRoundTripTests
{
    /// <summary>One test for the whole corpus: a case per file made a parser bug print
    /// thousands of near-identical failures.</summary>
    [CorpusFact]
    public void CorpusFiles_RoundTripByteIdentical()
    {
        const int shown = 10;
        var failures = new ConcurrentBag<string>();
        Parallel.ForEach(ExampleFileLocator.FindTextFiles(TestPaths.ExampleFiles), path =>
        {
            string? problem = RoundTripProblem(path);
            if (problem != null) failures.Add($"{Path.GetRelativePath(TestPaths.ExampleFiles, path)}: {problem}");
        });

        Assert.True(failures.IsEmpty, $"Round-trip failed for {failures.Count} files, first {shown}:\n" +
            string.Join("\n", failures.Order(StringComparer.Ordinal).Take(shown)));
    }

    private static string? RoundTripProblem(string path)
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            var detected = EncodingDetector.Detect(bytes);
            string text = detected.Encoding.GetString(bytes, detected.BomLength, bytes.Length - detected.BomLength);
            string serialized = FaParser.Parse(text).Serialize();
            if (!string.Equals(text, serialized, StringComparison.Ordinal)) return "text changed";

            byte[] bom = detected.BomLength > 0 ? detected.Encoding.GetBytes("\uFEFF") : [];
            return bytes.AsSpan().SequenceEqual([.. bom, .. detected.Encoding.GetBytes(serialized)])
                ? null
                : "bytes changed";
        }
        catch (Exception ex)
        {
            return ex.GetType().Name + ": " + ex.Message;
        }
    }

    [CorpusFact]
    public void Corpus_Exists()
    {
        Assert.True(Directory.Exists(TestPaths.ExampleFiles), "ExampleFiles corpus missing");
        Assert.NotEmpty(ExampleFileLocator.FindTextFiles(TestPaths.ExampleFiles));
    }
}
