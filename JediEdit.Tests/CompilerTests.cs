using System;
using System.IO;
using System.Threading.Tasks;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public sealed class CompilerTests
{
    [Fact]
    public void SettingsRetainCompilerArgumentsWithSpaces()
    {
        var vm = new ViewModels.SettingsDialogViewModel(new AppSettings
        {
            IcarusCompiler = "tool path", IcarusArguments = ["one argument", "{input}", "{output}"]
        }, [], null);
        var saved = vm.BuildSettings();
        Assert.Equal("tool path", saved.IcarusCompiler);
        Assert.Equal(new[] { "one argument", "{input}", "{output}" }, saved.IcarusArguments);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \r\n ")]
    public void ClearedArgumentsRestoreTheDefault(string text)
    {
        var vm = new ViewModels.SettingsDialogViewModel(new AppSettings(), [], null) { CompilerArguments = text };
        Assert.Equal(new[] { "{input}" }, vm.BuildSettings().IcarusArguments);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    public void SavedEmptyArgumentsLoadTheDefault(string json)
    {
        var settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>($$"""{"IcarusArguments":{{json}}}""");
        Assert.Equal(new[] { "{input}" }, settings!.IcarusArguments);
    }

    [Fact]
    public async Task MissingOutputWithoutInputArgumentNamesTheSetting()
    {
        var settings = new AppSettings { IcarusCompiler = Path.GetFullPath("fake"), IcarusArguments = ["-v"] };
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => IcarusCompiler.CompileAsync(settings, [1],
            TestContext.Current.CancellationToken, (_, _) => Task.FromResult((0, "log"))));
        Assert.Contains("Add {input}", error.Message);
    }

    [Fact]
    public void CompilerLocationsRespectMixedLineEndings()
    {
        var issue = Assert.Single(IcarusCompiler.Messages("a\r\nb\nc", "note\nline 3 bad\nline 9 unknown"));
        Assert.Equal(5, issue.SourceOffset);
        var ibize = Assert.Single(IcarusCompiler.Messages("one\ntwo", @"temp\script.icarus (2) : error: command"));
        Assert.Equal(4, ibize.SourceOffset);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CanceledOrTimedOutCompilerDoesNotPublish(bool cancel)
    {
        var settings = new AppSettings { IcarusCompiler = Path.GetFullPath("fake") };
        using var stop = new System.Threading.CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => IcarusCompiler.RunAsync(settings, [1], () => true,
            stop.Token, async (_, token) =>
            {
                if (cancel) stop.Cancel();
                await Task.Delay(-1, token);
                return (0, "");
            }, TimeSpan.FromMilliseconds(50)));
    }

    [Fact]
    public async Task LockedFolderDoesNotHideCancellation()
    {
        var settings = new AppSettings { IcarusCompiler = Path.GetFullPath("fake") };
        using var stop = new System.Threading.CancellationTokenSource();
        FileStream? held = null;
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => IcarusCompiler.CompileAsync(settings, [1],
                stop.Token, (start, token) =>
                {
                    held = new FileStream(Path.Combine(start.WorkingDirectory, "held"), FileMode.CreateNew,
                        FileAccess.Write, FileShare.None);
                    stop.Cancel();
                    return Task.FromCanceled<(int, string)>(token);
                }));
        }
        finally
        {
            string folder = Path.GetDirectoryName(held!.Name)!;
            held.Dispose();
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    private sealed class WarningListener : System.Diagnostics.TraceListener
    {
        internal System.Collections.Concurrent.ConcurrentQueue<string> Messages { get; } = new();
        public override void Write(string? message) { }
        public override void WriteLine(string? message) => Messages.Enqueue(message ?? "");
    }

    [Fact]
    public async Task LeftoverFolderIsLoggedAndRemovedByTheNextRun()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "An open file only blocks deletion on Windows");
        var folder = Directory.CreateTempSubdirectory("JediEdit-");
        var warnings = new WarningListener();
        System.Diagnostics.Trace.Listeners.Add(warnings);
        try
        {
            using (new FileStream(Path.Combine(folder.FullName, "held"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await IcarusCompiler.DeleteFolderAsync(folder);
            Assert.True(Directory.Exists(folder.FullName));
            Assert.Contains(warnings.Messages, m => m.Contains(folder.FullName));
            await IcarusCompiler.DeleteFolderAsync(Directory.CreateTempSubdirectory("JediEdit-"));
            Assert.False(Directory.Exists(folder.FullName));
        }
        finally
        {
            System.Diagnostics.Trace.Listeners.Remove(warnings);
            if (Directory.Exists(folder.FullName)) folder.Delete(true);
        }
    }

    [Fact]
    public async Task StoppedToolExitsBeforeItsFolderIsDeleted()
    {
        bool windows = OperatingSystem.IsWindows();
        var settings = new AppSettings
        {
            IcarusCompiler = windows ? Path.Combine(Environment.SystemDirectory, "ping.exe") : "/bin/sleep",
            IcarusArguments = windows ? ["-n", "30", "127.0.0.1"] : ["30"]
        };
        string folder = "";
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => IcarusCompiler.CompileAsync(settings, [1],
            TestContext.Current.CancellationToken, (start, token) =>
            {
                folder = start.WorkingDirectory;
                return IcarusCompiler.Execute(start, token);
            }, TimeSpan.FromMilliseconds(500)));
        Assert.NotEmpty(folder);
        Assert.False(Directory.Exists(folder));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("truncated")]
    [InlineData("changed")]
    [InlineData("failed")]
    [InlineData("valid")]
    public async Task OnlyFreshSuccessfulOutputPasses(string mode)
    {
        var settings = new AppSettings { IcarusCompiler = Path.GetFullPath("fake") };
        var task = IcarusCompiler.RunAsync(settings, [42], () => mode != "changed",
            TestContext.Current.CancellationToken, (start, _) =>
            {
                Assert.False(start.UseShellExecute);
                Assert.Equal(42, File.ReadAllBytes(start.ArgumentList[0])[0]);
                byte[] bytes = new byte[17];
                "IBI\0"u8.CopyTo(bytes);
                System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(4), 1.57f);
                if (mode != "missing") File.WriteAllBytes(Path.Combine(start.WorkingDirectory, "script.ibi"),
                    mode == "truncated" ? bytes[..6] : bytes);
                return Task.FromResult((mode == "failed" ? 1 : 0, "log"));
            });
        if (mode == "valid") Assert.Contains("Validated", await task);
        else await Assert.ThrowsAsync<InvalidDataException>(() => task);
    }
}
