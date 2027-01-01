using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using static System.Buffers.Binary.BinaryPrimitives;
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
        // The game addresses maps/mp/name.bsp as mp/name. Only sources kept elsewhere lose their folder.
        string name = output.StartsWith("maps/", StringComparison.OrdinalIgnoreCase) ? output[5..] : Path.GetFileName(output);
        return new(tool, input, Convert.ToHexString(SHA256.HashData(source)), output, "maps/" + name);
    }

    private string AdditionalRevisions { get; init; } = "";

    internal MapBuildRecipe WithInputs(string[] paths, GameProfile? profile, CancellationToken token,
        Action<string, byte[]>? capture = null)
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
            var source = resolver.Resolve(path) ?? throw new FileNotFoundException("Asset not found.", path);
            // Loose files often keep only their filename as the entry path. Match the file that will be read.
            if (profile.Files.Any(f => (f.IsUnavailable || f.HasPendingEdits) && (source.ArchivePath != null
                ? ProfileSettings.PathComparer.Equals(f.SourcePk3Path, source.ArchivePath) &&
                    path.Equals(f.NormalizedPath, StringComparison.OrdinalIgnoreCase)
                : f.LoosePath != null && ProfileSettings.PathComparer.Equals(
                    Path.GetFullPath(f.LoosePath), Path.GetFullPath(source.LoosePath!)))))
                throw new InvalidDataException($"Resolve unsaved or unavailable input {path} first.");
            byte[] bytes = AssetResolver.ReadSource(source, remaining, token);
            remaining -= bytes.Length;
            capture?.Invoke(path, bytes);
            manifest.AppendLine($"{path} / SHA-256 {Convert.ToHexString(SHA256.HashData(bytes))}");
        }
        return this with { AdditionalRevisions = manifest.ToString() };
    }

    internal async Task<(byte[] Bytes, MapBuildRecipe Frozen)> BuildAsync(byte[] source, string[] inputs, GameProfile? profile, CancellationToken token,
        Func<ProcessStartInfo, CancellationToken, Task<(int, string)>>? runner = null)
    {
        if (!File.Exists(Tool)) throw new FileNotFoundException("Configure a local map compiler.", Tool);
        var directory = Directory.CreateTempSubdirectory("JediEdit-map-");
        try
        {
            string root = Path.Combine(directory.FullName, "base");
            void Write(string path, byte[] bytes)
            {
                string target = Path.GetFullPath(path, root);
                if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    throw new InvalidDataException("Map input escaped the build folder.");
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
                file.Write(bytes);
            }
            Write(Input, source);
            var frozen = WithInputs(inputs, profile, token, Write);
            string output = Path.Combine(root, Output);
            if (File.Exists(output)) throw new InvalidDataException("BSP already exists in build folder.");
            var start = new ProcessStartInfo(Tool)
            {
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            foreach (string arg in new[] { "-game", "ja", "-fs_basepath", directory.FullName, "-bsp", Path.Combine(root, Input) })
                start.ArgumentList.Add(arg);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            var (exit, log) = await (runner ?? IcarusCompiler.Execute)(start, timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            if (exit != 0) throw new InvalidDataException($"Map compiler exited with {exit}. {log}");
            var file = new FileInfo(output);
            for (var parent = file.Directory; parent != null && parent.FullName != directory.FullName; parent = parent.Parent)
                if (parent.LinkTarget != null) throw new InvalidDataException("Linked output folder.");
            if (!file.Exists || file.LinkTarget != null || file.Length is < 152 or > AssetResolver.MaxAssetBytes)
                throw new InvalidDataException($"Missing or invalid BSP. {log}");
            byte[] result = new byte[file.Length];
            using (var stream = file.OpenRead()) await stream.ReadExactlyAsync(result, timeout.Token);
            void VerifyCopy(string path, byte[] original)
            {
                var copy = new FileInfo(Path.Combine(root, path));
                if (!copy.Exists || copy.LinkTarget != null || copy.Length != original.Length)
                    throw new InvalidDataException($"Compiler changed {path}.");
                using var stream = copy.OpenRead();
                if (!SHA256.HashData(stream).AsSpan().SequenceEqual(SHA256.HashData(original)))
                    throw new InvalidDataException($"Compiler changed {path}.");
            }
            VerifyCopy(Input, source);
            frozen.Validate(WithInputs(inputs, profile, token, VerifyCopy), Output, result);
            CheckBsp(result);
            return (result, frozen);
        }
        finally { await IcarusCompiler.DeleteFolderAsync(directory); }
    }

    private static void CheckBsp(ReadOnlySpan<byte> data)
    {
        const int header = 8 + 18 * 8;
        if (!data.StartsWith("RBSP"u8) || ReadInt32LittleEndian(data[4..]) != 1)
            throw new InvalidDataException("Expected RBSP version 1.");
        for (int i = 8; i < header; i += 8)
        {
            int offset = ReadInt32LittleEndian(data[i..]), size = ReadInt32LittleEndian(data[(i + 4)..]);
            if (size < 0 || offset < 0 || offset > data.Length - size || size > 0 && offset < header ||
                i == 8 && size == 0)
                throw new InvalidDataException("Invalid BSP lump range or missing entities.");
        }
    }

    internal string Preview => $"Build preview only\n{Tool}\n{Input} / SHA-256 {Revision}\n{AdditionalRevisions}Expected {Output} -> {Destination}";

    internal void Validate(MapBuildRecipe current, string path, ReadOnlySpan<byte> result)
    {
        if (current != this || path != Output || result.IsEmpty)
            throw new InvalidDataException("Stale recipe, unexpected path or missing BSP.");
    }
}
