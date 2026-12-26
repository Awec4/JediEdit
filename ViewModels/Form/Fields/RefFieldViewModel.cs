using System;
using System.Collections.Generic;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.ViewModels;

public sealed class RefFieldViewModel : FieldViewModel
{
    public RefFieldViewModel(FieldTemplate template, string value, AssetIndex assets, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        Suggestions = BuildSuggestions(template.RefKind, assets);
        EndInit();
    }

    private static IReadOnlyList<string> BuildSuggestions(string? refKind, AssetIndex assets) =>
        refKind switch
        {
            "model" => assets.GetNames(AssetKind.PlayerModel),
            "modelPath" => assets.GetNames(AssetKind.Model),
            "skin" => assets.GetNames(AssetKind.Skin),
            "shader" => assets.GetShaderNames(),
            "sound" => assets.GetNames(AssetKind.Sound),
            "effect" => assets.GetNames(AssetKind.Effect),
            "saber" => assets.GetNames(AssetKind.Saber),
            "mbch" or "scl" or "class" => assets.GetNames(AssetKind.Class),
            "npc" => assets.GetNames(AssetKind.Npc),
            "veh" => assets.GetNames(AssetKind.Vehicle),
            "vwp" => assets.GetNames(AssetKind.VehicleWeapon),
            "team" => assets.GetNames(AssetKind.Team),
            _ => []
        };

    public IReadOnlyList<string> Suggestions { get; }

    public override string EditorKind => "ref";
}
