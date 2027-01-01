using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using JediEdit.Models.Game;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace JediEdit.Services;

internal sealed partial class McpTools
{
    private static readonly JsonSerializerOptions StatisticsJson = new(JsonSerializerDefaults.Web)
        { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    [McpServerTool(Name = "asset_statistics", ReadOnly = true)]
    [Description("Measure search IDs or filter profile winners by game-path glob, extension and source ID. Candidate IDs are excluded from peers. Detail is highest, all or a zero-based level. Optional skinId must be a winning skin. Population rows summarize all matches. Reuse nextOffset with identical filters. Pass baselineJson as inline version 1 JSON (up to 1 MiB) to apply its settings. Supply snapshotName and release together to return a portable snapshot instead of rows. No disk paths.")]
    public string Statistics(int[]? ids = null, string? glob = null, string? extension = null, int? sourceId = null,
        bool allCopies = false, int[]? candidateIds = null, string role = "", int percentile = 95, int minimum = 20,
        string detail = "highest", int? skinId = null, int offset = 0, int limit = 30, CancellationToken cancellation = default,
        string? baselineJson = null, string? snapshotName = null, string? release = null)
    {
        cancellation.ThrowIfCancellationRequested();
        if (baselineJson != null && System.Text.Encoding.UTF8.GetByteCount(baselineJson) > 1024 * 1024)
            throw new McpException("Inline statistics baseline exceeds 1 MiB.");
        if ((snapshotName == null) != (release == null))
            throw new McpException("Supply both snapshotName and release.");
        if (offset < 0 || limit is < 1 or > 100 || ids?.Length > 1000 || candidateIds?.Length > 1000)
            throw new McpException("Use a nonnegative offset, limit 1–100 and at most 1000 IDs per list.");
        if (ids != null && (glob != null || extension != null || sourceId != null || allCopies))
            throw new McpException("Choose IDs or filters.");
        if (glob != null && (glob.Length > 256 || AssetIndex.GamePath(glob) == null) ||
            extension != null && (extension.Length is 0 or > 32 || extension.IndexOfAny(['/', '\\', ':', '*']) >= 0))
            throw new McpException("Use a relative game glob and a file extension.");
        try
        {
            var baseline = baselineJson == null ? null : StatisticsBaseline.Read(
                new MemoryStream(System.Text.Encoding.UTF8.GetBytes(baselineJson)));
            var catalog = _catalog.Value;
            var inventory = new StatisticsInventory(catalog.Items.Select(i => new StatisticsFile(i.Member, i.Winner)),
                catalog.Failures);
            AssetIdentity Identity(int id)
            {
                var member = catalog.Resolve(id).Member;
                return new(member.Source, member.Index);
            }
            var skin = skinId == null ? null : catalog.Resolve(skinId.Value);
            if (skin != null && (!skin.Winner || !skin.Member.GamePath.EndsWith(".skin", StringComparison.OrdinalIgnoreCase)))
                throw new McpException("Use a winning .skin ID.");
            var options = new StatisticsOptions(role, percentile, minimum, detail, skin?.Member.GamePath);
            var peers = ids != null ? inventory.Select(ids.Select(Identity)) :
                inventory.Select(glob ?? "**", extension, sourceId == null ? null : Identity(sourceId.Value).Source, allCopies);
            var candidates = inventory.Select((candidateIds ?? []).Select(Identity));
            var run = AssetStatistics.Run(catalog.Profile, peers, "profile", candidates.Files, options, cancellation,
                catalog.ReadModel<AssetMeasurements>, baseline);
            if (snapshotName != null)
            {
                var snapshot = StatisticsBaseline.Create(snapshotName, catalog.Profile.Kind, release!, run).Portable();
                string data = JsonSerializer.Serialize(snapshot);
                if (data.Length > 16384) throw new McpException("Statistics snapshot exceeds the response limit. Select fewer peers.");
                return data;
            }
            var rows = run.Report.Rows;
            var lookup = catalog.Items.ToDictionary(i => new AssetIdentity(i.Member.Source, i.Member.Index),
                i => i.Id, StatisticsInventory.Identities);

            // IDs disambiguate sources with the same basename. Exceptions may contain absolute paths.
            object PublicRow(StatisticsRow row)
            {
                int? Find(string? source, int? index) =>
                    source != null && lookup.TryGetValue(new(source, index), out int id) ? id : null;
                return new
                {
                    row.Kind, id = Find(row.Source, row.Member), source = Path.GetFileName(row.Source),
                    row.Member, row.Path, row.Winner, row.Role, row.Complete, row.Metric, row.Unit,
                    row.Scope, row.Level, row.Value, row.Surface, row.Name, row.Minimum, row.Percentile,
                    row.Summary, row.Result, partId = Find(row.PartSource, row.PartMember),
                    partSource = Path.GetFileName(row.PartSource), row.PartMember,
                    issue = row.Kind is "comparison" or "baseline" ? row.Issue : row.Issue == null ? null : row.Path == null ? "Incomplete profile or peer scan." :
                        "Some measurements are unavailable. Check this member and its dependencies."
                };
            }

            var page = new List<object>();
            string Serialize()
            {
                bool more = offset + page.Count < rows.Count;
                return JsonSerializer.Serialize(new
                {
                    version = run.Report.Version, complete = run.ScanComplete, more,
                    nextOffset = more ? (int?)(offset + page.Count) : null, total = rows.Count,
                    peerCount = run.Peers.Count, failureCount = catalog.Failures.Count, rows = page
                }, StatisticsJson);
            }

            foreach (var row in rows.Skip(offset).Take(limit))
            {
                cancellation.ThrowIfCancellationRequested();
                page.Add(PublicRow(row));
            }
            string json = Serialize();
            while (json.Length > 16384)
            {
                cancellation.ThrowIfCancellationRequested();
                if (page.Count <= 1) throw new McpException("A statistics row exceeds the response limit.");
                page.RemoveRange((page.Count + 1) / 2, page.Count / 2);
                json = Serialize();
            }
            return json;
        }
        catch (Exception ex) when (ex is not (McpException or OperationCanceledException))
        {
            if (baselineJson != null && ex is InvalidDataException)
                throw new McpException("Invalid or incompatible inline statistics baseline.");
            throw new McpException("Cannot measure assets. Check the filters, thresholds and profile inputs.");
        }
    }
}
