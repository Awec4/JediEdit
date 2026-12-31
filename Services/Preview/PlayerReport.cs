using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using JediEdit.Models.Game;
using JediEdit.Rendering;

namespace JediEdit.Services.Preview;

internal sealed record PlayerIssue(string Code, string Severity, string Member, string Field,
    int? Offset, string Expected, string Observed);

internal sealed record PlayerSkinReport(string Skin, int Visible, int Hidden);

internal sealed record PlayerReport(string Member, bool BinaryOnly, string? Gla, int? Bones, int? Lods,
    int? Frames, List<PlayerSkinReport> Skins, List<PlayerIssue> Issues, int Total)
{
    internal GameRenderer Renderer { get; init; }
    internal bool HasErrors => Issues.Any(i => i.Severity == "error");
    internal string Json()
    {
        int count = Issues.Count, skins = Math.Min(Skins.Count, 32);
        while (true)
        {
            string json = JsonSerializer.Serialize(new { version = 1, Member, BinaryOnly, renderer = Renderer.ToString(), Gla, Bones, Lods, Frames,
                skinCount = Skins.Count, skins = Skins.Take(skins), HasErrors, Total,
                truncated = count < Total || skins < Skins.Count, issues = Issues.Take(count) }, JsonSerializerOptions.Web);
            if (json.Length <= 16384 || count + skins == 0) return json;
            if (skins >= count && skins > 0) skins /= 2;
            else count /= 2;
        }
    }

    internal static PlayerReport Read(GameProfile profile, AssetMember source, bool binaryOnly, CancellationToken token,
        GameRenderer renderer = GameRenderer.Classic, AssetResolver? assets = null)
    {
        var path = source.GamePath;
        if (!path.EndsWith(".glm", StringComparison.OrdinalIgnoreCase) || AssetIndex.GamePath(path) == null || path.Length > 512)
            throw new InvalidDataException("Expected a relative GLM path.");
        var bytes = SaveService.ReadMember(source, null, AssetResolver.MaxAssetBytes, token);
        assets ??= new AssetResolver(profile);
        var issues = new List<PlayerIssue>();
        var skins = new List<PlayerSkinReport>();
        int total = 0;
        void Report(PlayerIssue issue)
        {
            if (++total <= 100) issues.Add(issue);
        }
        string member = path;
        ModelValidation? result = null;
        try
        {
            var mesh = ModelValidation.ReadMesh(path, bytes, 0, token);
            member = mesh.GlaPath;
            result = new(mesh, ModelValidation.ReadAnimation(mesh, assets, token));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            var info = ex.GetBaseException().Data;
            Report(new(member == path ? "glm.invalid" : "gla.invalid", "error", member,
                info["field"]?.ToString() ?? "file", info["offset"] as int?, info["expected"]?.ToString() ?? "readable, valid data",
                info["observed"]?.ToString() ?? (ex is FileNotFoundException ? "missing" : "invalid or unavailable")));
        }
        if (result != null && !binaryOnly)
        {
            var mesh = result.Mesh;
            var pose = result.Animation.SkinMatrices(0);
            foreach (string hand in new[] { "*l_hand", "*r_hand" })
                if (!mesh.Surfaces.Any(s => s.IsBolt && s.Name.Equals(hand, StringComparison.OrdinalIgnoreCase) && VehiclePose.Bolt(s, pose) != null))
                    Report(new("bolt.missing", "warning", path, hand, null, "usable hand bolt", "missing or degenerate"));
            string dir = path[..(path.LastIndexOf('/') + 1)];
            var choices = profile.Assets.SkinsIn(dir)
                .Prepend(SkinResolver.Automatic).Prepend(SkinResolver.Embedded);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var drawable = mesh.Surfaces.Where(s => !s.IsBolt && !s.Indices.IsEmpty).ToArray();
            var missingByShader = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            foreach (string choice in choices)
            {
                token.ThrowIfCancellationRequested();
                var skin = SkinResolver.Load(assets, path, choice, token);
                if (choice == SkinResolver.Automatic && skin.Path == null && skin.Warning == null) continue;
                string target = skin.Path ?? choice;
                if (!seen.Add(target)) continue;
                if (skin.Warning != null) Report(new("skin.invalid", "warning", target, "skin", null, "valid mappings", "unavailable or invalid"));
                if (skin.Path != null && MissingPortrait(profile, dir, skin.Path, assets) is { } missing)
                    Report(new("portrait.missing", "warning", target, "portrait", null, missing, "missing"));
                var visible = drawable.Where(skin.IsVisible).ToArray();
                skins.Add(new(target, visible.Length, drawable.Length - visible.Length));
                foreach (var group in visible.GroupBy(s => s.SkinName.Split('_')[0], StringComparer.OrdinalIgnoreCase))
                    if (group.Count() > 1)
                        Report(new("surface.possible_overlap", "warning", target, group.Key, null, "review visibility", $"{group.Count()} alternatives"));
                foreach (var surface in visible)
                {
                    token.ThrowIfCancellationRequested();
                    var shader = skin.Resolve(surface.SkinName, surface.Shader, false);
                    if (!missingByShader.TryGetValue(shader, out var textures))
                        missingByShader[shader] = textures = MissingTextures(profile, shader, renderer, assets).ToArray();
                    foreach (string texture in textures)
                        Report(new("texture.missing", "warning", target, surface.Name, null, texture, "missing"));
                }
            }
        }
        source.Stamp.Verify(source.Source);
        return new(path, binaryOnly, member == path ? null : member, result?.Mesh.BoneCount, result?.Mesh.LodCount,
            result?.Animation.FrameCount, skins, issues, total) { Renderer = renderer };
    }

    internal static string? MissingPortrait(GameProfile profile, string dir, string? skin, AssetResolver? assets = null)
    {
        string part = PlayerImages.SkinName(skin?.Split('|')[0] ?? "default");
        string portrait = dir + "icon_" + part;
        return Exists(profile, portrait, assets) || Exists(profile, dir + "mb2_icon_" + part, assets) ? null : portrait;
    }

    internal static IEnumerable<string> MissingTextures(GameProfile profile, string shader, GameRenderer target, AssetResolver? assets = null)
    {
        var (material, entry) = ModelMaterialResolver.Compile(profile, shader, target);
        if (entry != null && (entry.File.SourcePk3Path ?? entry.File.LoosePath) is { } source)
            assets?.TrackSource?.Invoke(source);
        return material.Passes.SelectMany(p => p.TexturePaths()).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(t => !t.StartsWith('$') && !Exists(profile, t, assets));
    }

    private static bool Exists(GameProfile profile, string path, AssetResolver? assets)
    {
        try { return (assets == null ? profile.Textures.Resolve(path) : TextureLoader.Resolve(assets, path)) != null; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException) { return false; }
    }
}
