using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using JediEdit.Models.Game;
using JediEdit.Services.Audio;
using JediEdit.Services.Preview;

namespace JediEdit.Services;

internal readonly record struct AssetIdentity(string Source, int? MemberIndex);

internal sealed record StatisticsFile(AssetMember Member, bool Winner)
{
    internal AssetEdit? Edit { get; init; }
    internal Func<ZipArchive>? OpenArchive { get; init; }
    internal AssetIdentity Identity => new(Member.Source, Member.Index);
    internal byte[] Read(CancellationToken token) =>
        SaveService.ReadMember(Edit?.Member ?? Member, Edit?.Payload, AssetResolver.MaxAssetBytes, token,
            Member.Archived && Edit?.Payload == null ? OpenArchive?.Invoke() : null);
}

internal sealed record StatisticsSelection(IReadOnlyList<StatisticsFile> Files,
    IReadOnlyList<AssetIdentity> Missing, IReadOnlyList<string> Issues);

internal sealed class StatisticsInventory
{
    private readonly List<StatisticsFile> _files = [];
    private readonly List<string> _issues = [];
    internal static readonly IEqualityComparer<AssetIdentity> Identities = new IdentityComparer();
    private readonly Dictionary<AssetIdentity, StatisticsFile> _lookup = new(Identities);

    private sealed class IdentityComparer : IEqualityComparer<AssetIdentity>
    {
        public bool Equals(AssetIdentity x, AssetIdentity y) => x.MemberIndex == y.MemberIndex &&
            ProfileSettings.PathComparer.Equals(x.Source, y.Source);
        public int GetHashCode(AssetIdentity key) =>
            HashCode.Combine(ProfileSettings.PathComparer.GetHashCode(key.Source), key.MemberIndex);
    }

    internal StatisticsInventory(IEnumerable<StatisticsFile> snapshot, IEnumerable<string> failures)
    {
        _issues.AddRange(failures);
        foreach (var file in snapshot.OrderBy(f => f.Member.GamePath, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(f => f.Member.Source, ProfileSettings.PathComparer).ThenBy(f => f.Member.Index))
        {
            _files.Add(file);
            _lookup.Add(file.Identity, file);
        }
    }

    internal StatisticsInventory(GameProfile profile, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var members = profile.ArchiveMembers.Where(m => !m.IsDirectory && !m.IsArchiveRoot).ToList();
        foreach (var (path, order) in profile.LooseSources)
        {
            token.ThrowIfCancellationRequested();
            try { members.Add(AssetMember.Loose(path, order)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _issues.Add($"{path}: {ex.Message}");
            }
        }

        foreach (var group in members.GroupBy(m => m.GamePath, StringComparer.OrdinalIgnoreCase)
                     .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            var winner = group.Aggregate((a, b) => b.PriorityAgainst(a) > 0 ? b : a);
            foreach (var member in group.OrderBy(m => m.Source, ProfileSettings.PathComparer).ThenBy(m => m.Index))
            {
                var file = new StatisticsFile(member, member == winner);
                if (_lookup.TryAdd(file.Identity, file)) _files.Add(file);
            }
        }
    }

    internal StatisticsSelection Select(IEnumerable<AssetIdentity> identities)
    {
        var wanted = new HashSet<AssetIdentity>(identities, _lookup.Comparer);
        return new(_files.Where(f => wanted.Contains(f.Identity)).ToArray(),
            wanted.Where(id => !_lookup.ContainsKey(id)).ToArray(), _issues);
    }

    internal StatisticsSelection Select(string glob = "**", string? extension = null,
        string? source = null, bool allCopies = false)
    {
        var match = CompileGlob(glob);
        return new(_files.Where(f => (allCopies || f.Winner) && match.IsMatch(f.Member.GamePath) &&
            (extension == null || Path.GetExtension(f.Member.GamePath).Equals("." + extension.TrimStart('.'),
                StringComparison.OrdinalIgnoreCase)) &&
            (source == null || ProfileSettings.PathComparer.Equals(source, f.Member.Source))).ToArray(), [], _issues);
    }

    internal static Regex CompileGlob(string glob)
    {
        // A directory wildcard also matches zero directory components.
        var expression = Regex.Escape(glob.Replace('\\', '/')).Replace(@"\*\*/", "(?:.*/)?")
            .Replace(@"\*\*", ".*").Replace(@"\*", "[^/]*");
        try
        {
            return new Regex(@"\A" + expression + @"\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        }
        catch (NotSupportedException) { throw new ArgumentException("Glob is too complex."); }
    }

    internal StatisticsFile? Candidate(AssetIdentity id) => _lookup.GetValueOrDefault(id);

    // Only local interfaces can supply a new disk path. Remote requests resolve inventory IDs.
    internal static StatisticsFile LocalCandidate(string path) =>
        new(AssetMember.Loose(Path.GetFullPath(path), 0), false);
}

internal enum MeasurementScope { File, Level, Surface, Package }
internal enum MeasurementUnit { Bytes, Vertices, Triangles, Pixels, Bones, Frames, Seconds, Channels, Hertz }
internal sealed record AssetMetric(string Name, MeasurementUnit Unit, decimal Value,
    MeasurementScope Scope = MeasurementScope.File, int? Level = null);
internal sealed record SurfaceCounts(int Level, int Index, string Name, int Vertices, int Triangles);
internal sealed record LevelSavings(int Level, decimal? VerticesPercent, decimal? TrianglesPercent);
internal sealed record AssetMeasurements(StatisticsFile File, IReadOnlyList<AssetMetric> Metrics,
    IReadOnlyList<string> Issues)
{
    internal IReadOnlyList<SurfaceCounts> Surfaces { get; init; } = [];
    internal IReadOnlyList<LevelSavings> Savings { get; init; } = [];
    internal ModelPackage? Package { get; init; }
    internal string Role { get; init; } = "";
}

internal static partial class AssetStatistics
{
    internal static decimal? Savings(long original, long current) =>
        original == 0 ? null : 100m * (original - current) / original;

    internal static AssetMeasurements Measure(StatisticsFile file, CancellationToken token) =>
        Measure(file, token, null, null);

    private static AssetMeasurements Measure(StatisticsFile file, CancellationToken token,
        Action<Models.Preview.GlmModel>? inspectLevel, Action<Models.Preview.Md3Model>? inspectMd3)
    {
        token.ThrowIfCancellationRequested();
        var metrics = new List<AssetMetric> { new("size", MeasurementUnit.Bytes, file.Member.Size) };
        if (file.Member.CompressedSize is long compressed)
            metrics.Add(new("compressedSize", MeasurementUnit.Bytes, compressed));
        var surfaces = new List<SurfaceCounts>();
        var savings = new List<LevelSavings>();
        long baseVertices = 0, baseTriangles = 0;
        void Geometry(IEnumerable<SurfaceCounts> items, int? level = null)
        {
            var ranked = items.OrderByDescending(s => s.Triangles).ThenBy(s => s.Index).ToList();
            surfaces.AddRange(ranked);
            long vertices = ranked.Sum(s => (long)s.Vertices);
            long triangles = ranked.Sum(s => (long)s.Triangles);
            if (level == 0) (baseVertices, baseTriangles) = (vertices, triangles);
            if (level is > 0) savings.Add(new(level.Value, Savings(baseVertices, vertices), Savings(baseTriangles, triangles)));
            var scope = level == null ? MeasurementScope.File : MeasurementScope.Level;
            metrics.Add(new("vertices", MeasurementUnit.Vertices, vertices, scope, level));
            metrics.Add(new("triangles", MeasurementUnit.Triangles, triangles, scope, level));
        }

        try
        {
            switch (Path.GetExtension(file.Member.GamePath).ToLowerInvariant())
            {
                case ".gla":
                    var clip = GlaReader.ReadOwned(file.Read(token), token);
                    clip.ValidatePlayback(token);
                    metrics.Add(new("frames", MeasurementUnit.Frames, clip.FrameCount));
                    metrics.Add(new("bones", MeasurementUnit.Bones, clip.Bones.Length));
                    break;
                case string ext when GameImageDecoder.IsSupportedExtension(ext):
                    if (!GameImageDecoder.DecodeImage(file.Read(token), ext, out int width, out int height, out _, true, out var reason))
                        throw new InvalidDataException(reason);
                    token.ThrowIfCancellationRequested();
                    metrics.Add(new("width", MeasurementUnit.Pixels, width));
                    metrics.Add(new("height", MeasurementUnit.Pixels, height));
                    metrics.Add(new("pixels", MeasurementUnit.Pixels, (long)width * height));
                    break;
                case ".wav" or ".mp3":
                    var sound = file.Read(token);
                    var (rate, channels) = SoundSamples.ReadFormat(sound);
                    metrics.Add(new("channels", MeasurementUnit.Channels, channels));
                    metrics.Add(new("sampleRate", MeasurementUnit.Hertz, rate));
                    long frames = SoundMeasurement.Read(sound, token).Frames;
                    if (frames == 0) throw new InvalidDataException("Duration unavailable. This sound has no decodable audio.");
                    metrics.Add(new("duration", MeasurementUnit.Seconds, Math.Round((decimal)frames / rate, 6)));
                    break;
                case ".md3":
                    var md3 = Md3Reader.Read(file.Read(token), token, maxPoses: 1);
                    inspectMd3?.Invoke(md3);
                    Geometry(md3.Surfaces.Select((s, i) => new SurfaceCounts(0, i, s.Name, s.TextureCoordinates.Length, s.Indices.Length / 3)));
                    break;
                case ".glm":
                    var bytes = file.Read(token);
                    for (int level = 0; ; level++)
                    {
                        var glm = GlmReader.ReadLod(bytes, level, token);
                        inspectLevel?.Invoke(glm);
                        Geometry(glm.Surfaces.Select((s, i) => new SurfaceCounts(level, i, s.Name,
                            s.Vertices.Length, s.Indices.Length / 3)), level);
                        if (level + 1 == glm.LodCount) break;
                    }
                    break;
                default:
                    return new(file, metrics, ["Geometry unavailable for this format."]);
            }
            return new(file, metrics, []) { Surfaces = surfaces, Savings = savings };
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return new(file, metrics, [ex.Message]);
        }
    }
}
