using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using JediEdit.Models.Game;
using JediEdit.ViewModels;

namespace JediEdit.Services;

internal static class CommandLine
{
    private const string Usage = "Usage: --check <files or folder> --game <ja|mb2|swgl> [--json] or --list <profile name or ID> [--json]";

    private sealed record Entry(string Path, string Source, string Name, int? ArchiveIndex, string Status);
    private sealed record Issue(string Source, string Code, string Severity, string Location, string Message);

    internal static int Run(string[] args, TextWriter output, string? profileStore = null, FileSizeLimits? limits = null)
    {
        bool json = args.Contains("--json");
        var failures = new List<string>();
        var entries = new List<Entry>();
        var issues = new List<Issue>();
        var blockers = new List<string>();
        int checkedFiles = 0;
        try
        {
            var options = args.Where(a => a != "--json").ToArray();
            if (args.Length - options.Length > 1) throw new ArgumentException(Usage);
            var settings = Parse(options, profileStore);
            var templates = McpHost.LoadTemplates(Path.Combine(AppContext.BaseDirectory, "Templates"), settings.Kind);
            var profile = new GameProfile(settings);
            failures.AddRange(new ProfileLoader(limits).LoadSavedPaths(profile));
            var rows = profile.BuildEntries(templates);
            if (options[0] == "--list")
            {
                entries.AddRange(rows.Select(e => new Entry(e.File.EntryPath, e.File.SourceLocation,
                    e.DisplayName, e.File.ArchiveIndex, e.IsShadowed ? "shadowed" : e.IsDuplicateWinner ? "winner" : "unique")));
            }
            else
            {
                var byFile = rows.ToLookup(e => e.File);
                var enums = templates.Enums.ForGame(profile.Kind);
                var resolve = profile.Textures.CreateScanProbe();
                foreach (var file in profile.Files.Where(f => !f.IsUnloadedBinary))
                {
                    checkedFiles++;
                    blockers.AddRange(SavePreflight.FindBlockingProblems([file], templates));
                    IEnumerable<DiagnosticIssue> scan = [];
                    if (file.IsUnavailable)
                        scan = [FileService.UnavailableIssue(file)];
                    else if (templates.FindForFile(file.EntryPath) is { } template)
                    {
                        var fileRows = byFile[file].Select(e => new EntryRowViewModel(e, profile.Textures,
                            profile.Vehicles, profile.WeaponItems, () => profile.Effects(templates)));
                        scan = EntryRowViewModel.ScanFileRows(file, template, enums, fileRows, resolve);
                    }
                    issues.AddRange(scan.Select(i => new Issue(file.SourceLocation, i.Code,
                        i.Severity.ToString(), i.Location, i.Message)));
                }
                if (checkedFiles == 0 && failures.Count == 0) failures.Add("No supported text files found.");
            }
        }
        catch (Exception ex)
        {
            failures.Add(ex.Message);
        }

        int exitCode = failures.Count > 0 ? 2 : blockers.Count > 0 || issues.Any(i => i.Severity == "Error") ? 1 : 0;
        if (json)
            output.WriteLine(JsonSerializer.Serialize(new { version = 1, exitCode, checkedFiles, issues, blockers,
                entries, failures }, JsonSerializerOptions.Web));
        else
        {
            foreach (var e in entries)
                output.WriteLine($"{e.Status}\t{e.Name}\t{e.Source}{(e.ArchiveIndex is int n ? $" [#{n}]" : "")}");
            foreach (var i in issues)
                output.WriteLine($"{i.Source}: {i.Severity} {i.Code} {i.Location}: {i.Message}");
            foreach (string problem in blockers) output.WriteLine($"Save blocked: {problem}");
            foreach (string failure in failures) output.WriteLine($"Error: {failure}");
            if (checkedFiles > 0) output.WriteLine($"Checked {checkedFiles} file(s).");
        }
        return exitCode;
    }

    private static ProfileSettings Parse(string[] options, string? profileStore)
    {
        if (options is ["--list", var name] && !name.StartsWith("--", StringComparison.Ordinal))
        {
            var matches = ProfileStore.ReadOnlyProfiles(profileStore).Where(p =>
                string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) ||
                p.Id.ToString().Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count != 1) throw new ArgumentException("Choose one unique profile name or ID.");
            return matches[0];
        }

        if (options is not ["--check", .., "--game", var id] || options.Length < 4 ||
            !Enum.GetNames<GameKind>().Contains(id, StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException(Usage);

        var settings = new ProfileSettings { Kind = Enum.Parse<GameKind>(id, true) };
        foreach (string input in options[1..^2])
        {
            if (input.StartsWith("--", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(input))
                throw new ArgumentException(Usage);
            string path = Path.GetFullPath(input);
            if (Directory.Exists(path))
            {
                var files = Directory.EnumerateFiles(path).Where(Supported).Order(StringComparer.Ordinal).ToList();
                if (files.Count == 0) throw new ArgumentException($"No supported files in {path}.");
                foreach (string file in files) Add(file);
            }
            else if (Supported(path)) Add(path);
            else throw new ArgumentException($"Unsupported input: {path}");
        }
        settings.NormalizePaths();
        return settings;

        static bool Archive(string path) => Path.GetExtension(path).Equals(".pk3", StringComparison.OrdinalIgnoreCase);
        static bool Supported(string path) => Archive(path) || KnownFormats.IsTextFormat(path);
        void Add(string path) => (Archive(path) ? settings.Pk3Paths : settings.LoosePaths).Add(path);
    }
}
