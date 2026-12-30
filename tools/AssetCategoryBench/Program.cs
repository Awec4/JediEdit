using System.Diagnostics;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
var profiles = ProfileStore.Load(out var problem);
if (problem != null) throw new InvalidOperationException(problem);
if (args.Length != 1 || !int.TryParse(args[0], out int index) || index < 0 || index >= profiles.Count)
{
    Console.WriteLine("Pass the zero-based saved profile number.");
    for (int i = 0; i < profiles.Count; i++)
        Console.WriteLine($"{i}  {profiles[i].Name}  {profiles[i].Pk3Paths.Count} archives");
    return args.Length == 0 ? 0 : 2;
}

var timer = Stopwatch.StartNew();
var profile = new GameProfile(profiles[index]);
var failures = new ProfileLoader().LoadSavedPaths(profile);
var loaded = timer.Elapsed;
var templates = TemplateService.Default.Value;
profile.Assets.Catalog = templates.Categories;
var prepared = timer.Elapsed;
profile.Assets.Categories.WarmEffects();
var warmed = timer.Elapsed;
var entries = profile.BuildEntries(templates).ToList();
var built = timer.Elapsed;
var browser = new AssetBrowserViewModel(profile);
await browser.LoadAsync(default);
var ready = timer.Elapsed;
Console.WriteLine($"Load {loaded.TotalMilliseconds:F2} ms, templates {(prepared - loaded).TotalMilliseconds:F2} ms, " +
    $"warm {(warmed - prepared).TotalMilliseconds:F2} ms, entries {(built - warmed).TotalMilliseconds:F2} ms, " +
    $"profile {built.TotalMilliseconds:F2} ms, browser {(ready - built).TotalMilliseconds:F2} ms, total {ready.TotalMilliseconds:F2} ms");
Console.WriteLine($"{profile.Settings.Pk3Paths.Count} archive paths, {failures.Count} load failures, " +
    $"{entries.Count} entries, {browser.Rows.Count} browser rows");
if (browser.Rows.Count == 0) return 1;

foreach (var type in browser.AssetTypes.Skip(1))
{
    long start = Stopwatch.GetTimestamp();
    browser.AssetType = type;
    Console.WriteLine($"{type}  {browser.Rows.Count} rows, type selection {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F2} ms");
    var options = browser.Categories.Skip(1).ToArray();
    if (options.Length < 2) continue;
    Measure("cold", 0, 1);
    Measure("first cycle", 1, options.Length);
    Measure("repeat", 1, options.Length * 3);

    void Measure(string label, int offset, int count)
    {
        int matches = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        long timestamp = Stopwatch.GetTimestamp();
        for (int i = 0; i < count; i++)
        {
            browser.Category = options[(i + offset) % options.Length];
            matches += browser.Rows.Count;
        }
        double ms = Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds / count;
        long bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / count;
        Console.WriteLine($"  {label,-12} {ms,8:F2} ms, {bytes,10} B per switch, {matches} total matches");
    }
}
// Verify ordered matches outside the timed passes, including duplicate sources.
using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
foreach (var type in browser.AssetTypes.Skip(1))
{
    browser.AssetType = type;
    foreach (var option in browser.Categories.Skip(1))
    {
        browser.Category = option;
        hash.AppendData(Encoding.UTF8.GetBytes($"{type} {option.Id} {browser.Rows.Count}\n"));
        foreach (var row in browser.Rows)
            hash.AppendData(Encoding.UTF8.GetBytes($"{row.Member.Source}\t{row.Member.Index}\t{row.GamePath}\n"));
    }
}
Console.WriteLine($"Ordered matches {Convert.ToHexString(hash.GetHashAndReset())}");
GC.KeepAlive(entries);
return failures.Count == 0 ? 0 : 1;
