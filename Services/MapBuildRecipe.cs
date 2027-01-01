using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace JediEdit.Services;

internal sealed record MapBuildRecipe(string Tool, string Input, string Revision, string Output, string Destination)
{
    internal static MapBuildRecipe Create(string tool, string input, ReadOnlySpan<byte> source)
    {
        if (!Path.IsPathFullyQualified(tool) ||
            !Regex.IsMatch(input, @"\A(?:[\w-]+/)*[\w-]+\.map\z", RegexOptions.IgnoreCase))
            throw new InvalidDataException("Expected an absolute local tool path and a relative map name.");
        string output = Path.ChangeExtension(input, ".bsp");
        return new(tool, input, Convert.ToHexString(SHA256.HashData(source)), output, "maps/" + Path.GetFileName(output));
    }

    private string AdditionalRevisions { get; init; } = "";

    internal MapBuildRecipe WithInputs(string[] paths, GameProfile? profile, CancellationToken token)
    {
        if (paths.Length == 0) return this with { AdditionalRevisions = "" };
        if (profile == null || paths.Length > 64)
            throw new InvalidDataException("Additional inputs need an active profile and at most 64 paths.");
        var resolver = new AssetResolver(profile);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Input, Output, Destination };
        var manifest = new StringBuilder();
        int remaining = AssetResolver.MaxAssetBytes;
        foreach (string raw in paths.Order(StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(raw) || raw.Any(char.IsControl) ||
                AssetIndex.GamePath(raw) is not { } path || !seen.Add(path))
                throw new InvalidDataException($"Unsafe or conflicting map input {raw}.");
            var loaded = DuplicateResolver.Winner(profile.Files.Where(f =>
                path.Equals(f.NormalizedPath, StringComparison.OrdinalIgnoreCase)));
            if (loaded is { IsUnavailable: true } or { HasPendingEdits: true })
                throw new InvalidDataException($"Resolve unsaved or unavailable input {path} first.");
            byte[] bytes = resolver.ReadBytes(path, remaining, token);
            remaining -= bytes.Length;
            manifest.AppendLine($"{path} / SHA-256 {Convert.ToHexString(SHA256.HashData(bytes))}");
        }
        return this with { AdditionalRevisions = manifest.ToString() };
    }

    internal string Preview => $"Build preview only\n{Tool}\n{Input} / SHA-256 {Revision}\n{AdditionalRevisions}Expected {Output} -> {Destination}";

    internal void Validate(MapBuildRecipe current, string path, ReadOnlySpan<byte> result)
    {
        if (current != this || path != Output || result.IsEmpty)
            throw new InvalidDataException("Stale recipe, unexpected path or missing BSP.");
    }
}
