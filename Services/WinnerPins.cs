using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;

namespace JediEdit.Services;

internal sealed record WinnerTarget(string Path, string? Block = null, int Index = -1, bool Model = false)
{
    internal static WinnerTarget From(GameEntry entry, ProfileSettings settings) =>
        new(PackageBundle.GamePath(entry.File, settings), entry.BlockPath, entry.BlockPath == null ? entry.BlockIndex : -1);

    public override string ToString() => Path + (Block != null ? " · " + Block : Index >= 0 ? $" · #{Index + 1}" : "");

    internal GameEntry? Entry(GameProfile profile)
    {
        if (Block != null && System.IO.Path.GetExtension(Path).ToLowerInvariant() is ".shader" or ".mtr")
            return profile.Shaders.Resolve(Block, Path.EndsWith(".mtr", StringComparison.OrdinalIgnoreCase)
                ? GameRenderer.Rend2 : GameRenderer.Classic);
        var file = DuplicateResolver.Winner(profile.Files.Where(f =>
            string.Equals(PackageBundle.GamePath(f, profile.Settings), Path, StringComparison.OrdinalIgnoreCase)));
        if (file == null) return null;
        if (file.IsUnavailable || file.IsUnloadedBinary) throw new InvalidDataException($"Cannot read {Path}.");
        if (Block == null && Index < 0) return new(file);
        return GameEntry.ForBlocks(file, false, true).FirstOrDefault(e => Block != null
            ? string.Equals(e.BlockPath, Block, StringComparison.OrdinalIgnoreCase) : e.BlockIndex == Index);
    }

    internal WinnerState? Inspect(GameProfile profile, TemplateService templates)
    {
        if (Model)
        {
            if (AssetIndex.GamePath(Path) == null || System.IO.Path.GetExtension(Path).ToLowerInvariant() is not (".md3" or ".glm"))
                throw new InvalidDataException("Enter a relative GLM or MD3 game path.");
            if (new AssetResolver(profile).Resolve(Path) is not { } source) return null;
            var model = PackageBundle.PlanModel(profile, templates, source);
            return new(Path, System.IO.Path.GetFileName(source.ArchivePath) ?? "loose", model.RootHash, model.Missing.ToArray());
        }
        if (Entry(profile) is not { } entry) return null;
        var plan = PackageBundle.Plan(profile, templates, [entry.File], true);
        return new(PackageBundle.GamePath(entry.File, profile.Settings), System.IO.Path.GetFileName(entry.File.SourcePk3Path) ?? "loose",
            plan.RootHash, plan.Missing.ToArray());
    }
}

internal sealed record WinnerState(string Path, string Source, string Hash, string[] Missing);
internal sealed record Pin(WinnerTarget Target, WinnerState State);
internal sealed record PinCheck(Pin Original, WinnerState? Current, string? Error = null)
{
    internal IEnumerable<string> Changes()
    {
        if (Error != null) { yield return Error; yield break; }
        if (Current == null) { yield return "Removed asset"; yield break; }
        var before = Original.State;
        if (before.Source != Current.Source || before.Path != Current.Path)
            yield return $"Changed winner · {before.Source}/{before.Path} → {Current.Source}/{Current.Path}";
        if (before.Hash != Current.Hash) yield return "Changed content";
        foreach (var missing in Current.Missing.Except(before.Missing)) yield return "New missing reference · " + missing;
        foreach (var resolved in before.Missing.Except(Current.Missing)) yield return "Resolved reference · " + resolved;
    }

    public override string ToString() => $"{Original.Target} ({Original.State.Source})\n" +
        string.Join("\n", Changes().DefaultIfEmpty("Unchanged"));
}

internal sealed class WinnerPins
{
    private readonly string _path;
    private List<Pin> _pins;

    internal WinnerPins(Guid profile, string? directory = null)
    {
        _path = Path.Combine(directory ?? ProfileStore.StoreDirectory, $"winners-{profile:N}.json");
        _pins = JsonStore.Load<List<Pin>>(_path, out var problem, pins =>
        {
            if (pins.Any(p => p?.Target?.Path == null || p.State is not { Path: not null, Source: not null, Hash: not null, Missing: not null }))
                throw new InvalidDataException("Invalid asset pins.");
        }) ?? [];
        if (problem != null) throw new InvalidDataException(problem);
    }

    internal List<PinCheck> Check(GameProfile profile, TemplateService templates) => _pins.Select(pin =>
    {
        try { return new PinCheck(pin, pin.Target.Inspect(profile, templates)); }
        catch (Exception ex) { return new PinCheck(pin, null, "Check failed · " + ex.Message); }
    }).ToList();

    internal void Accept(IEnumerable<PinCheck> checks)
    {
        var next = _pins.ToList();
        foreach (var check in checks.Where(c => c.Error == null))
        {
            next.RemoveAll(p => p.Target == check.Original.Target);
            if (check.Current != null) next.Add(new(check.Original.Target, check.Current));
        }
        if (!JsonStore.Save(_path, next)) throw new IOException("Could not save pinned assets.");
        _pins = next;
    }
}
