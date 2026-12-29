using System;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.ViewModels;

public static class FieldViewModelFactory
{
    public static FieldViewModel Create(
        FieldTemplate template, string value, EnumDataService enums, AssetIndex assets, bool isTopLevel, Action changed)
    {
        FieldViewModel field = template.Type switch
        {
            "bool" or "presence" => new BoolFieldViewModel(template, value, isTopLevel, changed),
            "enum" => new EnumFieldViewModel(template, value, enums, isTopLevel, changed, assets),
            "enumFlags" => new FlagsFieldViewModel(template, value, enums, isTopLevel, changed, assets),
            "enumLevels" => new LevelsFieldViewModel(template, value, enums, isTopLevel, changed),
            "bitmask" => new BitmaskFieldViewModel(template, value, enums, isTopLevel, changed),
            "multilineString" => new MultilineFieldViewModel(template, value, isTopLevel, changed),
            "modelRef" or "skinRef" or "shaderRef" or "soundRef" or "effectRef" or "fileRef" =>
                new RefFieldViewModel(template, value, assets, isTopLevel, changed),
            "string" when template.RefKind == WeaponNames.RefKind || template.AllowOtherValues =>
                new RefFieldViewModel(template, value, assets, isTopLevel, changed, enums),
            "vector3" => new Vector3FieldViewModel(template, value, isTopLevel, changed),
            "range" or "vectorRange" or "colorRange" => new RangeFieldViewModel(template, value, isTopLevel, changed),
            "forceInfo" => new ForceInfoFieldViewModel(template, value, isTopLevel, changed),
            "int" when template.NumericEnum => new EnumFieldViewModel(template, value, enums, isTopLevel, changed, assets),
            "int" or "float" => new NumberFieldViewModel(template, value, isTopLevel, changed),
            _ => new TextFieldViewModel(template, value, isTopLevel, changed)
        };
        field.GameId = enums.Game?.TemplateId();
        field.GlossaryId = enums.GetEnum(template.EnumRef)?.Id;
        return field;
    }
}
