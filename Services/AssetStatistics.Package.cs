using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;

namespace JediEdit.Services;

internal sealed record ModelPackage(IReadOnlyList<AssetMember> Files, IReadOnlyList<string> Unresolved)
{
    internal bool Complete => Unresolved.Count == 0;
    internal long TotalBytes => Files.Sum(file => file.Size);
}

internal static partial class AssetStatistics
{
    internal static AssetMeasurements MeasurePackage(GameProfile profile, StatisticsFile model,
        string selection, CancellationToken token, GameRenderer renderer = GameRenderer.Classic,
        AssetResolver? resolver = null, ILookup<string, AssetMember>? members = null)
    {
        string path = model.Member.GamePath;
        var assets = resolver ?? AssetResolver.ForScan(profile);
        var skin = SkinResolver.Load(assets, path, selection, token);
        var shaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var report = Measure(model, token, level =>
        {
            foreach (var surface in level.Surfaces.Where(skin.IsVisible))
                if (surface.Indices.Length != 0) shaders.Add(skin.Resolve(surface.SkinName, surface.Shader, false));
        }, md3 =>
        {
            foreach (var surface in md3.Surfaces)
            {
                string shader = skin.Resolve(surface.Name, surface.Shaders.FirstOrDefault().Name ?? "", true);
                if (surface.Indices.Length != 0 && !SkinResolver.IsHidden(shader)) shaders.Add(shader);
            }
        });
        var files = new Dictionary<AssetIdentity, AssetMember>(StatisticsInventory.Identities)
        {
            [model.Identity] = model.Member
        };
        var missing = new HashSet<string>(report.Issues, StringComparer.OrdinalIgnoreCase);
        var paths = members ?? profile.ArchiveMembers.ToLookup(m => m.GamePath, StringComparer.OrdinalIgnoreCase);
        void Include(string name, bool image)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var source = image ? TextureLoader.Resolve(assets, name) : assets.Resolve(name);
                var member = AssetMember.MatchingMembers(profile, paths, source).LastOrDefault();
                if (member == null) missing.Add(name);
                else
                {
                    member.Stamp.Verify(member.Source);
                    files.TryAdd(new(member.Source, member.Index), member);
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                missing.Add($"{name} · {ex.Message}");
            }
        }

        if (Path.GetExtension(path).ToLowerInvariant() is not (".glm" or ".md3"))
            missing.Add("Expected a GLM or MD3 model.");
        if (skin.Warning != null) missing.Add(skin.Warning);
        if (skin.Path != null)
            foreach (string part in skin.Path.Split('|', StringSplitOptions.RemoveEmptyEntries)) Include(part, false);

        foreach (string shader in shaders)
        {
            token.ThrowIfCancellationRequested();
            var (material, _) = ModelMaterialResolver.Compile(profile, shader, renderer);
            foreach (string image in material.Passes.SelectMany(p => p.TexturePaths()))
                if (!image.StartsWith('$')) Include(image, true);
        }

        var package = new ModelPackage(files.Values.ToArray(), missing.Order(StringComparer.OrdinalIgnoreCase).ToArray());
        return report with
        {
            Package = package,
            Issues = package.Unresolved,
            Metrics = [.. report.Metrics, new("packageSize", MeasurementUnit.Bytes, package.TotalBytes, MeasurementScope.Package)]
        };
    }
}
