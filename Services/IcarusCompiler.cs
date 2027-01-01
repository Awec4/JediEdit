using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace JediEdit.Services;

internal static class IcarusCompiler
{
    internal static IEnumerable<DiagnosticIssue> Messages(string source, string output)
    {
        var starts = new List<int> { 0 };
        foreach (Match newline in Regex.Matches(source, @"\r\n?|\n")) starts.Add(newline.Index + newline.Length);
        foreach (string line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var match = Regex.Match(line, @"(?:\bline\s+|script\.icarus[ \t]*[:(])(\d+)\b", RegexOptions.IgnoreCase);
            if (int.TryParse(match.Groups[1].Value, out int number) && number > 0 && number <= starts.Count)
                yield return new(DiagnosticSeverity.Warning, $"Line {number}", line, "icarus-compiler", null,
                    DiagnosticFixKind.None, null, null, null, SourceOffset: starts[number - 1]);
        }
    }

    internal static async Task<string> RunAsync(AppSettings settings, byte[] source, Func<bool> current,
        CancellationToken cancellation, Func<ProcessStartInfo, CancellationToken, Task<(int, string)>>? runner = null,
        TimeSpan? limit = null)
    {
        var result = await CompileAsync(settings, source, cancellation, runner, limit);
        if (!current()) throw new InvalidDataException("Script changed. Output discarded.");
        return $"Validated {result.Bytes.Length} bytes. {result.Log}";
    }

    internal static async Task<(byte[] Bytes, string Log)> CompileAsync(AppSettings settings, byte[] source,
        CancellationToken cancellation, Func<ProcessStartInfo, CancellationToken, Task<(int, string)>>? runner = null,
        TimeSpan? limit = null)
    {
        if (!Path.IsPathFullyQualified(settings.IcarusCompiler))
            throw new InvalidOperationException("Set an absolute IcarusCompiler path in local settings.");
        var directory = Directory.CreateTempSubdirectory("JediEdit-");
        try
        {
            string input = Path.Combine(directory.FullName, "script.icarus");
            string output = Path.Combine(directory.FullName, "script.ibi");
            await File.WriteAllBytesAsync(input, source, cancellation);
            var start = new ProcessStartInfo(settings.IcarusCompiler)
            {
                WorkingDirectory = directory.FullName, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            foreach (string arg in settings.IcarusArguments)
                start.ArgumentList.Add(arg.Replace("{input}", input).Replace("{output}", output));
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(limit ?? TimeSpan.FromSeconds(30));
            var (exit, log) = await (runner ?? Execute)(start, timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            if (exit != 0) throw new InvalidDataException($"Compiler exited with {exit}. {log}");
            var file = new FileInfo(output);
            if (!file.Exists && !settings.IcarusArguments.Any(a => a.Contains("{input}")))
                throw new InvalidDataException("The compiler did not write script.ibi. Add {input} to the ICARUS compiler " +
                    $"arguments in Settings > Defaults > Local tools. {log}");
            if (!file.Exists || file.LinkTarget != null || file.Length is < 8 or > IbiReader.Limit)
                throw new InvalidDataException($"Missing or invalid script.ibi. {log}");
            using var stream = file.OpenRead();
            byte[] bytes = new byte[file.Length];
            await stream.ReadExactlyAsync(bytes, timeout.Token);
            IbiReader.Inspect(bytes);
            if (!File.ReadAllBytes(input).AsSpan().SequenceEqual(source))
                throw new InvalidDataException("Compiler changed the script.");
            return (bytes, log);
        }
        finally { await DeleteFolderAsync(directory); }
    }

    // Folders that a tool still held when its run ended.
    private static readonly ConcurrentDictionary<string, bool> Leftovers = new();

    // A leftover temporary folder must not hide the result or the original error. It is logged,
    // and the next run tries again because the tool has usually ended by then.
    internal static async Task DeleteFolderAsync(DirectoryInfo folder)
    {
        foreach (string path in Leftovers.Keys)
            if (TryDelete(path) == null) Leftovers.TryRemove(path, out _);
        string? error = null;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            error = TryDelete(folder.FullName);
            if (error == null) return;
            await Task.Delay(100);
        }
        Leftovers[folder.FullName] = true;
        Trace.TraceWarning($"Could not remove {folder.FullName}: {error}");

        static string? TryDelete(string path)
        {
            try { Directory.Delete(path, true); }
            catch (DirectoryNotFoundException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ex.Message; }
            return null;
        }
    }

    internal static async Task<(int, string)> Execute(ProcessStartInfo start, CancellationToken token)
    {
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start compiler.");
        var stdout = Drain(process.StandardOutput);
        var stderr = Drain(process.StandardError);
        try
        {
            await process.WaitForExitAsync(token);
            return (process.ExitCode, await stdout + "\n" + await stderr);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { }
            // Windows locks the working directory until the process is gone.
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try { await process.WaitForExitAsync(limit.Token); }
            catch (OperationCanceledException)
            {
                Trace.TraceWarning($"{start.FileName} (process {process.Id}) is still running after it was stopped.");
            }
            throw;
        }

        async Task<string> Drain(StreamReader reader)
        {
            var text = new StringBuilder();
            char[] buffer = new char[2048];
            int count;
            while ((count = await reader.ReadAsync(buffer, token)) > 0)
                text.Append(buffer, 0, Math.Min(count, 16384 - text.Length));
            return text.ToString();
        }
    }
}
