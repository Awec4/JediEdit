using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class AssetBrowserViewModel
{
    private readonly CancellationTokenSource _formatCancellation = new();
    private bool _formatOnly;
    internal Task FormatChecks { get; private set; } = Task.CompletedTask;

    public bool FormatOnly
    {
        get => _formatOnly;
        set { this.RaiseAndSetIfChanged(ref _formatOnly, value); ApplyFilter(); }
    }

    internal void CancelBackgroundWork()
    {
        CancelFilter();
        _formatCancellation.Cancel();
    }

    private readonly record struct Request(AssetRow Row, AssetEdit? Edit, string Path, int Size);

    private void CheckFormats(IEnumerable<AssetRow> rows, CancellationToken cancellation = default)
    {
        var requests = rows.Where(r => !r.IsRoot && !r.Deleted)
            .Select(r => new Request(r, r.Change, r.GamePath, AssetFormatCheck.HeaderSize(r.GamePath)))
            .Where(r => r.Size >= 0).ToArray();
        if (requests.Length == 0) return;
        var task = CheckFormatsAsync(requests, cancellation);
        FormatChecks = FormatChecks.IsCompleted ? task : Task.WhenAll(FormatChecks, task);
    }

    private async Task CheckFormatsAsync(Request[] requests, CancellationToken cancellation)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, _formatCancellation.Token);
        var token = linked.Token;
        try
        {
            // Finish publishing the inventory before even a small scan can update a row.
            await Task.Yield();
            var warnings = await Task.Run(() => ReadHeaders(requests, profile?.Kind, token), token);
            token.ThrowIfCancellationRequested();
            foreach (var (request, message, observed) in warnings)
            {
                // A replacement, rename or revert may have finished before the inventory scan.
                if (ReferenceEquals(request.Row.Change, request.Edit))
                    request.Row.SetFormatWarning(message, observed);
            }
            this.RaisePropertyChanged(nameof(CanReplace));
            this.RaisePropertyChanged(nameof(CanTranscode));
            this.RaisePropertyChanged(nameof(CanDuplicate));
            if (FormatOnly) ApplyFilter();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested) Status = $"Could not finish format checks. {ex.Message}";
        }
    }

    private static List<(Request, string, bool)> ReadHeaders(Request[] requests, GameKind? game, CancellationToken token)
    {
        var warnings = new List<(Request, string, bool)>();
        byte[] buffer = new byte[AssetFormatCheck.Limit];
        foreach (var group in requests.GroupBy(r => r.Row.Member.Source, ProfileSettings.PathComparer))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                // Read each central directory once, including for archives with duplicate names.
                group.First().Row.Member.Stamp.Verify(group.Key);
                using var source = group.Any(r => r.Edit?.Payload == null && r.Row.Member.Archived)
                    ? Open(group.Key) : null;
                using var archive = source == null ? null : new ZipArchive(source, ZipArchiveMode.Read);
                foreach (var request in group)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        using var input = OpenInput(request, archive);
                        if (AssetFormatCheck.IsCinematic(request.Path))
                        {
                            int count = input.ReadAtLeast(buffer.AsSpan(0, request.Size), request.Size, false);
                            var probe = AssetFormatCheck.ProbeMovie(request.Path, buffer.AsSpan(0, count),
                                request.Edit?.Payload?.Length ?? request.Row.Member.Size, game);
                            warnings.Add((request, probe.Message, probe.Observed));
                        }
                        else if (AssetFormatCheck.Read(request.Path, input, buffer, request.Size) is { } message)
                            warnings.Add((request, message, false));
                    }
                    catch (Exception ex) when (Unreadable(ex)) { } // An unreadable member proves no format mismatch.
                }
            }
            catch (Exception ex) when (Unreadable(ex)) { } // Continue with other sources.
        }
        return warnings;
    }

    private static bool Unreadable(Exception ex) =>
        ex is InvalidDataException or IOException or UnauthorizedAccessException or NotSupportedException;

    private static FileStream Open(string path) =>
        File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private static Stream OpenInput(Request request, ZipArchive? archive)
    {
        if (request.Edit?.Payload is MemoryReplacement memory) return new MemoryStream(memory.Bytes, false);
        if (request.Edit?.Payload is FileReplacement file)
        {
            file.Stamp.Verify(file.Path);
            return Open(file.Path);
        }
        var member = request.Row.Member;
        if (archive == null) return Open(member.Source);
        SaveService.CheckMember(member, archive);
        return archive.Entries[member.Index!.Value].Open();
    }
}
