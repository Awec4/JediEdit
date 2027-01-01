using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Services.Preview;

namespace JediEdit.Services;

internal sealed record SkeletalRecipe(string Car, string[] Sources, string Mesh, string Animation)
{
    // Only accept the self-contained dotXSI dialect. Includes, base directory
    // overrides and external skeleton references must never reach the converter.
    internal static SkeletalRecipe Parse(string path, byte[] bytes)
    {
        const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        const string stem = @"models/(?:[a-z0-9_-]+/)*[a-z0-9_-]+";
        const string number = @"[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)";
        if (!Regex.IsMatch(ArchivePaths.Destination(path), $@"\A{stem}\.car\z", options) ||
            bytes.Length > FileSizeLimits.MiB || bytes.Any(b => b > 126 || b < 32 && b is not (9 or 10 or 13)))
            throw new InvalidDataException("Expected an ASCII CAR recipe under models/.");
        var sources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? animation = null;
        bool grabbed = false;
        foreach (var raw in Encoding.ASCII.GetString(bytes).Split(['\r', '\n']))
        {
            string line = raw.Trim();
            if (line.Length > 4096) throw new InvalidDataException("CAR line too long.");
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
            if (Regex.IsMatch(line, $@"\A\$(aseanimgrabinit|aseanimgrabfinalize|keepmotion|scale\s+{number}|pcj\s+[a-z0-9_.*-]+)\z", options))
                continue;
            var grab = Regex.Match(line, $@"\A\$aseanimgrab\s+({stem}\.xsi)(?:\s+-(?:loop\s+-?[0-9]+|framespeed\s+{number}|enum\s+[a-z0-9_]+))*\z", options);
            if (grab.Success)
            {
                grabbed = true;
                sources.Add(ArchivePaths.Destination(grab.Groups[1].Value));
                continue;
            }
            var convert = Regex.Match(line, $@"\A\$aseanimconvertmdx_noask\s+({stem})(?:\.xsi)?\s+-makeskel\s+({stem})(?:\s+-origin(?:\s+{number}){{3}})?\z", options);
            if (!convert.Success || animation != null)
                throw new InvalidDataException("Unsupported or unsafe CAR directive. Use a self-contained dotXSI recipe.");
            sources.Add(ArchivePaths.Destination(convert.Groups[1].Value + ".xsi"));
            animation = ArchivePaths.Destination(convert.Groups[2].Value + ".gla");
        }
        if (!grabbed || animation == null || animation.Length - 4 >= 64 || sources.Count > 256)
            throw new InvalidDataException("Expected animation grabs, up to 256 XSI files and a short -makeskel path.");
        return new(path, sources.ToArray(), Path.ChangeExtension(path, ".glm"), animation);
    }

    internal async Task<(byte[] Mesh, byte[] Animation)> RunAsync(string tool, Dictionary<string, byte[]> inputs,
        CancellationToken token, Func<ProcessStartInfo, CancellationToken, Task<(int, string)>>? runner)
    {
        if (!Path.IsPathFullyQualified(tool) || !File.Exists(tool))
            throw new FileNotFoundException("Configure an absolute G2C CLI path.");
        token.ThrowIfCancellationRequested();
        var folder = Directory.CreateTempSubdirectory("JediEdit-G2C-");
        string root = folder.FullName;
        try
        {
            foreach (string name in Sources.Prepend(Car))
            {
                string target = Path.Combine(root, name);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await File.WriteAllBytesAsync(target, inputs[name], token);
            }
            var output = Directory.CreateDirectory(Path.Combine(root, "output"));
            var start = new ProcessStartInfo(tool)
            {
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            foreach (string arg in new[] { "build", Path.Combine(root, Car), "-basedir", root,
                "-outdir", output.FullName, "-nocache", "-newskel", "-only", "gla,glm" })
                start.ArgumentList.Add(arg);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            var (exit, log) = await (runner ?? IcarusCompiler.Execute)(start, timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            if (exit != 0) throw new InvalidDataException($"G2C exited with {exit}. {log}");
            foreach (var (name, original) in inputs)
            {
                using var stream = File.OpenRead(Path.Combine(root, name));
                if (stream.Length != original.Length ||
                    !(await SHA256.HashDataAsync(stream, timeout.Token)).AsSpan().SequenceEqual(SHA256.HashData(original)))
                    throw new InvalidDataException($"Converter modified {name}.");
            }

            // Names the files of a converter version that uses another output layout.
            string Written()
            {
                var files = Directory.EnumerateFiles(root, "*", new EnumerationOptions
                        { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
                    .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
                    .Where(f => !inputs.Keys.Contains(f, StringComparer.OrdinalIgnoreCase))
                    .Order(StringComparer.Ordinal).Take(8).ToArray();
                return files.Length == 0 ? "no files" : string.Join(", ", files);
            }

            async Task<byte[]> Reopen(string name)
            {
                var file = new FileInfo(Path.Combine(output.FullName, Path.GetFileName(name)));
                if (output.LinkTarget != null || !file.Exists || file.LinkTarget != null ||
                    file.Length is <= 0 or > AssetResolver.MaxAssetBytes)
                    throw new InvalidDataException($"Missing or invalid {name}. Converter wrote {Written()}. {log}");
                using var stream = file.OpenRead();
                byte[] bytes = new byte[file.Length];
                await stream.ReadExactlyAsync(bytes, timeout.Token);
                return bytes;
            }

            byte[] glm = await Reopen(Mesh), gla = await Reopen(Animation);
            var mesh = ModelValidation.ReadMesh(Mesh, glm, 0, timeout.Token);
            var rig = GlaReader.ReadOwned(gla, timeout.Token);
            string identity = Encoding.ASCII.GetString(gla, 8, 64).Split('\0')[0].Replace('\\', '/');
            if (!mesh.GlaPath.Equals(Animation, StringComparison.OrdinalIgnoreCase) ||
                !identity.Equals(Animation[..^4], StringComparison.OrdinalIgnoreCase) ||
                rig.Bones.Length != mesh.BoneCount || !mesh.Surfaces.Any(s => s.Indices.Length > 0))
                throw new InvalidDataException("Expected a nonempty GLM and matching GLA path, identity and bone count.");
            foreach (var surface in mesh.Surfaces)
            {
                for (int i = 0; i < surface.Indices.Length; i += 3)
                {
                    var a = surface.Vertices[surface.Indices[i]].Position;
                    var b = surface.Vertices[surface.Indices[i + 1]].Position;
                    var c = surface.Vertices[surface.Indices[i + 2]].Position;
                    float areaSquared = Vector3.Cross(b - a, c - a).LengthSquared();
                    if (!float.IsFinite(areaSquared) || areaSquared == 0)
                        throw new InvalidDataException($"Invalid triangle {i / 3} in {surface.Name}.");
                }
            }
            rig.ValidatePlayback(timeout.Token);
            return (glm, gla);
        }
        finally { await IcarusCompiler.DeleteFolderAsync(folder); }
    }
}
