using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using JediEdit.Services;

namespace JediEdit.Models.Game;

// Shared across index rebuilds. Only authoring controls bind to these names.
internal sealed class FolderSuggestions
{
    private readonly Dictionary<AssetKind, FolderChoices> _choices =
        Enum.GetValues<AssetKind>().ToDictionary(kind => kind, _ => new FolderChoices());

    private static readonly FolderChoices Empty = new();

    public FolderChoices For(string? kind) => kind switch
    {
        "model" => _choices[AssetKind.PlayerModel],
        "skin" => _choices[AssetKind.Skin],
        "modelPath" => _choices[AssetKind.Model],
        "image" or "shader" => _choices[AssetKind.Image],
        "sound" => _choices[AssetKind.Sound],
        "effect" => _choices[AssetKind.Effect],
        "map" => _choices[AssetKind.Map],
        _ => Empty
    };

    public void Publish(GameFolderScan? scan)
    {
        foreach (var (kind, choices) in _choices)
            choices.Update(scan?.Names(kind));
    }
}

public sealed class FolderChoices : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public FolderNames? Names { get; private set; }

    internal void Update(IReadOnlySet<string>? names)
    {
        if (names == null && Names == null) return;
        Names = names == null ? null : new FolderNames(names);
        PropertyChanged?.Invoke(this, new(nameof(Names)));
    }
}

public sealed class FolderNames(IReadOnlySet<string> names)
{
    // Several fields can share the same large image or sound list.
    private readonly ConditionalWeakTable<IReadOnlyList<string>, Merged> _merged = new();

    internal sealed record Merged(string[] Items, HashSet<string> Additional);

    internal Merged Merge(IReadOnlyList<string> opened) => _merged.GetValue(opened, existing =>
    {
        var additional = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        additional.ExceptWith(existing);
        return new(existing.Concat(additional).Order(StringComparer.OrdinalIgnoreCase).ToArray(), additional);
    });
}
