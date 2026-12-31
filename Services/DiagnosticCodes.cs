using System.Collections.Generic;

namespace JediEdit.Services;

/// <summary>
/// Stable identifiers for diagnostics (AUD-16). Every <see cref="DiagnosticIssue"/>
/// and <see cref="ValidationIssue"/> carries one code, so the form, the scan, the
/// save check and MCP validation agree on the same problem without comparing
/// message text. Codes are grouped by kind and are never reused: a removed
/// problem retires its code, and new problems take the next free number in
/// their group. The user-facing list lives in <c>docs/diagnostic-codes.md</c>
/// and is kept in step with <see cref="All"/> by test.
/// </summary>
public static class DiagnosticCodes
{
    // Syntax: how the game's loaders tokenise and lay out the text.
    public const string UnknownText = "JE1001";
    public const string StrayTextAfterQuote = "JE1002";
    public const string SharedLine = "JE1003";
    public const string GluedClosingBrace = "JE1004";
    public const string ClosingBraceOnValueLine = "JE1005";
    public const string CommentTouchesValue = "JE1006";
    public const string ValueTruncatedAtSpace = "JE1007";
    public const string QuotedCommentCut = "JE1008";
    public const string BlockHeaderComment = "JE1009";
    public const string NamedBlockNameSeparateLine = "JE1010";
    public const string ListBracketOnSameLine = "JE1011";

    // Structure: keys, blocks and their repetition inside a file.
    public const string UnknownKey = "JE2001";
    public const string UnknownDirective = "JE2002";
    public const string UnknownBlock = "JE2003";
    public const string DuplicateKey = "JE2004";
    public const string DuplicateBlock = "JE2005";
    public const string DuplicateUniqueValue = "JE2006";
    public const string LeadingKeyNotFirst = "JE2007";
    public const string BlankValue = "JE2008";
    public const string NumberingGap = "JE2009";
    public const string TooManyBlocks = "JE2010";
    public const string ListNotExpected = "JE2011";
    public const string EmptyList = "JE2012";
    public const string MissingItemClassname = "JE2013";
    public const string UnboundClassSpecial = "JE2014";

    // Value: one value checked against its template field.
    public const string ValueContainsQuote = "JE3001";
    public const string LengthExceeded = "JE3002";
    public const string LengthWarning = "JE3003";
    public const string PatternMismatch = "JE3004";
    public const string PrefixMismatch = "JE3005";
    public const string InvalidInteger = "JE3006";
    public const string InvalidBitmask = "JE3007";
    public const string InvalidNumber = "JE3008";
    public const string InvalidBoolean = "JE3009";
    public const string RangeBelowMinimum = "JE3010";
    public const string RangeAboveMaximum = "JE3011";
    public const string WarningRangeBelowMinimum = "JE3012";
    public const string WarningRangeAboveMaximum = "JE3013";
    public const string RangeCountMismatch = "JE3014";
    public const string RangeExtraIgnored = "JE3015";
    public const string VectorCountMismatch = "JE3016";
    public const string EnumIndexInvalid = "JE3017";
    public const string EnumIndexOutOfRange = "JE3018";
    public const string EnumValueNotAllowed = "JE3019";
    public const string UnknownEnumValue = "JE3020";
    public const string FlagCountLimit = "JE3021";
    public const string LevelBelowMinimum = "JE3022";
    public const string LevelExceedsMaximum = "JE3023";
    public const string StandaloneMustAppearAlone = "JE3024";
    public const string UnknownNamedNumber = "JE3025";
    public const string FloatSuffixIgnored = "JE3026";
    public const string BladeColorHueOutOfRange = "JE3027";
    public const string NumberListWrongCount = "JE3028";
    public const string NumberListMissingNumber = "JE3029";
    public const string NumberListInvalidNumber = "JE3030";
    public const string ForceInfoFormat = "JE3031";
    public const string ForceInfoOverBudget = "JE3032";
    public const string ForceInfoSideMismatch = "JE3033";
    public const string MouseYawAmplifiesDamageRoll = "JE3034";
    public const string PilotWeaponMismatch = "JE3035";
    public const string UnsupportedPilotWeaponSlot = "JE3036";
    public const string TooManyPilotWeapons = "JE3037";

    // Reference: a name, path or tag that another file or model must provide.
    public const string MissingAsset = "JE4001";
    public const string EffectCycle = "JE4002";
    public const string MissingImage = "JE4003";
    public const string AnimationNoFrames = "JE4004";
    public const string ShadowedDefinition = "JE4005";
    public const string RendererUsesDifferentDefinition = "JE4006";
    public const string RendererNoDefinition = "JE4007";
    public const string Rend2IgnoresMtrLocation = "JE4008";
    public const string RendererOnlyDefinition = "JE4009";
    public const string ReplacementOmitsDefinitions = "JE4010";
    public const string UnusualWeaponClass = "JE4011";
    public const string NoItemForWeapon = "JE4012";
    public const string VehicleModelUnavailable = "JE4013";
    public const string VehiclePoseWarning = "JE4014";
    public const string MissingRequiredTag = "JE4015";
    public const string MissingGunnerViewTag = "JE4016";
    public const string MuzzleIndexOutOfRange = "JE4017";
    public const string DegenerateMuzzleTag = "JE4018";
    public const string MuzzleAngleOffForward = "JE4019";
    public const string MuzzleDivergence = "JE4020";
    public const string MissingNumberedTag = "JE4021";
    public const string WingDamageTagName = "JE4022";
    public const string WingHitSurfacesSameSide = "JE4023";
    public const string NoFighterHitSurfaces = "JE4024";
    public const string AsymmetricWingHitSurfaces = "JE4025";
    public const string UnreferencedAsset = "JE4026";

    // Load error: the game stops or crashes, the file cannot be saved, or a
    // file, block or value reaches a loader size or encoding limit.
    public const string Utf16File = "JE5001";
    public const string SizeLimitExceeded = "JE5002";
    public const string SizeLimitApproaching = "JE5003";
    public const string RequiredFieldBlankOrMissing = "JE5004";
    public const string BlankClassSlot = "JE5005";
    public const string DanglingKeyAtBlockEnd = "JE5006";
    public const string UnclosedBlock = "JE5007";
    public const string MissingClosingQuote = "JE5008";
    public const string BladeCountOutOfRange = "JE5009";
    public const string AttackNameMissing = "JE5010";
    public const string UnknownAttackName = "JE5011";
    public const string AttackMissingBrace = "JE5012";
    public const string AttackMissingNameAndBrace = "JE5013";
    public const string MemberNotLoaded = "JE5014";

    /// <summary>Codes of removed problems. Move a code here when its check goes away, so that
    /// its number is never given to another problem.</summary>
    public static IReadOnlyList<string> Retired { get; } = [];

    /// <summary>One catalog entry: the code, its group heading and the short
    /// explanation shown in <c>docs/diagnostic-codes.md</c>.</summary>
    public sealed record Entry(string Code, string Group, string Description);

    public static IReadOnlyList<Entry> All { get; } =
    [
        new(UnknownText, "Syntax", "Text the parser does not recognize; it is preserved or skipped."),
        new(StrayTextAfterQuote, "Syntax", "A value ends at its second quote, so the game ignores the text after it."),
        new(SharedLine, "Syntax", "Several keys share one line, so the game or the form may ignore the rest."),
        new(GluedClosingBrace, "Syntax", "The closing brace touches a value and is read as part of that value."),
        new(ClosingBraceOnValueLine, "Syntax", "The closing brace is on the same line as a value and is skipped."),
        new(CommentTouchesValue, "Syntax", "A comment touches the value without a space before the slashes."),
        new(ValueTruncatedAtSpace, "Syntax", "An unquoted value ends at the first space and the rest of the line is ignored."),
        new(QuotedCommentCut, "Syntax", "Comment slashes inside quotes are treated as a comment and cut the value off."),
        new(BlockHeaderComment, "Syntax", "A comment between a block name and its opening brace makes the game ignore the block."),
        new(NamedBlockNameSeparateLine, "Syntax", "A block name is not on the same line as its keyword, so the form cannot show it."),
        new(ListBracketOnSameLine, "Syntax", "A list value starts on the key line, so the game reads the line as one name."),

        new(UnknownKey, "Structure", "A key that is not part of the template for this file."),
        new(UnknownDirective, "Structure", "An unrecognized directive that is preserved for editing in Raw."),
        new(UnknownBlock, "Structure", "A block the form does not know; it is kept and edited in Raw."),
        new(DuplicateKey, "Structure", "A key appears more than once in one block."),
        new(DuplicateBlock, "Structure", "A block is defined more than once."),
        new(DuplicateUniqueValue, "Structure", "The same unique-field value is used by more than one entry in a file."),
        new(LeadingKeyNotFirst, "Structure", "A key that must be the first key in its block appears later."),
        new(BlankValue, "Structure", "A key has no value, so the game reads the next text as its value."),
        new(NumberingGap, "Structure", "Numbered blocks after the first missing number are skipped by the game."),
        new(TooManyBlocks, "Structure", "More blocks are present than the game keeps."),
        new(ListNotExpected, "Structure", "A list appears where the block or field takes no list."),
        new(EmptyList, "Structure", "A list has no items."),
        new(MissingItemClassname, "Structure", "A new item has no classname, so maps cannot use it."),
        new(UnboundClassSpecial, "Structure", "A granted ability has no class special binding and cannot be used."),

        new(ValueContainsQuote, "Value", "The value contains a double quote."),
        new(LengthExceeded, "Value", "The value is longer than the blocking length limit for its field."),
        new(LengthWarning, "Value", "The value is longer than the usual length for its field."),
        new(PatternMismatch, "Value", "The value does not match the pattern required for its field."),
        new(PrefixMismatch, "Value", "The value does not start with the prefix its field usually has."),
        new(InvalidInteger, "Value", "The value is not a valid integer."),
        new(InvalidBitmask, "Value", "The value is not a valid integer bitmask."),
        new(InvalidNumber, "Value", "The value is not a valid finite number."),
        new(InvalidBoolean, "Value", "The value is not a valid boolean."),
        new(RangeBelowMinimum, "Value", "The value is below the minimum for its field."),
        new(RangeAboveMaximum, "Value", "The value is above the maximum for its field."),
        new(WarningRangeBelowMinimum, "Value", "The value is below the usual minimum; the game accepts it."),
        new(WarningRangeAboveMaximum, "Value", "The value is above the usual maximum; the game accepts it."),
        new(RangeCountMismatch, "Value", "A range value has the wrong number of numbers and is ignored."),
        new(RangeExtraIgnored, "Value", "The game reads only the first numbers of a range value."),
        new(VectorCountMismatch, "Value", "A vector value is not made of three numbers."),
        new(EnumIndexInvalid, "Value", "An enum index value is not an integer."),
        new(EnumIndexOutOfRange, "Value", "An enum index is outside the values of its enum."),
        new(EnumValueNotAllowed, "Value", "The value is not an allowed value of its enum."),
        new(UnknownEnumValue, "Value", "A text value is not a known enum value for its field."),
        new(FlagCountLimit, "Value", "The game reads only the first flags of a line."),
        new(LevelBelowMinimum, "Value", "A flag level is below the minimum level for its field."),
        new(LevelExceedsMaximum, "Value", "A flag level is above the maximum level for its value."),
        new(StandaloneMustAppearAlone, "Value", "A value that must appear alone is combined with others or has a level."),
        new(UnknownNamedNumber, "Value", "A number has no known name here; the game may still accept it."),
        new(FloatSuffixIgnored, "Value", "The game ignores the trailing letter of a floating point value."),
        new(BladeColorHueOutOfRange, "Value", "A decimal blade color is outside the hue range from 0 to 1."),
        new(NumberListWrongCount, "Value", "A number list does not have the expected count of numbers."),
        new(NumberListMissingNumber, "Value", "A number in a number list is missing."),
        new(NumberListInvalidNumber, "Value", "A number in a number list is not a number of the expected kind."),
        new(ForceInfoFormat, "Value", "A force info value is not in rank-side-powers format."),
        new(ForceInfoOverBudget, "Value", "Force powers cost more points than the rank allows."),
        new(ForceInfoSideMismatch, "Value", "Powers from the opposite side are ignored for this side."),
        new(MouseYawAmplifiesDamageRoll, "Value", "A fighter mouseYaw magnitude also scales roll from wing damage."),
        new(PilotWeaponMismatch, "Value", "A muzzle weapon matches neither pilot weapon."),
        new(UnsupportedPilotWeaponSlot, "Value", "Only two pilot weapons are supported, so this slot is ignored."),
        new(TooManyPilotWeapons, "Value", "More than two pilot weapon names are present, but only two can fire."),

        new(MissingAsset, "Reference", "A referenced team, class, shader, model, sound, effect or image is not in the profile."),
        new(EffectCycle, "Reference", "An effect starts itself again and may never end."),
        new(MissingImage, "Reference", "A shader image is missing or cannot be resolved."),
        new(AnimationNoFrames, "Reference", "An animation directive has no image frames."),
        new(ShadowedDefinition, "Reference", "This definition is shadowed by a winning copy in another file."),
        new(RendererUsesDifferentDefinition, "Reference", "A renderer uses the definition from another file, or an empty file falls back to it."),
        new(RendererNoDefinition, "Reference", "Rend2 has no definition for this material; a replacement file omits it."),
        new(Rend2IgnoresMtrLocation, "Reference", "Rend2 ignores a material file that is not next to a shader file."),
        new(RendererOnlyDefinition, "Reference", "Only one renderer defines this material."),
        new(ReplacementOmitsDefinitions, "Reference", "A replacement file omits definitions from the file it replaces."),
        new(UnusualWeaponClass, "Reference", "A weapon name without the usual prefix only works if a loaded weapon has exactly this class."),
        new(NoItemForWeapon, "Reference", "No loaded item file gives this weapon class a pickup item."),
        new(VehicleModelUnavailable, "Reference", "No vehicle model is specified, or its tags cannot be checked."),
        new(VehiclePoseWarning, "Reference", "The sampled vehicle pose is unavailable, so the bind pose is checked instead."),
        new(MissingRequiredTag, "Reference", "A vehicle field needs a model tag that the loaded model does not have."),
        new(MissingGunnerViewTag, "Reference", "A turret gunner view tag is not in the loaded model."),
        new(MuzzleIndexOutOfRange, "Reference", "A vehicle muzzle index is outside the supported range."),
        new(DegenerateMuzzleTag, "Reference", "A muzzle tag has a degenerate triangle and no usable direction."),
        new(MuzzleAngleOffForward, "Reference", "A muzzle points too far off forward in the sampled pose."),
        new(MuzzleDivergence, "Reference", "Muzzles for the same weapon diverge too far in the sampled pose."),
        new(MissingNumberedTag, "Reference", "A numbered model tag is missing, so the game stops before later tags."),
        new(WingDamageTagName, "Reference", "A wing damage tag name differs from the name fighter effects look for."),
        new(WingHitSurfacesSameSide, "Reference", "Left and right wing hit surfaces lie on the same side of the model centerline."),
        new(NoFighterHitSurfaces, "Reference", "No mesh names match fighter hit regions for regional health."),
        new(AsymmetricWingHitSurfaces, "Reference", "Only one side has recognized fighter wing hit surfaces."),
        new(UnreferencedAsset, "Reference", "No incoming references found in the scanned assets or game modules."),

        new(Utf16File, "Load error", "The file is UTF-16, which the game probably cannot read."),
        new(SizeLimitExceeded, "Load error", "A file, block or value reaches or passes its size limit."),
        new(SizeLimitApproaching, "Load error", "A file or block is approaching its size limit."),
        new(RequiredFieldBlankOrMissing, "Load error", "A required field is blank or missing, or its line is absent."),
        new(BlankClassSlot, "Load error", "A class slot in a team is blank."),
        new(DanglingKeyAtBlockEnd, "Load error", "The last key in a block has no value."),
        new(UnclosedBlock, "Load error", "A block has no closing brace."),
        new(MissingClosingQuote, "Load error", "A quoted value has no closing quote and runs to the end of the file."),
        new(BladeCountOutOfRange, "Load error", "A saber blade count is outside the supported range."),
        new(AttackNameMissing, "Load error", "A weapon attack block has no name."),
        new(UnknownAttackName, "Load error", "A weapon attack name is not one of the known attacks."),
        new(AttackMissingBrace, "Load error", "A weapon attack name is not followed by an opening brace."),
        new(AttackMissingNameAndBrace, "Load error", "A weapon attack keyword is not followed by a name and an opening brace."),
        new(MemberNotLoaded, "Load error", "A text member was not loaded because it is too large or cannot be read."),
    ];
}
