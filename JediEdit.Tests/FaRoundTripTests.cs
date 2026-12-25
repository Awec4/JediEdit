using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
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
    public static IEnumerable<object[]> ExampleFilesData()
    {
        if (!Directory.Exists(TestPaths.ExampleFiles))
        {
            return [];
        }

        return ExampleFileLocator.FindTextFiles(TestPaths.ExampleFiles)
            .Select(f => new object[] { f });
    }

    [CorpusTheory]
    [MemberData(nameof(ExampleFilesData))]
    public void ParseAndSerialize_IsByteIdentical(string filePath)
    {
        byte[] bytes = File.ReadAllBytes(filePath);
        var detected = EncodingDetector.Detect(bytes);

        string text = detected.Encoding.GetString(bytes, detected.BomLength, bytes.Length - detected.BomLength);
        FaDocument document = FaParser.Parse(text);
        string serialized = document.Serialize();

        byte[] outBytes = detected.Encoding.GetBytes(serialized);
        if (detected.BomLength > 0)
        {
            byte[] bom = detected.Encoding.GetBytes("\uFEFF");
            outBytes = bom.Concat(outBytes).ToArray();
        }

        Assert.True(
            bytes.AsSpan().SequenceEqual(outBytes),
            $"Round-trip failed for {Path.GetRelativePath(TestPaths.RepoRoot, filePath)}");
    }

    [CorpusTheory]
    [MemberData(nameof(ExampleFilesData))]
    public void ParseAndSerialize_IsStableAcrossReparse(string filePath)
    {
        byte[] bytes = File.ReadAllBytes(filePath);
        var detected = EncodingDetector.Detect(bytes);

        string text = detected.Encoding.GetString(bytes, detected.BomLength, bytes.Length - detected.BomLength);
        string once = FaParser.Parse(text).Serialize();
        string twice = FaParser.Parse(once).Serialize();

        Assert.Equal(once, twice);
    }

    [CorpusFact]
    public void Corpus_Exists()
    {
        Assert.True(Directory.Exists(TestPaths.ExampleFiles), "ExampleFiles corpus missing");
        Assert.NotEmpty(ExampleFileLocator.FindTextFiles(TestPaths.ExampleFiles));
    }
}
