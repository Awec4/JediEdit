using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed class RefFieldViewModel : FieldViewModel
{
    public RefFieldViewModel(FieldTemplate template, string value, AssetIndex assets, bool isTopLevel, Action changed,
        EnumDataService? enums = null)
        : base(template, value, isTopLevel, changed)
    {
        var kind = template.RefKind ?? AssetReferences.KindOf(template);
        FolderChoices = assets.Suggestions.For(kind);
        CategorySource = AssetCategorySource.For(assets, kind);
        Suggestions = BuildSuggestions(kind, assets);
        if (enums?.GetEnum(template.EnumRef) is { } known)
        {
            Suggestions = Suggestions.Union(known.Values.Select(v => v.Value), StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase).ToList();
        }

        if (template.RefKind == WeaponNames.RefKind)
        {
            UpdateNote();
            PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(Value)) UpdateNote();
            };
        }

        EndInit();
    }

    /// <summary>The form knows the loaded weapons, file checks do not.</summary>
    private void UpdateNote()
    {
        string name = Value.Trim();
        Note = name.Length == 0 || AssetReferences.IsEmptyPlayerSlot(Key, name) || Suggestions.Contains(name, StringComparer.OrdinalIgnoreCase)
            ? string.Empty : WeaponNames.NotLoaded;
    }

    internal static IReadOnlyList<string> BuildSuggestions(string? refKind, AssetIndex assets) =>
        refKind switch
        {
            "model" => assets.GetNames(AssetKind.PlayerModel),
            "modelPath" => assets.GetNames(AssetKind.Model),
            "skin" => assets.GetNames(AssetKind.Skin),
            "image" => assets.GetNames(AssetKind.Image),
            "map" => assets.GetNames(AssetKind.Map),
            "shader" => assets.GetShaderNames(),
            "sound" => assets.GetNames(AssetKind.Sound),
            "effect" => assets.GetNames(AssetKind.Effect),
            "saber" => assets.GetNames(AssetKind.Saber),
            "mbch" or "scl" or "class" => assets.GetNames(AssetKind.Class),
            "npc" => assets.GetNames(AssetKind.Npc),
            "veh" => assets.GetNames(AssetKind.Vehicle),
            "vwp" => assets.GetNames(AssetKind.VehicleWeapon),
            WeaponNames.RefKind => assets.GetNames(AssetKind.Weapon),
            "team" => assets.GetNames(AssetKind.Team),
            _ => []
        };

    public FolderChoices FolderChoices { get; }
    public AssetCategorySource? CategorySource { get; }
    public IReadOnlyList<string> Suggestions { get; private set; }
    public MapTargets? Targets { get; private set; }

    internal void SetTargets(MapTargets targets)
    {
        if (Targets == targets) return;
        Targets = targets;
        Suggestions = targets.Labels.Keys.ToArray();
        Note = targets.Hint;
        this.RaisePropertyChanged(nameof(Targets));
        this.RaisePropertyChanged(nameof(Suggestions));
    }

    public override string EditorKind => "ref";
}
