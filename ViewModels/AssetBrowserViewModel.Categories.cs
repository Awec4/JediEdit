using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class AssetBrowserViewModel
{
    private const string AllTypes = "All assets";
    private string _assetType = AllTypes;
    private AssetCategory _category = AssetCategory.Any;
    private Dictionary<(string Source, int? Index), string[]>? _materials;
    private readonly AssetIndex _standalone = new() { Catalog = (templates ?? TemplateService.Default.Value).Categories };
    private AssetIndex Index => profile?.Assets ?? _standalone;
    private AssetCategoryDefinition? SelectedType => Index.Catalog.Types.FirstOrDefault(t => t.Label == AssetType);

    public IReadOnlyList<string> AssetTypes => [AllTypes, .. Index.Catalog.Types.Select(t => t.Label)];
    public string AssetType
    {
        get => _assetType;
        set
        {
            if (value == null || value == _assetType) return;
            this.RaiseAndSetIfChanged(ref _assetType, value);
            _category = AssetCategory.Any;
            this.RaisePropertyChanged(nameof(Categories));
            this.RaisePropertyChanged(nameof(HasCategories));
            this.RaisePropertyChanged(nameof(Category));
            ApplyFilter();
        }
    }

    public bool HasCategories => SelectedType != null;
    public IReadOnlyList<AssetCategory> Categories => SelectedType?.Options ?? [];

    public AssetCategory Category
    {
        get => _category;
        set
        {
            if (value == null || value == _category) return;
            this.RaiseAndSetIfChanged(ref _category, value);
            ApplyFilter();
        }
    }

    private Func<string, BigInteger>? _browserEffects;
    private AssetCategories? _snapshot;
    private long _revision;

    private AssetCategories CurrentCategories()
    {
        var tags = Index.Categories;
        if (_snapshot == tags && _revision == tags.Revision) return tags;
        if (_snapshot != null) ResetCategoryCaches();
        _snapshot = tags;
        _revision = tags.Revision;
        return tags;
    }

    private void ResetCategoryCaches()
    {
        _candidates = null;
        _browserEffects = null;
        _materials = null;
    }

    private Func<string, BigInteger> EffectFilter(AssetCategories tags, AssetCategoryDefinition type)
    {
        if (_staged.Count == 0) return tags.Effect;
        if (_browserEffects != null) return _browserEffects;
        var affected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in _staged)
        {
            if (!row.IsNew) Include(row.Member.GamePath);
            if (!row.Deleted) Include(row.GamePath);
        }
        if (affected.Count == 0) return _browserEffects = tags.Effect;

        // Staging checks the filter before RefreshInventory recomputes duplicate priorities.
        var winners = new Dictionary<string, AssetRow>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in _all)
        {
            if (row.Deleted || !affected.Contains(row.GamePath)) continue;
            if (!winners.TryGetValue(row.GamePath, out var old) || row.Member.PriorityAgainst(old.Member) > 0)
                winners[row.GamePath] = row;
        }
        var originals = Index.FileSnapshot().Where(EffectDependencies.IsSource)
            .Where(f => !f.IsUnavailable && (f.SourcePk3Path ?? f.LoosePath) != null)
            .ToLookup(f => (f.SourcePk3Path ?? f.LoosePath, f.ArchiveIndex));
        var replacements = new Dictionary<string, GameFile>();
        foreach (var (path, row) in winners)
        {
            var file = row.Change?.Payload == null
                ? originals[(row.Member.Source, row.Member.Index)].FirstOrDefault()
                : row.StagedText;
            if (file is { IsTextContent: true }) replacements[path] = file;
        }
        return _browserEffects = tags.BrowserEffects(affected, replacements);

        void Include(string path)
        {
            if (type.EntryExtensions.Contains(EntryPaths.Extension(path).ToLowerInvariant())) affected.Add(path);
        }
    }

    private struct Candidate(AssetRow row, bool byPath)
    {
        internal readonly AssetRow Row = row;
        internal readonly bool ByPath = byPath;
        internal int NextDeclaration;
        internal BigInteger Tags;
    }

    private Dictionary<AssetCategoryDefinition, Candidate[]>? _candidates;

    // Extensions are unique across the catalog. Partition the sorted inventory
    // once, but leave classification lazy until search and staging allow a row.
    private Dictionary<AssetCategoryDefinition, Candidate[]> GroupCandidates()
    {
        var groups = new Dictionary<AssetCategoryDefinition, List<Candidate>>();
        var extensions = new Dictionary<string, (List<Candidate> Rows, bool ByPath)>(StringComparer.OrdinalIgnoreCase);
        foreach (var type in Index.Catalog.Types)
        {
            var rows = groups[type] = [];
            foreach (string ext in type.PathExtensions) extensions.Add(ext, (rows, true));
            foreach (string ext in type.EntryExtensions) extensions.Add(ext, (rows, false));
        }
        var lookup = extensions.GetAlternateLookup<ReadOnlySpan<char>>();
        foreach (var row in _all)
        {
            var path = row.GamePath.AsSpan();
            int dot = path.LastIndexOf('.');
            if (dot >= 0 && lookup.TryGetValue(path[dot..], out var group))
                group.Rows.Add(new(row, group.ByPath));
        }
        return groups.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
    }

    private IEnumerable<AssetRow> CategoryRows()
    {
        if (SelectedType is not { } type) return _all.Where(Visible);
        var tags = Category == AssetCategory.Any ? null : CurrentCategories();
        if (_candidates == null || !_candidates.ContainsKey(type)) _candidates = GroupCandidates();
        var effects = tags != null && type.Id == "effect" ? EffectFilter(tags, type) : null;
        return Matches(_candidates[type]);

        IEnumerable<AssetRow> Matches(Candidate[] candidates)
        {
            for (int i = 0; i < candidates.Length; i++)
            {
                ref var candidate = ref candidates[i];
                if (tags != null && candidate.NextDeclaration < 0 && !Category.Matches(candidate.Tags)) continue;
                var row = candidate.Row;
                if (!Visible(row)) continue;
                if (tags != null && candidate.NextDeclaration >= 0)
                {
                    Classify(ref candidate, type, tags, effects);
                    if (!Category.Matches(candidate.Tags)) continue;
                }
                yield return row;
            }
        }
    }

    private bool MatchesCategory(AssetRow row)
    {
        if (SelectedType is not { } type) return true;
        string extension = EntryPaths.Extension(row.GamePath).ToLowerInvariant();
        var candidate = new Candidate(row, type.PathExtensions.Contains(extension));
        if (!candidate.ByPath && !type.EntryExtensions.Contains(extension)) return false;
        if (Category == AssetCategory.Any) return true;
        var tags = CurrentCategories();
        Classify(ref candidate, type, tags, type.Id == "effect" ? EffectFilter(tags, type) : null);
        return Category.Matches(candidate.Tags);
    }

    private void Classify(ref Candidate candidate, AssetCategoryDefinition type, AssetCategories tags,
        Func<string, BigInteger>? effects)
    {
        var row = candidate.Row;
        if (candidate.ByPath)
            candidate.Tags = type.Id == "model" ? tags.Model(row.GamePath) : tags.Shader(row.GamePath);
        else if (effects != null)
            candidate.Tags = effects(row.GamePath);
        else if (row.StagedText is { } staged)
        {
            foreach (var block in GameEntry.TopLevelBlocks(staged.Document)) candidate.Tags |= tags.StagedShader(block);
        }
        else if (row.Change?.Payload == null &&
                 (_materials ??= MaterialNames()).TryGetValue((row.Member.Source, row.Member.Index), out var names))
        {
            // A single matching declaration is enough. Resume on the next unseen category.
            while (candidate.NextDeclaration < names.Length && !Category.Matches(candidate.Tags))
                candidate.Tags |= tags.Shader(names[candidate.NextDeclaration++]);
            if (candidate.NextDeclaration < names.Length) return;
        }
        else candidate.Tags = tags.Shader(row.GamePath);
        candidate.NextDeclaration = -1;
    }

    private Dictionary<(string, int?), string[]> MaterialNames()
    {
        var result = new Dictionary<(string, int?), string[]>();
        foreach (var file in profile?.Assets.FileSnapshot() ?? [])
        {
            if (!file.IsMaterialFile || file.IsUnavailable || (file.SourcePk3Path ?? file.LoosePath) is not string path) continue;
            string[] names = GameEntry.TopLevelBlocks(file.Document).Select(block => block.Key).ToArray();
            if (names.Length > 0) result[(path, file.ArchiveIndex)] = names;
        }
        return result;
    }
}
