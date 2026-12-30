using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.ViewModels;

/// <summary>Maps include local issues from each team and class once, even across aliases.</summary>
internal sealed class LinkedFileDiagnostics
{
    public HashSet<EntryRowViewModel> Sources { get; } = [];
    public List<DiagnosticIssue> Missing { get; } = [];

    public static bool IsSource(GameFile file) =>
        file.Extension is ".mbch" or ".scl" or ".team" or ".mbtc" or ".siege";

    public static void RefreshAfterEdit(List<EntryRowViewModel> rows, GameFile file)
    {
        if (!IsSource(file)) return;
        if (file.Extension is ".mbch" or ".scl")
        {
            var changed = rows.Find(r => r.Entry.File == file);
            if (changed?.ClassAliases == null) return;
            // Most edits change only the issues, leaving every reference intact.
            if (changed.ClassAliases.SequenceEqual(MapLink.FileAliases(file, file.Document),
                    StringComparer.OrdinalIgnoreCase))
            {
                foreach (var row in rows)
                    if (row.LinkedFiles?.Sources.Contains(changed) == true) row.RefreshLinkedIssues();
                return;
            }
        }
        Rebuild(rows);
    }

    public static void Rebuild(List<EntryRowViewModel> rows)
    {
        if (!rows.Exists(r => r.Extension is ".team" or ".mbtc" or ".siege")) return;
        var candidates = new Dictionary<(string, string), EntryRowViewModel>();
        foreach (var row in rows)
        {
            var file = row.Entry.File;
            string? kind = AssetReferences.TargetKind(file);
            if (row.Entry.IsShadowed || kind is not ("team" or "mbch" or "scl")) continue;
            var aliases = MapLink.FileAliases(file, file.Document);
            if (file.Extension is ".mbch" or ".scl") row.ClassAliases = aliases;
            foreach (string alias in aliases)
            {
                var key = AssetReferences.KeyOf(new(kind, alias));
                if (!candidates.TryGetValue(key, out var previous) ||
                    DuplicateResolver.Winner([previous.Entry.File, file]) == file)
                    candidates[key] = row;
            }
        }

        EntryRowViewModel? Resolve(string kind, string name) =>
            candidates.GetValueOrDefault(AssetReferences.KeyOf(new(kind, name)));

        foreach (var team in rows.Where(r => r.Extension is ".mbtc" or ".team"))
        {
            var links = new LinkedFileDiagnostics();
            string kind = team.Extension == ".mbtc" ? "mbch" : "scl";
            var names = MapLink.From([team.Entry.File]).TeamClasses.Select(l => l.ClassName)
                .Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (string name in names)
            {
                if (Resolve(kind, name) is { } row) links.Sources.Add(row);
                else links.AddMissing(team.Entry.File, $".{kind} class", name);
            }
            team.LinkedFiles = links;
            team.RefreshLinkedIssues();
        }

        foreach (var map in rows.Where(r => r.Extension == ".siege"))
        {
            var links = new LinkedFileDiagnostics();
            foreach (var link in MapLink.From([map.Entry.File]).Links)
            {
                if (Resolve("team", link.TeamName) is not { } team)
                    links.AddMissing(map.Entry.File, "team", link.TeamName);
                else if (links.Sources.Add(team) && team.LinkedFiles is { } teamLinks)
                {
                    links.Sources.UnionWith(teamLinks.Sources);
                    links.Missing.AddRange(teamLinks.Missing);
                }
            }
            map.LinkedFiles = links;
            map.RefreshLinkedIssues();
        }
    }

    private void AddMissing(GameFile owner, string kind, string name) =>
        Missing.Add(new(DiagnosticSeverity.Warning, MainViewModel.DiagnosticFileLabel(owner),
            $"Referenced {kind} '{name}' was not found in the loaded profile.",
            DiagnosticCodes.MissingAsset, null, DiagnosticFixKind.None, null, null, null));
}
