using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;

namespace JediEdit.Services.Preview;

internal sealed class PlayerWatch : IDisposable
{
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly Dictionary<string, (long Due, bool Retry)> _changes = new(ProfileSettings.PathComparer);
    private readonly Action<string[]> _changed;
    private readonly Timer _timer;
    private bool _disposed;
    private readonly Lock _gate = new();
    private readonly Lock _delivery = new();

    internal PlayerWatch(IEnumerable<string> roots, IEnumerable<string> archives, Action<string[]> changed)
    {
        _changed = changed;
        _timer = new(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
        var packages = archives.ToHashSet(ProfileSettings.PathComparer);
        var loose = roots.Where(Directory.Exists).Distinct(ProfileSettings.PathComparer).ToArray();
        try
        {
            foreach (var dir in loose.Concat(packages.Select(path => Path.GetDirectoryName(path)!)).Distinct(ProfileSettings.PathComparer))
            {
                if (!Directory.Exists(dir)) continue;
                bool recursive = loose.Contains(dir, ProfileSettings.PathComparer);
                void Change(string path)
                {
                    string extension = Path.GetExtension(path).ToLowerInvariant();
                    if (packages.Contains(path) || recursive &&
                        (extension is ".glm" or ".md3" or ".gla" or ".skin" || GameImageDecoder.IsSupportedExtension(extension)
                            || Path.GetFileName(path).Equals("animation.cfg", StringComparison.OrdinalIgnoreCase)))
                        Queue(path);
                }
                Watch(dir, recursive, NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName, Change);
                // A move across the root may report only a directory creation or deletion.
                // A separate name filter identifies deleted directories even after the path is gone.
                if (recursive) Watch(dir, true, NotifyFilters.DirectoryName, Queue);
            }
        }
        catch { Dispose(); throw; }
    }

    private void Watch(string dir, bool recursive, NotifyFilters filter, Action<string> change)
    {
        var watch = new FileSystemWatcher(dir) { IncludeSubdirectories = recursive, NotifyFilter = filter };
        _watchers.Add(watch);
        watch.Created += (_, e) => change(e.FullPath);
        watch.Changed += (_, e) => change(e.FullPath);
        watch.Deleted += (_, e) => change(e.FullPath);
        watch.Renamed += (_, e) => { change(e.OldFullPath); change(e.FullPath); };
        watch.Error += (_, _) => Queue(dir);
        watch.EnableRaisingEvents = true;
    }

    internal void Queue(string path)
    {
        lock (_gate)
        {
            if (_disposed) return;
            _changes[path] = (Environment.TickCount64 + 300, false);
            Schedule();
        }
    }

    private void Schedule()
    {
        if (_changes.Count > 0) _timer.Change((int)Math.Max(1, _changes.Values.Min(c => c.Due) - Environment.TickCount64), Timeout.Infinite);
    }

    private void Flush()
    {
        lock (_delivery)
        {
            string[] ready, retry;
            lock (_gate)
            {
                if (_disposed) return;
                ready = _changes.Where(c => c.Value.Due <= Environment.TickCount64).Select(c => c.Key).ToArray();
                retry = ready.Where(path => !_changes[path].Retry).ToArray();
                foreach (string path in ready) _changes.Remove(path);
                Schedule();
            }
            if (ready.Length == 0) return;
            try { _changed(ready); }
            catch (Exception ex)
            {
                // Retry once without overwriting a newer change or faulting the timer thread.
                System.Diagnostics.Trace.TraceError("Player watch notification failed. {0}", ex.Message);
                lock (_gate)
                {
                    if (_disposed) return;
                    foreach (string path in retry) _changes.TryAdd(path, (Environment.TickCount64 + 300, true));
                    Schedule();
                }
            }
        }
    }

    public void Dispose()
    {
        lock (_delivery)
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _changes.Clear();
        }
        _timer.Dispose();
        foreach (var watcher in _watchers) watcher.Dispose();
    }

    internal static string[] Archives(GameProfile profile) => profile.ArchiveMembers.Select(m => m.Source)
        .Concat(profile.Settings.Pk3Paths).Distinct(ProfileSettings.PathComparer).ToArray();

    // Rebuild binary winners in isolation. Replacing the live profile's archive
    // entries would detach editor documents and invalidate undo history.
    internal static async Task<GameProfile> SnapshotAsync(GameProfile profile, CancellationToken token)
    {
        // The editor owns the text documents and their change subscriptions. Only binary assets are reindexed.
        var copy = new GameProfile(new() { Kind = profile.Kind, GameDirectory = profile.Settings.GameDirectory }, profile.Shaders);
        var archives = Archives(profile);
        var loose = profile.LooseSources.ToArray();
        var roots = profile.Assets.LooseRoots().Select(r => r.Path);
        if (profile.Settings.GameDirectory is { Length: > 0 } root) roots = roots.Append(root);
        var files = profile.Assets.FileSnapshot();
        await Task.Run(() =>
        {
            foreach (var path in archives)
            {
                token.ThrowIfCancellationRequested();
                if (!File.Exists(path)) continue;
                var stamp = AssetStamp.Read(path);
                using var zip = ZipFile.OpenRead(path);
                foreach (var entry in zip.Entries)
                {
                    token.ThrowIfCancellationRequested();
                    if (entry.Name.Length != 0) copy.Assets.AddFromArchiveEntry(entry.FullName, path);
                }
                stamp.Verify(path);
            }
            foreach (var (path, order) in loose) copy.Assets.RegisterLooseFile(path, order);
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint, MaxRecursionDepth = 32 };
            var scanned = new HashSet<string>(ProfileSettings.PathComparer);
            foreach (var folder in roots.Select(Path.GetFullPath).Distinct(ProfileSettings.PathComparer).OrderBy(p => p.Length))
            {
                if (!Directory.Exists(folder) || AlreadyScanned(folder)) continue;
                scanned.Add(Path.TrimEndingDirectorySeparator(folder));
                foreach (string file in Directory.EnumerateFiles(folder, "*", options))
                {
                    token.ThrowIfCancellationRequested();
                    if (!AssetIndex.IsPreviewModel(file) && !file.EndsWith(".skin", StringComparison.OrdinalIgnoreCase)) continue;
                    if (AssetIndex.GamePath(Path.GetRelativePath(folder, file)) is { } gamePath)
                        copy.Assets.DiscoverPath(gamePath);
                }
            }

            bool AlreadyScanned(string folder)
            {
                for (var parent = Directory.GetParent(folder); parent != null; parent = parent.Parent)
                    if (scanned.Contains(parent.FullName)) return true;
                return false;
            }
        }, token);
        token.ThrowIfCancellationRequested();
        copy.Files.AddRange(files);
        return copy;
    }
}
