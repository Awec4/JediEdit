using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;

namespace JediEdit.Services;

internal sealed record StatisticsOptions(string Role = "", int Percentile = 95, int Minimum = 20,
    string Detail = "highest", string? Skin = null)
{
    internal int? Level()
    {
        if (Role == null || Role.Length > 128 || Role.Any(char.IsControl))
            throw new ArgumentException("Use a role of up to 128 characters.");
        if (Percentile is < 1 or > 100 || Minimum < 1)
            throw new ArgumentException("Choose a percentile from 1 to 100 and a positive minimum.");
        if (Skin != null && Skin != SkinResolver.Automatic && Skin != SkinResolver.Embedded &&
            (Skin.Contains('|') || AssetIndex.GamePath(Skin) == null || !Skin.EndsWith(".skin", StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Choose a relative .skin game path.");
        if (Detail == "all") return null;
        if (Detail == "highest") return 0;
        if (int.TryParse(Detail, NumberStyles.None, CultureInfo.InvariantCulture, out int value)) return value;
        throw new ArgumentException("Use highest, all or a zero-based level for detail.");
    }
}

internal sealed record StatisticsRun(StatisticsExport Report, StatisticsOptions Options, bool ScanComplete,
    IReadOnlyList<AssetMeasurements> Peers, IReadOnlyList<PeerComparison> Comparisons);

internal static partial class AssetStatistics
{
    internal static StatisticsRun Run(GameProfile profile, StatisticsSelection selection, string description,
        IEnumerable<StatisticsFile> candidates, StatisticsOptions options, CancellationToken token,
        Func<AssetMember, Func<AssetResolver, AssetMeasurements>, AssetMeasurements>? readPackage = null,
        StatisticsBaseline? baseline = null)
    {
        token.ThrowIfCancellationRequested();
        if (baseline != null)
        {
            if (baseline.Game != profile.Kind.ToString()) throw new InvalidDataException("Incompatible baseline game.");
            options = baseline.Options;
        }
        int? level = options.Level();
        var candidateFiles = candidates.DistinctBy(f => f.Identity, StatisticsInventory.Identities).ToArray();
        var excluded = candidateFiles.Select(f => f.Identity).ToHashSet(StatisticsInventory.Identities);
        var files = selection.Files.Where(f => !excluded.Contains(f.Identity))
            .DistinctBy(f => f.Identity, StatisticsInventory.Identities).ToArray();
        var members = options.Skin == null ? null :
            profile.ArchiveMembers.ToLookup(m => m.GamePath, StringComparer.OrdinalIgnoreCase);
        var assets = options.Skin == null || readPackage != null ? null : AssetResolver.ForScan(profile);

        AssetMeasurements Read(StatisticsFile file)
        {
            token.ThrowIfCancellationRequested();
            AssetMeasurements row;
            string extension = Path.GetExtension(file.Member.GamePath).ToLowerInvariant();
            try
            {
                file.Member.Stamp.Verify(file.Member.Source);
                if (options.Skin is { } skin && extension is ".glm" or ".md3")
                {
                    AssetMeasurements Package(AssetResolver resolver) =>
                        MeasurePackage(profile, file, skin, token, resolver: resolver, members: members);
                    row = readPackage == null ? Package(assets!) : readPackage(file.Member, Package);
                }
                else row = Measure(file, token);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                row = new(file, [], [ex.Message]);
            }

            bool Include(int? index) => level == null || index == null || index == level;
            if (level > 0 && extension is ".glm" or ".md3" && !row.Metrics.Any(m => m.Level == level))
                row = row with { Issues = [.. row.Issues, $"Detail level {level} is unavailable."] };
            return row with
            {
                Role = options.Role.Trim(),
                Metrics = row.Metrics.Where(m => Include(m.Level)).ToArray(),
                Surfaces = row.Surfaces.Where(s => Include(s.Level)).ToArray(),
                Savings = row.Savings.Where(s => Include(s.Level)).ToArray()
            };
        }

        // A profile can contain thousands of members in one PK3. Read its directory once,
        // closing it before moving on to the next source and keeping the original selection order.
        AssetMeasurements[] MeasureFiles(StatisticsFile[] batch)
        {
            var result = new AssetMeasurements[batch.Length];
            foreach (var source in batch.Index().GroupBy(p => p.Item.Member.Source, ProfileSettings.PathComparer))
            {
                ZipArchive? archive = null;
                ZipArchive OpenArchive() => archive ??= ZipFile.OpenRead(source.Key);
                try
                {
                    foreach (var (index, file) in source)
                        result[index] = Read(file with { OpenArchive = OpenArchive }) with { File = file };
                }
                finally { archive?.Dispose(); }
            }
            return result;
        }

        var peers = MeasureFiles(files);
        var measured = MeasureFiles(candidateFiles);
        token.ThrowIfCancellationRequested();
        var issues = selection.Issues.ToList();
        if (selection.Missing.Count > 0) issues.Add("Some requested identities were unavailable.");
        if (peers.Any(p => p.Issues.Count > 0)) issues.Add("Some peer measurements are incomplete.");
        var comparisons = Compare(peers, measured, options.Minimum, options.Percentile, true, issues, out var groups, baseline);
        var report = StatisticsExport.Create(description, selection with { Files = files, Issues = issues }, peers, comparisons);
        var population = groups.OrderBy(g => g.Key.Format, StringComparer.Ordinal)
            .ThenBy(g => g.Key.Name, StringComparer.Ordinal).ThenBy(g => g.Key.Level)
            .Select(g => new StatisticsRow("population", "", null, null, null, options.Role.Trim(),
                issues.Count == 0, g.Key.Name, g.Key.Unit.ToString(), g.Key.Scope.ToString(), g.Key.Level,
                Name: g.Key.Format, Minimum: options.Minimum, Percentile: options.Percentile, Summary: g.Value));
        report = report with { Rows = [.. population, .. report.Rows] };
        token.ThrowIfCancellationRequested();
        var run = new StatisticsRun(report, options, issues.Count == 0 && measured.All(m => m.Issues.Count == 0),
            peers, comparisons);
        return baseline == null ? run : baseline.Annotate(run, profile.Kind);
    }
}
