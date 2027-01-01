using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.ViewModels;

public sealed partial class AssetBrowserViewModel
{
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
