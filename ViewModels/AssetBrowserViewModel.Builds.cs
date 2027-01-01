using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using JediEdit.Services.Preview;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.ViewModels;

public sealed partial class AssetBrowserViewModel
{
    internal AppSettings ScriptSettings { get; init; } = new();
    public bool CanCompileScript => CanAdd && CanReplace && !string.IsNullOrWhiteSpace(ScriptSettings.IcarusCompiler) &&
        Selected!.GamePath.EndsWith(".icarus", StringComparison.OrdinalIgnoreCase);

    internal Task CompileScriptAsync(CancellationToken token,
        Func<ProcessStartInfo, CancellationToken, Task<(int, string)>>? runner = null)
    {
        if (!CanCompileScript) throw new InvalidOperationException("Select an archived .icarus and configure a compiler.");
        return BuildSiblingAsync(".ibi", "Compile ICARUS", (fileLimits ?? FileSizeLimits.Default).TextBytes,
            async source => (await IcarusCompiler.CompileAsync(ScriptSettings, source, token, runner)).Bytes, token);
    }

    public bool CanStageNavigation => CanAdd && CanReplace &&
        Selected!.GamePath.StartsWith("maps/", StringComparison.OrdinalIgnoreCase) &&
        Selected.GamePath.EndsWith(".bsp", StringComparison.OrdinalIgnoreCase);

    internal Task StageNavigationAsync(string path, CancellationToken token)
    {
        if (!CanStageNavigation) throw new InvalidOperationException("Select an archived BSP in maps/.");
        return BuildSiblingAsync(".nav", "Stage navigation", AssetResolver.MaxAssetBytes, async source =>
        {
            var bytes = await ReadOutputAsync(path, token);
            NavigationOutput.Validate(source, bytes, token);
            return bytes;
        }, token);
    }

    private static async Task<byte[]> ReadOutputAsync(string path, CancellationToken token)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.LinkTarget != null || file.Length is <= 0 or > AssetResolver.MaxAssetBytes)
            throw new InvalidDataException("Choose a regular build output up to 64 MiB.");
        var stamp = AssetStamp.Read(path);
        using var stream = file.OpenRead();
        if (stream.Length != file.Length) throw new IOException("Build output changed.");
        byte[] bytes = new byte[file.Length];
        await stream.ReadExactlyAsync(bytes, token);
        stamp.Verify(path);
        return bytes;
    }

    private async Task BuildSiblingAsync(string extension, string label, int limit,
        Func<byte[], Task<byte[]>> build, CancellationToken token)
    {
        var row = Selected!;
        var expected = row.Change;
        var member = row.Member;
        string input = row.GamePath;
        string destination = Path.ChangeExtension(input, extension);
        var target = _all.FirstOrDefault(r => SameSource(r, member.Source) && !r.Deleted &&
            r.GamePath.Equals(destination, StringComparison.OrdinalIgnoreCase));
        var previous = target?.Change;
        if (target != null) destination = target.GamePath;
        void CheckCurrent()
        {
            token.ThrowIfCancellationRequested();
            if (Selected != row || !CanReplace || !ReferenceEquals(row.Change, expected) ||
                target != null && (target.Ambiguous || !_all.Contains(target) || !ReferenceEquals(target.Change, previous)))
                throw new InvalidDataException("Source or destination changed or ambiguous.");
            CheckTextConflict(row);
            if (target != null) CheckTextConflict(target);
            ValidatePath(member.Source, destination, target);
        }
        CheckCurrent();
        var payload = await Task.Run(async () =>
        {
            var bytes = SaveService.ReadMember(member, expected?.Payload, limit, token);
            string revision = Convert.ToHexString(SHA256.HashData(bytes));
            var result = await build(bytes);
            member.Stamp.Verify(member.Source);
            if (expected?.Payload is FileReplacement file) file.Stamp.Verify(file.Path);
            return new BuildReplacement(result, label, input, revision);
        }, token);
        CheckCurrent();
        var output = target?.Member ?? AssetMember.ArchiveRoot(member.Source, member.Stamp);
        Stage(target ?? new AssetRow(output), previous != null ? previous with { Payload = payload } :
            new AssetEdit(output, destination, payload, IsNew: target == null));
    }

    internal string? CinematicTool { get; init; }
    public bool CanTranscode => CanReplace && profile != null && Selected!.MovieHeaderObserved &&
        Selected.GamePath.EndsWith(".roq", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(CinematicTool);

    internal async Task TranscodeAsync(string input, CancellationToken token,
        Func<ProcessStartInfo, CancellationToken, Task<(int, string)>>? runner = null)
    {
        if (!CanTranscode) throw new InvalidOperationException("Choose a supported cinematic and configure FFmpeg.");
        var row = Selected!;
        var expected = row.Change;
        var game = profile!.Kind;
        string path = row.GamePath;
        var build = await Task.Run(async () =>
        {
            if (!Path.IsPathFullyQualified(CinematicTool!) || !File.Exists(CinematicTool))
                throw new FileNotFoundException("Choose a local FFmpeg executable.");
            input = Path.GetFullPath(input);
            var stamp = AssetStamp.Read(input);
            var directory = Directory.CreateTempSubdirectory("JediEdit-video-");
            try
            {
                string output = Path.Combine(directory.FullName, "movie.roq");
                var start = new ProcessStartInfo(CinematicTool)
                {
                    WorkingDirectory = directory.FullName, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                foreach (string arg in new[] { "-nostdin", "-v", "error", "-protocol_whitelist", "file", "-i", input,
                    "-vf", "pad=ceil(iw/16)*16:ceil(ih/16)*16", "-r", "30", "-c:v", "roqvideo",
                    "-c:a", "roq_dpcm", "-ar", "22050", "-ac", "2", "-fs", "67108864", output })
                    start.ArgumentList.Add(arg);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromMinutes(5));
                var (exit, log) = await (runner ?? IcarusCompiler.Execute)(start, timeout.Token);
                timeout.Token.ThrowIfCancellationRequested();
                if (exit != 0) throw new InvalidDataException($"FFmpeg exited with {exit}. {log}");
                var file = new FileInfo(output);
                if (!file.Exists || file.LinkTarget != null || file.Length is < 16 or >= 67108864)
                    throw new InvalidDataException("Missing, empty or oversized RoQ output.");
                byte[] bytes = new byte[file.Length];
                using var stream = file.OpenRead();
                await stream.ReadExactlyAsync(bytes, timeout.Token);
                var payload = new BuildReplacement(bytes, "Transcode RoQ");
                AssetFormatCheck.CheckReplacement(path, output, game, payload, timeout.Token);
                stamp.Verify(input);
                row.Member.Stamp.Verify(row.Member.Source);
                return payload;
            }
            finally { directory.Delete(true); }
        }, token);
        token.ThrowIfCancellationRequested();
        if (Selected != row || !CanTranscode || game != profile.Kind || !ReferenceEquals(row.Change, expected))
            throw new InvalidOperationException("Cinematic changed during conversion.");
        Stage(row, expected != null ? expected with { Payload = build } : new AssetEdit(row.Member, path, build));
    }
}
