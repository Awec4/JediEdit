using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using JediEdit.Models.Game;

namespace JediEdit.Services;

// ---------------------------------------------------------------------------
// Template schema v1 (plan §3.2). One file per format in Templates/formats/.
// ---------------------------------------------------------------------------

public sealed class FormatTemplate
{
    private Dictionary<string, FieldTemplate>? _scalarFields;

    // Templates are immutable after loading. Forms share this lookup across entries.
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<string, FieldTemplate> ScalarFieldsByName =>
        _scalarFields ??= Fields.Where(f => f.IsScalar)
            .ToDictionary(f => f.Field, StringComparer.OrdinalIgnoreCase);

    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool PartialFields { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RequireQuotedScalars { get; set; }

    internal bool MatchesShape(JediEdit.Models.Fa.FaDocument document)
    {
        if (!RequireQuotedScalars) return true;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var token in document.Tokens.OfType<JediEdit.Models.Fa.FaKeyValueToken>())
        {
            if (!ScalarFieldsByName.TryGetValue(token.Key, out var field)) continue;
            if (!seen.Add(token.Key) || !token.IsValueQuoted || !token.HasClosingQuote ||
                token.Value.Length == 0 || token.Value.Any(char.IsWhiteSpace) || token.Value.Contains('"'))
                return false;
            if (field.Type == "int" && (!int.TryParse(token.Value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int n) || n < field.Min || n > field.Max))
                return false;
        }
        return seen.Count > 0;
    }

    public string Format { get; set; } = string.Empty;
    public string? Source { get; set; }
    public List<string> Games { get; set; } = new();
    public List<string> Extensions { get; set; } = new();

    /// <summary>Optional file names (for example <c>items.dat</c>) used when
    /// several formats share one extension. Matched case-insensitively against
    /// the entry's file name.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? FileNames { get; set; }

    /// <summary>Marks a block-entry format whose rows are anonymous top-level blocks (.wpn).
    /// Block formats scoped with <see cref="FileNames"/> always work this way.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool AnonymousEntries { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasAnonymousEntries => AnonymousEntries || IsBlockEntries && FileNames is { Count: > 0 };

    public string EntryType { get; set; } = "file";
    public string? EntryNameField { get; set; }

    /// <summary>Additional entry-name fields tried in order when
    /// <see cref="EntryNameField"/> is empty for a row (for example a .dat file
    /// whose anonymous blocks start with <c>weapontype</c> or <c>ammo</c>).</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? EntryNameFields { get; set; }

    public TemplateHeaderRef? Header { get; set; }
    public List<FieldTemplate> Fields { get; set; } = new();
    public TemplateGrid Grid { get; set; } = new();
    public List<TemplateSection> Sections { get; set; } = new();
    public List<ComputedFieldTemplate> Computed { get; set; } = new();
    public List<DynamicFieldTemplate> DynamicFields { get; set; } = new();

    /// <summary>True when the template describes keys at the file root instead
    /// of inside a named header block (for example .mbtc team files). For block
    /// entry templates this marks fields at the root of each top-level block.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsTopLevel => Header?.TopLevel == true;

    /// <summary>True when every top-level block in one file is its own entry row
    /// (for example .npc named blocks or anonymous .dat blocks).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsBlockEntries => EntryType.Equals("block", StringComparison.OrdinalIgnoreCase);

    /// <summary>For <c>file</c> formats whose loader assigns each line as it reads it (.efx).</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool LastValue { get; set; }

    /// <summary>Which duplicate of a key the game uses: the last in block-entry formats and those
    /// with <see cref="LastValue"/>, the first everywhere else.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool LastValueWins => IsBlockEntries || LastValue;

    /// <summary>Which duplicate of one field counts. A leading key at the top of an effect is only read as
    /// the first pair.</summary>
    internal bool LastValueWinsFor(FieldTemplate field) => LastValueWins && !(LastValue && field.Leading);

    /// <summary>The blocks of a file that the form shows as ordered tabs, or null.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public FieldTemplate? RepeatedBlocks => Fields.FirstOrDefault(f => f.Type == "repeatedBlocks");

    /// <summary>Name of the block that owns the header fields, or null when the
    /// template is top-level. Templates without an explicit Header default to
    /// the historical ClassInfo block.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? HeaderBlock => IsTopLevel
        ? null
        : string.IsNullOrWhiteSpace(Header?.Block) ? "ClassInfo" : Header!.Block;
}

public sealed class TemplateHeaderRef
{
    public string Block { get; set; } = string.Empty;

    /// <summary>Marks a file whose scalar fields live at the document root.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool TopLevel { get; set; }
}

public sealed class FieldTemplate
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsScalar => IsScalarType(Type);

    /// <summary>False for fields that only other games read, and for game-specific fields without a game.</summary>
    internal bool IsForGame(string? gameId) => Games is not { Count: > 0 } ||
        gameId != null && Games.Contains(gameId, StringComparer.OrdinalIgnoreCase);

    internal static bool IsScalarType(string type) =>
        type is not ("blockList" or "block" or "classList" or "rawBlockList" or "anonymousBlocks" or "repeatedBlocks");

    public string Field { get; set; } = string.Empty;

    /// <summary>Other names the game accepts for the same key or block. The form keeps the authored one.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Aliases { get; set; }

    internal bool Matches(string key) => key.Equals(Field, StringComparison.OrdinalIgnoreCase) ||
        Aliases?.Contains(key, StringComparer.OrdinalIgnoreCase) == true;

    public string Label { get; set; } = string.Empty;
    public string Type { get; set; } = "string";

    /// <summary>For <c>enumFlags</c> fields: spaces separate the flags instead of <c>|</c>.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool SpaceSeparated { get; set; }

    internal string[] SplitFlags(string value) => SpaceSeparated
        ? value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
        : value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    internal string FlagSeparator => SpaceSeparated ? " " : "|";

    /// <summary>For <c>enumFlags</c> fields: how many flags the game reads from one line.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxTokens { get; set; }

    /// <summary>For <c>repeatedBlocks</c>: the names a block may have.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? BlockNames { get; set; }

    /// <summary>For <c>repeatedBlocks</c>: how many blocks the game keeps.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxBlocks { get; set; }

    /// <summary>Inside <c>repeatedBlocks</c>: the block names that use this field. In other blocks the
    /// form shows it only when the file already has it.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? AppliesTo { get; set; }
    public string? EnumRef { get; set; }
    public List<EnumValue>? StandaloneValues { get; set; }

    /// <summary>For <c>string</c> fields with an <see cref="EnumRef"/>: the list holds suggestions, and
    /// other values are just as valid (new items in .itm files).</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool AllowOtherValues { get; set; }

    public bool IsStandalone(string token) =>
        StandaloneValues?.Any(v => v.Value.Equals(token, StringComparison.OrdinalIgnoreCase)) == true;

    /// <summary>Lowest level an <c>enumLevels</c> token may have; 1 when omitted.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? MinLevel { get; set; }

    /// <summary>Level the game uses for an <c>enumLevels</c> token without one; 1 when omitted.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? OmittedLevel { get; set; }
    public int? MaxLevel { get; set; }
    public bool Multi { get; set; }
    public bool Quoted { get; set; }

    /// <summary>For field types that normally commit quoted (such as
    /// <c>vector3</c>), write new values unquoted so the game parser can read
    /// several space-separated tokens from one line (items.dat min/max).</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Unquoted { get; set; }

    /// <summary>The game expects this key first in its block (weapons.dat
    /// <c>weapontype</c> / <c>ammo</c>). New values are inserted there, and
    /// diagnostics warn when another key comes first.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Leading { get; set; }

    /// <summary>True when the key may be authored as several separate lines in
    /// one block (for example .npc `weapon` / `saberStyle`). Form editors bind
    /// the occurrences as a pipe-separated list and commit them back as lines.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Repeated { get; set; }
    /// <summary>Bind each authored occurrence independently, without joining or splitting values.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool PerOccurrence { get; set; }
    /// <summary>For <c>enumFlags</c> fields: show a one-line summary that expands into the checkbox list.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Collapsible { get; set; }
    /// <summary>The game stops loading when this value is blank or missing, so
    /// the file cannot be saved without it.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Required { get; set; }

    /// <summary>With <see cref="Required"/>: the key must be present, but the game accepts
    /// a quoted blank value (for example <c>Icon ""</c>).</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool AllowBlank { get; set; }

    /// <summary>Conditional counterpart to <see cref="Required"/>: the value is
    /// required only while the condition holds (for example weaponclass is
    /// required on weapon blocks but absent from ammo blocks).</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FieldVisibilityCondition? RequiredWhen { get; set; }

    /// <summary>Exempts a block from <see cref="Required"/> / <see cref="RequiredWhen"/>
    /// while the condition holds (for example the stock WP_NONE placeholder).</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FieldVisibilityCondition? OptionalWhen { get; set; }

    /// <summary>The value must be unique among the top-level blocks of one file
    /// when non-empty (for example item/weapon classnames).</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Unique { get; set; }

    /// <summary>Skips a block when checking <see cref="Unique"/> (for example the
    /// stock WP_BOT_LASER block that reuses the bryar pistol classname).</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FieldVisibilityCondition? UniqueIgnoreWhen { get; set; }

    /// <summary>OpenJK warns above this count (for example classname
    /// over 31). Measured in <see cref="LengthUnit"/>. Validation reports a warning.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? WarningLength { get; set; }

    /// <summary>Start that values should have because later steps of the game rely on it, although
    /// its parser accepts others. Validation reports a warning.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? WarningPrefix { get; set; }

    /// <summary>Hard limit derived from a fixed OpenJK allocation.
    /// Exceeding it is a blocking save error (for example weaponData.classname[32]
    /// holds 31 bytes plus a terminator). Measured in <see cref="LengthUnit"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxLength { get; set; }

    /// <summary>Unit of <see cref="MaxLength"/> and <see cref="WarningLength"/>: "bytes" for a
    /// fixed C buffer (the loader reads file bytes, so the count depends on the file's
    /// encoding), or "characters" (the default) for a character-count threshold. A quoted
    /// value is measured untrimmed, as the game reads the inside of the quotes.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? LengthUnit { get; set; }

    /// <summary>Advisory lower bound (AUD-10): unlike <see cref="Min"/>, values below it are
    /// warnings, because the game accepts them. The description states the usual range.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? WarningMin { get; set; }

    /// <summary>Advisory upper bound (AUD-10); see <see cref="WarningMin"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? WarningMax { get; set; }

    /// <summary>Dual-mode blade colour (AUD-10): a whole-number token selects a fixed blade
    /// colour, while a token with a decimal point sets a hue that should stay within 0 to 1.
    /// Only the decimal form warns outside that range, and `1` stays different from `1.0`.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool BladeColor { get; set; }

    /// <summary>For text fields holding a fixed-count number list (AUD-10), such as siege
    /// `rect` or the per-rank values: how many numbers the game reads.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? NumberListCount { get; set; }

    /// <summary>Separator of a <see cref="NumberListCount"/> list: a single space or a comma.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? NumberListSeparator { get; set; }

    /// <summary>True when a number-list component may be left out (an empty slot between
    /// commas), with the game falling back to the field's base value for that slot.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool NumberListAllowOmitted { get; set; }

    /// <summary>For <c>int</c> fields whose <see cref="EnumRef"/> values are decimal numbers
    /// stored as the token itself (AUD-21): the form offers the named numbers, and unknown
    /// numbers stay editable instead of becoming an error.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool NumericEnum { get; set; }

    /// <summary>With <see cref="NumericEnum"/>: a number with no named value warns. Without
    /// it, other numbers pass silently because the known list is incomplete.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool WarnUnknownNumericValue { get; set; }

    /// <summary>For <c>enum</c> fields: the document stores the selected value's
    /// zero-based index in the profile-filtered enum list instead of its token
    /// (for example weapons.dat ammotype 2 writes the index of AMMO_BLASTER).</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool StoreEnumIndex { get; set; }

    public string? Default { get; set; }
    public double? Min { get; set; }
    public double? Max { get; set; }
    /// <summary>Pattern for the whole value, ignoring case. Other values are errors.</summary>
    public string? Regex { get; set; }
    public string? Description { get; set; }

    /// <summary>Optional game ids (for example <c>mb2</c>) that restrict the field
    /// to matching profiles; absent or empty means the field applies to all games
    /// supported by the format.</summary>
    public List<string>? Games { get; set; }

    public string? BlockName { get; set; }

    /// <summary>For <c>block</c> fields inside an entry: the name after the block's key, such as
    /// <c>main</c> in <c>attackDefinition main { }</c>. The form creates the block when it is first edited.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? HeaderValue { get; set; }

    /// <summary>For <c>vector3</c> fields: names of the three components instead of X, Y and Z.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? ComponentLabels { get; set; }

    /// <summary>For <c>vector3</c> fields and <see cref="NumberListCount"/> lists: the game
    /// reads the components as integers.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool WholeNumbers { get; set; }

    /// <summary>For <c>blockList</c> fields: the number of the first block the game reads
    /// (WeaponInfo0, but Objective1).</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int StartIndex { get; set; }

    /// <summary>For <c>blockList</c> fields: how block numbers behave. Omitted: the game stops
    /// at the first gap, and removing a block renumbers the later ones. <c>fixed</c>: gaps are
    /// reported, but other files refer to the numbers, so they are never changed.
    /// <c>sparse</c>: numbers are never changed and gaps are not reported.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Numbering { get; set; }

    /// <summary>For <c>blockList</c> fields: the name of a top-level block whose
    /// key values name the blocks to list instead of matching a <c>BlockName</c>
    /// prefix (for example .siege Teams team1/team2 name the team blocks).</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? BlockNamesFrom { get; set; }

    /// <summary>For <c>rawBlockList</c> fields: top-level key/block name whose
    /// following top-level blocks are listed as editable raw-text blocks
    /// (for example .jkb chat groups after BEGIN_CHAT_GROUPS).</summary>
    public string? Marker { get; set; }

    /// <summary>For <c>classList</c> fields: name of the hidden <c>blockList</c>
    /// field that supplies subclass block/key configuration.</summary>
    public string? SubclassesField { get; set; }

    /// <summary>True when a field is edited inside another form editor (for
    /// example subclasses under the mbtc class list) instead of its own tab.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool HideInForm { get; set; }

    /// <summary>What a field points at (model/skin/shader/sound/effect/file/saber/npc/veh/vwp/weapon/mbch).</summary>
    public string? RefKind { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? AssetRoles { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool SharedAssetRoles { get; set; }

    /// <summary>Optional game ids in which <see cref="RefKind"/> applies. Elsewhere the field
    /// works as if it had none.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? RefGames { get; set; }

    internal bool IsReferenceForGame(string? gameId) => RefGames is not { Count: > 0 } ||
        gameId != null && RefGames.Contains(gameId, StringComparer.OrdinalIgnoreCase);

    /// <summary>Conditional visibility rule (M10): the field shows in the form only
    /// while the condition holds. Hidden fields keep their document values.</summary>
    public FieldVisibilityCondition? VisibleWhen { get; set; }

    /// <summary>Variant family id (M10): slot N of the family shows only when slot
    /// N-1 (same field family, e.g. model_2 after model_1) is populated.</summary>
    public string? VariantGroup { get; set; }

    /// <summary>Advisory relations to other fields (AUD-22): while a relation's condition
    /// holds, the form shows its message as a note below this field. Relations never
    /// change or remove a value, and missing values count as empty.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<FieldRelationTemplate>? Relations { get; set; }

    public List<FieldTemplate> Fields { get; set; } = new();
}

/// <summary>Conditional visibility rule for a field (M10). Any combination of
/// Equal/OneOf/NotEmpty may be set; all present clauses must hold.</summary>
public sealed class FieldVisibilityCondition
{
    public string Field { get; set; } = string.Empty;

    [System.Text.Json.Serialization.JsonPropertyName("Equals")]
    public string? Equal { get; set; }

    public List<string>? OneOf { get; set; }

    public bool NotEmpty { get; set; }

    /// <summary>True when the referenced field is absent or blank.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Empty { get; set; }
}

/// <summary>One clause of a <see cref="FieldRelationTemplate"/> (AUD-22). Every clause that
/// is set must hold, as in <see cref="FieldVisibilityCondition"/>, plus numeric clauses for
/// pairs such as an explicit splash radius of 0. An empty <see cref="Field"/> tests the
/// field that carries the relation.</summary>
public sealed class FieldRelationCondition
{
    public string Field { get; set; } = string.Empty;

    [System.Text.Json.Serialization.JsonPropertyName("Equals")]
    public string? Equal { get; set; }

    public List<string>? OneOf { get; set; }

    /// <summary>True when the tested field is absent or blank.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Empty { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool NotEmpty { get; set; }

    /// <summary>The tested token parses as a number greater than this.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? GreaterThan { get; set; }

    /// <summary>The tested token parses as a number equal to this. Absent or non-numeric
    /// tokens do not match, so only an explicit value counts.</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? EqualsNumber { get; set; }
}

/// <summary>Advisory relation between fields (AUD-22): while <see cref="When"/> and
/// <see cref="AndWhen"/> both hold, the form shows <see cref="Message"/> below the field.
/// <see cref="JumpTo"/> names the field the note jumps to. With <see cref="FallsBackTo"/>
/// set, the relation instead reports the number-list slots of this field that are missing
/// and fall back to that base field's current value.</summary>
public sealed class FieldRelationTemplate
{
    public FieldRelationCondition When { get; set; } = new();
    public FieldRelationCondition? AndWhen { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? JumpTo { get; set; }
    public string? FallsBackTo { get; set; }
}

/// <summary>
/// Real-world files carry author-invented keys beyond the schema (e.g.
/// WP_BlasterFlags). A dynamic field binds any key matching a regex to a
/// prototype editor while the raw token layer keeps everything byte-stable.
/// </summary>
public sealed class DynamicFieldTemplate
{
    public string Pattern { get; set; } = string.Empty;
    public FieldTemplate Field { get; set; } = new();
}

public sealed class TemplateGrid
{
    public List<GridColumnTemplate> Columns { get; set; } = new();
}

public sealed class GridColumnTemplate
{
    public string Field { get; set; } = string.Empty;
    public string Header { get; set; } = string.Empty;
    public string Format { get; set; } = "plain";
}

public sealed class TemplateSection
{
    public string Title { get; set; } = string.Empty;
    public List<string> Fields { get; set; } = new();
}

public sealed class ComputedFieldTemplate
{
    public string Field { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
}

public sealed record EnumLevelDoc(int Level, string? Name, string? Effect, int? FpCost);

/// <summary>Class specials that can trigger an attribute, and the cases where the game
/// triggers it without one.</summary>
public sealed record SpecialBinding(
    IReadOnlyList<string> Specials, IReadOnlyList<SpecialBindingException>? Unless = null);

/// <summary>Applies when every condition that is set matches.</summary>
public sealed record SpecialBindingException(string? Class = null, string? Attribute = null);

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
public enum RegenState
{
    /// <summary>Standing still, crouched or walking.</summary>
    Resting,
    Running,
    Sprinting,
    /// <summary>Holding primary fire while resting.</summary>
    Firing,
    RunningFiring,
    LowPower,
    /// <summary>After 6 seconds, when the bonus reaches its maximum.</summary>
    Meditating,
    OutOfCombat,
    Raging
}

/// <summary>Points gained per interval. One amount covers every rank, otherwise ranks 0 to 3 are listed.</summary>
public sealed record RegenRate(RegenState State, IReadOnlyList<int> Amounts);

/// <summary>Built-in regeneration of an MB2 resource at a multiplier of 1.</summary>
/// <param name="RankAttributes">Attributes that select this resource and set its rank. The first one held wins.</param>
/// <param name="Priority">Order in which the game applies the attributes. The highest replaces the others.</param>
public sealed record ResourceRegen(
    int IntervalMs, IReadOnlyList<RegenRate> Rates, IReadOnlyList<string>? RankAttributes = null,
    int Priority = 0, bool AppliesForceRegenTwice = false);

public sealed record EnumValue(
    string Value,
    string Label,
    string? Description = null,
    int? MaxRank = null,
    IReadOnlyList<EnumLevelDoc>? Levels = null,
    IReadOnlyList<string>? Games = null,
    string? Mode = null)
{
    /// <summary>Editor hint only. Authored tokens remain valid for every lookup.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsIncomplete { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public SpecialBinding? SpecialBinding { get; init; }

    /// <summary>Specials an MB2 class has in slots 1-4 when it omits them. Null when unknown.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<string>? DefaultSpecials { get; init; }

    /// <summary>The same for melee slots 1-4. Null when there are none or DefaultSpecials is null.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<string>? DefaultMeleeSpecials { get; init; }

    /// <summary>Resource an MB2 class has without a resource key or attribute. Null when unknown.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? DefaultResource { get; init; }

    /// <summary>Null when the resource has no regeneration of its own.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public ResourceRegen? Regeneration { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string DisplayLabel => Mode switch
    {
        "sp" => $"{Label} (SP only)",
        "mp" => $"{Label} (MP only)",
        _ => Label
    };

    /// <summary>The description followed by one line for each documented level.</summary>
    internal IEnumerable<string> HelpLines()
    {
        if (!string.IsNullOrWhiteSpace(Description)) yield return Description;
        foreach (var level in Levels ?? [])
        {
            if (!string.IsNullOrWhiteSpace(level.Effect))
                yield return $"{level.Name ?? $"Level {level.Level}"} — {level.Effect}";
        }
    }
}

public sealed class EnumData
{
    public string Id { get; set; } = string.Empty;
    public string? Source { get; set; }
    public List<string>? Games { get; set; }
    public IReadOnlyList<EnumValue> Values { get; set; } = [];

    private HashSet<string>? _tokens;

    /// <summary>Case-insensitive lookup for long lists. Call only once loading has finished.</summary>
    internal bool Contains(string token) =>
        (_tokens ??= Values.Select(v => v.Value).ToHashSet(StringComparer.OrdinalIgnoreCase)).Contains(token);
}

// ---------------------------------------------------------------------------

/// <summary>
/// Loads shared enums and game-specific replacements once per template directory.
/// </summary>
public sealed class EnumDataService
{
    private readonly Dictionary<string, EnumData> _enums = new(StringComparer.OrdinalIgnoreCase);
    internal bool HasValues => _enums.Values.Any(data => data.Values.Count > 0);

    private readonly Dictionary<GameKind, EnumDataService> _profiles;
    private readonly List<string> _loadProblems = new();

    /// <summary>Enum files that were skipped, each with the reason.</summary>
    public IReadOnlyList<string> LoadProblems => _loadProblems;

    private EnumDataService(Dictionary<GameKind, EnumDataService> profiles, GameKind game)
    {
        _profiles = profiles;
        Game = game;
    }

    /// <summary>The game these lookups belong to; null for the unscoped union of all games.</summary>
    public GameKind? Game { get; }

    public EnumDataService ForGame(GameKind game) => _profiles[game];

    public EnumDataService(string directory)
    {
        _profiles = new();
        foreach (var game in Enum.GetValues<GameKind>())
        {
            _profiles.Add(game, new EnumDataService(_profiles, game));
        }

        var overrides = new List<EnumData>();
        if (!Directory.Exists(directory))
        {
            return;
        }

        var composer = new EnumComposer(Path.GetFullPath(Path.Combine(directory, "..")));
        foreach (string path in Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                var data = composer.Load(path);
                if (data.Games is { Count: > 0 })
                    overrides.Add(data);
                else
                    _enums[data.Id] = data;
            }
            catch (Exception ex) when (TemplateService.IsLoadFailure(ex))
            {
                _loadProblems.Add($"enums/{Path.GetFileName(path)}: {ex.Message}");
            }
        }

        foreach (var data in _enums.Values.Concat(overrides))
        {
            bool shared = data.Values.All(v => v.Games is not { Count: > 0 } && v.Mode == null);
            foreach (var (game, profile) in _profiles)
            {
                string id = game.TemplateId();
                if (data.Games is { Count: > 0 } && !data.Games.Contains(id, StringComparer.OrdinalIgnoreCase))
                    continue;

                profile._enums[data.Id] = new EnumData
                {
                    Id = data.Id,
                    Source = data.Source,
                    Values = shared ? data.Values : data.Values.Where(v => v.Games is not { Count: > 0 } ||
                        v.Games.Contains(id, StringComparer.OrdinalIgnoreCase))
                        // SP/MP differences describe the two OpenJK loaders. MB2 has its own MP loader.
                        .Select(v => game == GameKind.MB2 && v.Mode != null ? v with { Mode = null } : v)
                        .ToList().AsReadOnly()
                };
            }
        }

        // Without a profile, preserve the union for mixed-game imports and inspection.
        foreach (var data in overrides)
        {
            if (!_enums.TryGetValue(data.Id, out var combined))
            {
                combined = new EnumData { Id = data.Id, Source = data.Source };
                _enums.Add(data.Id, combined);
            }

            combined.Values = combined.Values.Concat(data.Values)
                .DistinctBy(v => v.Value, StringComparer.OrdinalIgnoreCase).ToList().AsReadOnly();
        }
    }

    public IReadOnlyList<EnumValue> GetFieldValues(FieldTemplate field)
    {
        var values = GetEnum(field.EnumRef)?.Values ?? [];
        return field.StandaloneValues is { Count: > 0 } extra ? [.. extra, .. values] : values;
    }

    public EnumData? GetEnum(string? id) =>
        id != null && _enums.TryGetValue(id, out var data) ? data : null;
}

/// <summary>
/// Template engine (M1): loads Templates/formats/*.json, resolves enumRef against
/// the enum data layer, and exposes per-field metadata for M2+ form/grid binding.
/// </summary>
public sealed class TemplateService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly List<FormatTemplate> _templates = new();
    private readonly EnumDataService _enums;

    public EnumDataService Enums => _enums;

    internal static readonly Lazy<TemplateService> Default = new(() => new(
        Path.Combine(AppContext.BaseDirectory, "Templates", "formats"),
        new EnumDataService(Path.Combine(AppContext.BaseDirectory, "Templates", "enums"))));

    internal AssetCategoryCatalog Categories { get; }

    public TemplateService(string formatsDirectory, EnumDataService enums)
    {
        _enums = enums;
        _loadProblems = [.. enums.LoadProblems];
        foreach (string path in Directory.Exists(formatsDirectory) ? Directory.EnumerateFiles(formatsDirectory, "*.json") : [])
        {
            try
            {
                var template = TemplateComposer.Load(path, JsonOptions);
                if (template?.Format == null) throw new JsonException("Expected a Format.");
                if (template.Grid?.Columns == null || template.Computed == null ||
                    template.Grid.Columns.Any(c => c == null) || template.Computed.Any(f => f == null))
                    throw new JsonException("Invalid grid or computed field list.");
                foreach (var column in template.Grid.Columns.Where(c => c.Format == "computed"))
                {
                    string? kind = template.Computed.SingleOrDefault(f => f.Field == column.Field)?.Kind;
                    bool supported = kind switch
                    {
                        "mainDamage" or "mainFireTime" or "damagePerSecond" => template.Format == "wpn",
                        "mbchPower" or "sclPower" or "npcPower" or "vehPower" or "wpnPower" => kind == template.Format + "Power",
                        _ => false
                    };
                    if (!supported) throw new JsonException($"Unsupported computed kind '{kind}' for {column.Field}.");
                }
                if (template.FileNames?.Any(InvalidPattern) == true)
                    throw new JsonException("Use one wildcard at a basename boundary or before the extension.");
                _templates.Add(template);
            }
            catch (Exception ex) when (IsLoadFailure(ex))
            {
                _loadProblems.Add($"formats/{Path.GetFileName(path)}: {ex.Message}");
            }
        }
        Categories = new(Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(formatsDirectory)) ?? "",
            "asset-categories"), _templates, _loadProblems);
    }

    private readonly List<string> _loadProblems;

    /// <summary>Template, category and enum files that were skipped, each with the reason.</summary>
    public IReadOnlyList<string> LoadProblems => _loadProblems;

    /// <summary>JsonNode throws ArgumentException for duplicate property names and
    /// InvalidOperationException for values of the wrong type.</summary>
    internal static bool IsLoadFailure(Exception ex) => ex is JsonException or IOException
        or UnauthorizedAccessException or ArgumentException or InvalidOperationException;

    public IReadOnlyList<FormatTemplate> Templates => _templates;

    private static bool InvalidPattern(string name)
    {
        if (string.IsNullOrEmpty(name) || name.IndexOfAny(['/', '\\', '?']) >= 0) return true;
        int star = name.IndexOf('*');
        return star >= 0 && (star != name.LastIndexOf('*') ||
            star != 0 && star != name.Length - 1 && star != name.LastIndexOf('.') - 1);
    }

    public FormatTemplate? FindForExtension(string extension)
    {
        string ext = extension.ToLowerInvariant();
        return _templates.FirstOrDefault(t =>
            t.FileNames is not { Count: > 0 } &&
            t.Extensions.Any(e => string.Equals(e, ext, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Finds the template for an entry path. Templates scoped with
    /// <c>FileNames</c> only match their declared file names, so formats that
    /// share an extension resolve by file name. Other templates match by
    /// extension alone, preserving behavior for existing formats.</summary>
    public FormatTemplate? FindForFile(string entryPath, GameKind? game = null) =>
        FindForGame(entryPath, game?.TemplateId());

    internal FormatTemplate? FindForGame(string entryPath, string? gameId)
    {
        string ext = EntryPaths.Extension(entryPath);
        string fileName = EntryPaths.FileName(entryPath);
        FormatTemplate? fallback = null;
        string? pattern = null;
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        foreach (var template in _templates)
        {
            if (template.Format == "playerdef" && !KnownFormats.IsPlayerDefinition(entryPath)) continue;
            if (template.Format == "bot" && !KnownFormats.IsBot(entryPath)) continue;
            if (!template.Extensions.Contains(ext, StringComparer.OrdinalIgnoreCase)) continue;
            if (template.FileNames is not { Count: > 0 } names)
            {
                fallback ??= template;
                continue;
            }
            // Without a profile only universal named formats are safe.
            bool Supports(string id) => template.Games.Contains(id, StringComparer.OrdinalIgnoreCase);
            if (template.Games.Count > 0 && !(gameId != null ? Supports(gameId) :
                Enum.GetValues<GameKind>().All(kind => Supports(kind.TemplateId())))) continue;
            foreach (string name in names)
            {
                int star = name.IndexOf('*');
                if (name.Equals(fileName, comparison)) return template;
                if (star < 0 || fileName.Length < name.Length - 1 ||
                    !fileName.StartsWith(name[..star], comparison) ||
                    !fileName.EndsWith(name[(star + 1)..], comparison) ||
                    pattern != null && ComparePatterns(name, template, pattern, fallback!) >= 0) continue;
                pattern = name;
                fallback = template;
            }
        }
        return fallback;
    }

    // Longer patterns sort first. Ties use the pattern, then the format ID, never the discovery order.
    private static int ComparePatterns(string name, FormatTemplate template, string other, FormatTemplate otherTemplate)
    {
        int order = other.Length.CompareTo(name.Length);
        if (order == 0) order = StringComparer.OrdinalIgnoreCase.Compare(name, other);
        return order != 0 ? order : StringComparer.OrdinalIgnoreCase.Compare(template.Format, otherTemplate.Format);
    }

    public EnumData? ResolveEnum(string? enumRef) => _enums.GetEnum(enumRef);

    /// <summary>Finds a dynamic-field prototype whose regex matches the key.</summary>
    public FieldTemplate? FindDynamicField(FormatTemplate template, string key) =>
        FindDynamicFieldFor(template, key);

    /// <summary>The one dynamic-field lookup used by the form, validation, comparison
    /// and MCP tools. Copies every property of the prototype, then sets the key and
    /// label; templates are immutable after loading, so nested lists stay shared.
    /// DynamicField_CopiesEveryWritableProperty fails if a new schema property is
    /// left out of this copy. Explicit assignments keep the per-token scan path
    /// free of reflection.</summary>
    internal static FieldTemplate? FindDynamicFieldFor(FormatTemplate template, string key)
    {
        foreach (var dynamic in template.DynamicFields)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(
                    key, dynamic.Pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                var prototype = dynamic.Field;
                return new FieldTemplate
                {
                    Field = key,
                    Aliases = prototype.Aliases,
                    Label = PrettifyKey(key),
                    Type = prototype.Type,
                    SpaceSeparated = prototype.SpaceSeparated,
                    MaxTokens = prototype.MaxTokens,
                    BlockNames = prototype.BlockNames,
                    MaxBlocks = prototype.MaxBlocks,
                    AppliesTo = prototype.AppliesTo,
                    EnumRef = prototype.EnumRef,
                    StandaloneValues = prototype.StandaloneValues,
                    AllowOtherValues = prototype.AllowOtherValues,
                    MinLevel = prototype.MinLevel,
                    OmittedLevel = prototype.OmittedLevel,
                    MaxLevel = prototype.MaxLevel,
                    Multi = prototype.Multi,
                    Quoted = prototype.Quoted,
                    Unquoted = prototype.Unquoted,
                    Leading = prototype.Leading,
                    Repeated = prototype.Repeated,
                    PerOccurrence = prototype.PerOccurrence,
                    Collapsible = prototype.Collapsible,
                    Required = prototype.Required,
                    AllowBlank = prototype.AllowBlank,
                    RequiredWhen = prototype.RequiredWhen,
                    OptionalWhen = prototype.OptionalWhen,
                    Unique = prototype.Unique,
                    UniqueIgnoreWhen = prototype.UniqueIgnoreWhen,
                    WarningLength = prototype.WarningLength,
                    WarningPrefix = prototype.WarningPrefix,
                    MaxLength = prototype.MaxLength,
                    LengthUnit = prototype.LengthUnit,
                    WarningMin = prototype.WarningMin,
                    WarningMax = prototype.WarningMax,
                    BladeColor = prototype.BladeColor,
                    NumberListCount = prototype.NumberListCount,
                    NumberListSeparator = prototype.NumberListSeparator,
                    NumberListAllowOmitted = prototype.NumberListAllowOmitted,
                    NumericEnum = prototype.NumericEnum,
                    WarnUnknownNumericValue = prototype.WarnUnknownNumericValue,
                    StoreEnumIndex = prototype.StoreEnumIndex,
                    Default = prototype.Default,
                    Min = prototype.Min,
                    Max = prototype.Max,
                    Regex = prototype.Regex,
                    Description = prototype.Description,
                    Games = prototype.Games,
                    BlockName = prototype.BlockName,
                    HeaderValue = prototype.HeaderValue,
                    ComponentLabels = prototype.ComponentLabels,
                    WholeNumbers = prototype.WholeNumbers,
                    StartIndex = prototype.StartIndex,
                    Numbering = prototype.Numbering,
                    BlockNamesFrom = prototype.BlockNamesFrom,
                    Marker = prototype.Marker,
                    SubclassesField = prototype.SubclassesField,
                    HideInForm = prototype.HideInForm,
                    RefKind = prototype.RefKind,
                    AssetRoles = prototype.AssetRoles,
                    SharedAssetRoles = prototype.SharedAssetRoles,
                    RefGames = prototype.RefGames,
                    VisibleWhen = prototype.VisibleWhen,
                    VariantGroup = prototype.VariantGroup,
                    Relations = prototype.Relations,
                    Fields = prototype.Fields
                };
            }
        }

        return null;
    }

    // Split before each uppercase letter (after '_' becomes a space), trim the
    // parts and drop empties: "WP_FooFlags" -> "W P Foo Flags". Handwritten so
    // the per-token dynamic lookup does not pay for a regex split.
    private static string PrettifyKey(string key)
    {
        string spaced = key.Replace('_', ' ');
        var parts = new List<string>();
        var current = new StringBuilder();
        for (int i = 0; i < spaced.Length; i++)
        {
            char c = spaced[i];
            if (i > 0 && c is >= 'A' and <= 'Z')
            {
                parts.Add(current.ToString());
                current.Clear();
            }

            current.Append(c);
        }

        parts.Add(current.ToString());
        return string.Join(" ", parts.Select(p => p.Trim()).Where(p => p.Length > 0));
    }

    public FieldOptions GetFieldOptions(FieldTemplate field)
    {
        var values = _enums.GetFieldValues(field);
        return new FieldOptions(
            values.Select(v => v.Value).ToList(),
            values.Select(v => v.DisplayLabel).ToList(),
            values.Select(v => v.MaxRank).ToList(),
            field.MaxLevel,
            field.Min,
            field.Max);
    }
}

public sealed record FieldOptions(
    IReadOnlyList<string> Values,
    IReadOnlyList<string> Labels,
    IReadOnlyList<int?> MaxRanks,
    int? MaxLevel,
    double? Min,
    double? Max);
