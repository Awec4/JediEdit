using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services;

/// <summary><c>IsMajor</c> is reserved for problems that crash the game on load.</summary>
public sealed record ValidationIssue(string Field, string Message, string Code, bool IsError, bool IsMajor = false);

/// <summary>
/// Field validation for template-driven editing (plan §M2): allowed enum values,
/// int/float ranges, per-token max levels, standalone field values,
/// and the MB2 R22.0 file, block and parsed value limits.
/// </summary>
public static class MbchValidator
{
    public const int MbchCharacterLimit = 16384;
    public const int SclCharacterLimit = 4096;
    public const int TeamCharacterLimit = 2048;
    public const int SiegeCharacterLimit = 16384;
    public const int Mb2SiegeCharacterLimit = 32768;

    /// <summary>MB2 doubles MAX_SIEGE_INFO_SIZE. All three R22.7 DLLs load
    /// maps/default.siege instead of a file that reaches it.</summary>
    internal static int SiegeLimit(EnumDataService enums) =>
        enums.Game == GameKind.MB2 ? Mb2SiegeCharacterLimit : SiegeCharacterLimit;

    public static IReadOnlyList<ValidationIssue> Validate(
        FaDocument document, FormatTemplate template, EnumDataService enums, string serialized,
        FaBlockToken? targetBlock = null) => Validate(document, template, enums, serialized, targetBlock, null);

    internal static IReadOnlyList<ValidationIssue> Validate(FaDocument document, FormatTemplate template,
        EnumDataService enums, string serialized, FaBlockToken? targetBlock, LoadErrorCheck.BlockIndex? index)
    {
        var issues = new List<ValidationIssue>();

        List<FaToken>? headerScope = template.IsBlockEntries
            ? (targetBlock ?? document.Tokens.OfType<FaBlockToken>().FirstOrDefault())?.Children
            : template.IsTopLevel
                ? document.Tokens
                : document.FindBlock(template.HeaderBlock!)?.Children;
        var fields = template.Fields
            .Where(f => f.IsScalar)
            .ToList();

        if (!template.IsBlockEntries && headerScope != null)
        {
            ValidateScopeValues(headerScope, template.IsTopLevel ? null : document.FindBlock(template.HeaderBlock!),
                key => fields.FirstOrDefault(f => f.Matches(key)) ?? FindDynamic(template, key),
                string.Empty, template, enums, issues, document.Encoding);
        }

        if (template.IsBlockEntries)
        {
            // Block-entry templates validate one block per row; callers that
            // scan a whole file get every top-level block checked.
            index ??= new(document, template);
            foreach (var block in index.SelectBlocks(targetBlock))
            {
                string label = index.Label(block);
                ValidateBlockChildren(block, template.Fields, enums, issues, label, document.Encoding, template);
            }
        }

        foreach (var blockField in template.Fields.Where(f => f.Type is "block" or "classList"))
        {
            string blockName = blockField.BlockName ?? blockField.Field;
            foreach (var block in document.Tokens.OfType<FaBlockToken>()
                         .Where(b => b.Key.Equals(blockName, StringComparison.OrdinalIgnoreCase)))
            {
                ValidateBlockChildren(block, blockField.Fields, enums, issues, blockName, document.Encoding, template);
            }
        }

        // blockList blocks (WeaponInfoN, ForceInfoN, SubclassesForClass*, .siege teams).
        foreach (var blockList in template.Fields.Where(f => f.Type == "blockList"))
        {
            foreach (var block in TemplateBlocks.Find(document, blockList))
            {
                ValidateBlockChildren(block, blockList.Fields, enums, issues, blockList.BlockName ?? blockList.Field, document.Encoding, template);
            }
        }

        if (template.RepeatedBlocks is { } repeated)
        {
            foreach (var (block, label) in TemplateBlocks.Repeated(document.Tokens, repeated))
            {
                ValidateBlockChildren(block, repeated.Fields, enums, issues, label, document.Encoding, template);
                foreach (var nested in TemplateBlocks.ChildBlocks(repeated.Fields))
                {
                    foreach (var child in block.Children.OfType<FaBlockToken>().Where(b => TemplateBlocks.IsBlockOf(b, nested)))
                    {
                        ValidateBlockChildren(child, nested.Fields, enums, issues, $"{label}:{child.Key}", document.Encoding, template);
                    }
                }
            }
        }

        issues.AddRange(CheckFileLimits(template, document, serialized, enums, targetBlock, index));

        return issues.Distinct().ToList();
    }

    /// <summary>The loader reads into 65536 bytes and refuses a file that leaves no room for the end.</summary>
    internal const int EffectByteLimit = 65535;

    internal static IEnumerable<ValidationIssue> CheckFileLimits(
        FormatTemplate template, FaDocument document, string serialized, EnumDataService enums,
        FaBlockToken? targetBlock = null, LoadErrorCheck.BlockIndex? index = null)
    {
        var loadErrors = LoadErrorCheck.Find(document, template, targetBlock, index);
        return loadErrors
            .Concat(LoadErrorCheck.FindUnclosedBlocks(document, targetBlock, index)
                .Where(unclosed => loadErrors.All(e => e.Field != unclosed.Field)))
            .Concat(CheckFormatLimits(template, document, serialized, enums));
    }

    private static IEnumerable<ValidationIssue> CheckFormatLimits(
        FormatTemplate template, FaDocument document, string serialized, EnumDataService enums)
    {
        int bytes = document.FileSize(serialized);
        if (template.Extensions.Contains(".mbch", StringComparer.OrdinalIgnoreCase))
        {
            return CheckSizes(document, bytes).Concat(ClassSpecialBindings.Check(document, enums));
        }

        if (template.Extensions.Contains(".scl", StringComparer.OrdinalIgnoreCase))
        {
            return CheckSclSizes(bytes);
        }

        if (template.Extensions.Contains(".team", StringComparer.OrdinalIgnoreCase))
        {
            return CheckTeamSizes(bytes);
        }

        if (template.Extensions.Contains(".siege", StringComparer.OrdinalIgnoreCase))
        {
            return CheckSiegeSizes(bytes, enums);
        }

        if (template.Extensions.Contains(".efx", StringComparer.OrdinalIgnoreCase) && bytes >= EffectByteLimit)
        {
            return [new("(file)", $"File is {bytes} bytes. The game does not load effects of {EffectByteLimit} bytes or more.", DiagnosticCodes.SizeLimitExceeded, true)];
        }

        return [];
    }

    internal static IEnumerable<ValidationIssue> CheckSclSizes(int bytes)
    {
        if (bytes >= SclCharacterLimit)
            yield return new("(file)", $"File is {bytes} bytes and must be under the {SclCharacterLimit} byte JA siege class limit.", DiagnosticCodes.SizeLimitExceeded, true);
        else if (bytes > SclCharacterLimit - 256)
            yield return new("(file)", $"File is {bytes}/{SclCharacterLimit} bytes, approaching the JA siege class limit.", DiagnosticCodes.SizeLimitApproaching, false);
    }

    internal static IEnumerable<ValidationIssue> CheckTeamSizes(int bytes)
    {
        if (bytes >= TeamCharacterLimit)
            yield return new("(file)", $"File is {bytes} bytes and must be under the {TeamCharacterLimit} byte JA siege team limit.", DiagnosticCodes.SizeLimitExceeded, true);
        else if (bytes > TeamCharacterLimit - 256)
            yield return new("(file)", $"File is {bytes}/{TeamCharacterLimit} bytes, approaching the JA siege team limit.", DiagnosticCodes.SizeLimitApproaching, false);
    }

    internal static IEnumerable<ValidationIssue> CheckSiegeSizes(int bytes, EnumDataService enums)
    {
        int limit = SiegeLimit(enums);
        string game = enums.Game == GameKind.MB2 ? "MB2" : "JA";
        if (bytes >= limit)
            yield return new("(file)", $"File is {bytes} bytes and must be under the {limit} byte {game} siege map limit.", DiagnosticCodes.SizeLimitExceeded, true);
        else if (bytes > limit - 512)
            yield return new("(file)", $"File is {bytes}/{limit} bytes, approaching the {game} siege map limit.", DiagnosticCodes.SizeLimitApproaching, false);
    }

    internal static IEnumerable<ValidationIssue> CheckSizes(FaDocument document, int bytes)
    {
        if (bytes > MbchCharacterLimit)
            yield return new("(file)", $"File is {bytes} bytes, over the {MbchCharacterLimit} byte MBCH limit.", DiagnosticCodes.SizeLimitExceeded, true);
        else if (bytes > MbchCharacterLimit - 512)
            yield return new("(file)", $"File is {bytes}/{MbchCharacterLimit} bytes, approaching the MBCH limit.", DiagnosticCodes.SizeLimitApproaching, false);

        foreach (var block in document.Tokens.OfType<FaBlockToken>())
        {
            int limit = block.Key.Equals("ClassInfo", StringComparison.OrdinalIgnoreCase) ? 8192
                : block.Key.StartsWith("WeaponInfo", StringComparison.OrdinalIgnoreCase) ? 4096
                : block.Key.StartsWith("ForceInfo", StringComparison.OrdinalIgnoreCase) ? 2048 : 0;
            if (limit == 0)
                continue;

            int size = block.Children.Sum(child => document.ByteCount(child.RawText));
            if (size >= limit)
                yield return new(block.Key, $"{block.Key} contains {size} bytes and must be under {limit} bytes.", DiagnosticCodes.SizeLimitExceeded, true);
            else if (size > limit - 256)
                yield return new(block.Key, $"{block.Key} is approaching its {limit} byte limit.", DiagnosticCodes.SizeLimitApproaching, false);

            foreach (var field in block.Children.OfType<FaKeyValueToken>())
            {
                if (document.ByteCount(field.Value) >= 2048)
                    yield return new(field.Key, $"{block.Key}.{field.Key} must be under 2048 bytes.", DiagnosticCodes.SizeLimitExceeded, true);
            }
        }
    }

    private static void ValidateBlockChildren(
        FaBlockToken block, List<FieldTemplate> blockFields, EnumDataService enums,
        List<ValidationIssue> issues, string blockName, Encoding encoding, FormatTemplate template)
    {
        foreach (var group in blockFields.Where(f => f.Type == "anonymousBlocks"))
        {
            int number = 0;
            foreach (var child in block.Children.OfType<FaBlockToken>().Where(b => b.IsAnonymous))
            {
                ValidateBlockChildren(child, group.Fields, enums, issues, $"{blockName}:{group.Field} {++number}", encoding, template);
            }
        }

        foreach (var named in TemplateBlocks.NamedBlocks(blockFields))
        {
            foreach (var child in block.Children.OfType<FaBlockToken>().Where(b => TemplateBlocks.IsBlockOf(b, named)))
            {
                ValidateBlockChildren(child, named.Fields, enums, issues, $"{blockName}:{child.Key} {named.HeaderValue}", encoding, template);
            }
        }

        ValidateScopeValues(block.Children, block,
            key => blockFields.FirstOrDefault(f => f.IsScalar && f.Matches(key))
                   ?? (ReferenceEquals(blockFields, template.Fields) ? FindDynamic(template, key) : null),
            $"{blockName}:", template, enums, issues, encoding);

        foreach (var nested in blockFields.Where(f => f.Type == "blockList"))
        {
            foreach (var child in TemplateBlocks.FindInScope(block.Children, nested))
            {
                ValidateBlockChildren(child, nested.Fields, enums, issues, $"{blockName}:{child.Key}", encoding, template);
            }
        }
    }

    /// <summary>Checks the values of one block as the game reads them. Layout problems come from
    /// <see cref="LineLayout"/>, as in <see cref="FileDiagnosticsService"/>, so that the form and
    /// Diagnostics report the same problem with the same code.</summary>
    private static void ValidateScopeValues(
        List<FaToken> scope, FaBlockToken? block, Func<string, FieldTemplate?> resolve, string prefix,
        FormatTemplate template, EnumDataService enums, List<ValidationIssue> issues, Encoding encoding)
    {
        bool IsKey(string key) => resolve(key) != null;
        var layout = new List<DiagnosticIssue>();
        var stray = LineLayout.FindStrayText(scope, template, IsKey);
        var ignored = stray.Values.SelectMany(t => t).ToHashSet();
        foreach (var token in stray.Keys.Where(t => !ignored.Contains(t)))
        {
            layout.Add(LineLayout.StrayTextIssue(token, prefix, block?.Key, block));
        }

        LineLayout.CheckScope(scope, prefix, block?.Key, block, template, IsKey, ignored, layout);
        AddLayoutIssues();

        foreach (var kv in scope.OfType<FaKeyValueToken>().Where(t => !ignored.Contains(t)))
        {
            if (resolve(kv.Key) is not { } field)
            {
                continue;
            }

            string? value = LineLayout.CheckValue(
                kv, field, prefix, block?.Key, block, template, IsKey,
                text => ValidateValue(kv.Key, text, field, enums, false, encoding) is not { IsError: true }, layout);
            AddLayoutIssues();
            // An argument list can contain individually quoted paths, e.g. animMap frames.
            if (value == null || (field.Type == "directive" && !kv.IsValueQuoted && field.Regex == null))
            {
                continue;
            }

            ValidateValue($"{prefix}{kv.Key}", value, field, enums, issues, kv.IsValueQuoted, encoding);
        }

        void AddLayoutIssues()
        {
            // The load check reports the layouts that stop the game.
            issues.AddRange(layout.Where(i => !i.IsMajor).Select(i => new ValidationIssue(
                $"{prefix}{i.Key}", i.Message, i.Code, i.Severity == DiagnosticSeverity.Error)));
            layout.Clear();
        }
    }

    /// <summary>Checks template string-length limits. <see cref="FieldTemplate.MaxLength"/>
    /// is a blocking allocation limit; <see cref="FieldTemplate.WarningLength"/> is an
    /// OpenJK-style warning threshold (skipped when the blocking limit already applies).
    /// The count follows <see cref="FieldTemplate.LengthUnit"/>: bytes are counted in the
    /// file's <paramref name="encoding"/> (the C loader reads file bytes, so a fixed
    /// char[N] buffer truncates by bytes, not characters), characters in UTF-16 units.
    /// UTF-16 files always count characters: every ASCII letter takes two bytes there, and
    /// Diagnostics warns about the encoding itself.
    /// A quoted value is measured untrimmed, as the game reads the inside of the quotes;
    /// an unquoted token cannot contain surrounding whitespace. Severity is unchanged by
    /// the unit: the verified char[32] fields were measured in characters only when every
    /// character occupied one byte.</summary>
    internal static ValidationIssue? LengthIssue(
        string fieldKey, string value, FieldTemplate field, Encoding? encoding = null, bool isQuoted = false)
    {
        string measured = isQuoted ? value : value.Trim();
        if (measured.Length == 0)
        {
            return null;
        }

        bool bytes = encoding is not UnicodeEncoding &&
            string.Equals(field.LengthUnit, "bytes", StringComparison.OrdinalIgnoreCase);
        int count = bytes ? (encoding ?? Encoding.UTF8).GetByteCount(measured) : measured.Length;
        string unit = bytes ? "bytes" : "characters";

        if (field.MaxLength is int max && count > max)
        {
            return new ValidationIssue(
                fieldKey,
                $"Value is {count} {unit}; OpenJK's {max + 1}-byte allocation holds at most {max} {unit} plus a terminator.",
                DiagnosticCodes.LengthExceeded,
                true,
                true);
        }

        if (field.WarningLength is int warn && count > warn)
        {
            return new ValidationIssue(
                fieldKey,
                $"Value is {count} {unit}; OpenJK warns above {warn} {unit}.",
                DiagnosticCodes.LengthWarning,
                false);
        }

        return null;
    }

    /// <summary>Numbers per end of a range: one, or three for vectors and colours.</summary>
    internal static int RangeComponents(FieldTemplate field) => field.Type == "range" ? 1 : 3;

    /// <summary>A range is one value or a pair of values. The game stops at the first part that is not a
    /// number, keeps its default when a vector is incomplete, and accepts pairs in either order.</summary>
    private static ValidationIssue? NumberRangeIssue(string fieldKey, string value, FieldTemplate field)
    {
        int size = RangeComponents(field);
        string[] parts = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        foreach (string part in parts.Take(size * 2))
        {
            if (!float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) || !float.IsFinite(number))
                return new ValidationIssue(fieldKey, $"'{part}' is not a valid finite number.", DiagnosticCodes.InvalidNumber, true);
            if (field.Min is { } min && number < min)
                return new ValidationIssue(fieldKey, $"Value {part} is below minimum {min.ToString(CultureInfo.InvariantCulture)}.", DiagnosticCodes.RangeBelowMinimum, true);
            if (field.Max is { } max && number > max)
                return new ValidationIssue(fieldKey, $"Value {part} is above maximum {max.ToString(CultureInfo.InvariantCulture)}.", DiagnosticCodes.RangeAboveMaximum, true);
        }

        if (parts.Length > size * 2)
            return new ValidationIssue(fieldKey, $"The game reads only the first {size * 2} numbers.", DiagnosticCodes.RangeExtraIgnored, false);
        return parts.Length % size == 0
            ? null
            : new ValidationIssue(fieldKey, $"'{value}' must have {size} or {size * 2} numbers. The game ignores it.", DiagnosticCodes.RangeCountMismatch, true);
    }

    /// <summary>Checks a value against the pattern of its field.</summary>
    internal static ValidationIssue? PatternIssue(string fieldKey, string value, FieldTemplate field) =>
        field.Regex == null || Regex.IsMatch(value.Trim(), $"^(?:{field.Regex})$", RegexOptions.IgnoreCase)
            ? null
            : new ValidationIssue(fieldKey, $"The game cannot read '{value.Trim()}' here. {field.Description}".TrimEnd(), DiagnosticCodes.PatternMismatch, true);

    /// <summary>Validates a single value against its template field. Pass the file's
    /// <paramref name="encoding"/> when known so byte-unit length limits count its bytes.</summary>
    public static ValidationIssue? ValidateValue(
        string fieldKey, string value, FieldTemplate field, EnumDataService enums, bool isQuotedValue = true,
        Encoding? encoding = null)
    {
        var issues = ValidateValues(fieldKey, value, field, enums, isQuotedValue, encoding);
        // One result must never let a warning (or an ordinary error) hide a worse
        // problem: report major first, then errors, then warnings.
        return issues.FirstOrDefault(i => i.IsMajor)
            ?? issues.FirstOrDefault(i => i.IsError)
            ?? issues.FirstOrDefault();
    }

    internal static IReadOnlyList<ValidationIssue> ValidateValues(
        string fieldKey, string value, FieldTemplate field, EnumDataService enums, bool isQuotedValue,
        Encoding? encoding = null)
    {
        var issues = new List<ValidationIssue>();
        ValidateValue(fieldKey, value, field, enums, issues, isQuotedValue, encoding);
        return issues;
    }

    private static void ValidateValue(
        string fieldKey, string value, FieldTemplate field, EnumDataService enums, List<ValidationIssue> issues,
        bool isQuotedValue = true, Encoding? encoding = null)
    {
        if (value.Contains('"'))
        {
            // An authored unquoted token can keep a stray quote (the game parser
            // treats it as part of the token), while a quoted/new value cannot.
            issues.Add(new ValidationIssue(fieldKey, "Value cannot contain a double quote (\").", DiagnosticCodes.ValueContainsQuote, isQuotedValue));
            return;
        }

        // Quoted spaces are copied like any other text, so blank values can be too long as well.
        if (LengthIssue(fieldKey, value, field, encoding, isQuotedValue) is { } lengthIssue)
        {
            issues.Add(lengthIssue);
        }

        string trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            return;
        }

        if (PatternIssue(fieldKey, trimmed, field) is { } patternIssue)
        {
            issues.Add(patternIssue);
        }

        if (field.WarningPrefix is { } prefix && !trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(new ValidationIssue(fieldKey, $"'{trimmed}' should start with '{prefix}'. {field.Description}".TrimEnd(), DiagnosticCodes.PrefixMismatch, false));
        }

        switch (field.Type)
        {
            case "int":
                if (!long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out long integer))
                {
                    issues.Add(new ValidationIssue(fieldKey, $"'{trimmed}' is not a valid integer.", DiagnosticCodes.InvalidInteger, true));
                    break;
                }

                issues.AddRange(RangeCheck(fieldKey, trimmed, field));
                issues.AddRange(WarningRangeCheck(fieldKey, trimmed, field));
                if (field.NumericEnum && field.WarnUnknownNumericValue &&
                    enums.GetEnum(field.EnumRef) is { } named &&
                    !named.Values.Any(v => long.TryParse(v.Value, NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out long known) && known == integer))
                {
                    issues.Add(new ValidationIssue(fieldKey,
                        $"'{trimmed}' has no known name here (known: " +
                        $"{string.Join(", ", named.Values.Select(v => v.Value))}). The game may still accept it.",
                        DiagnosticCodes.UnknownNamedNumber, false));
                }

                break;

            case "bitmask":
                if (!int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                {
                    issues.Add(new ValidationIssue(fieldKey, $"'{trimmed}' is not a valid integer bitmask.", DiagnosticCodes.InvalidBitmask, true));
                    break;
                }

                issues.AddRange(RangeCheck(fieldKey, trimmed, field));
                issues.AddRange(WarningRangeCheck(fieldKey, trimmed, field));
                break;

            // The game stops at the suffix of a C number, so it reads the value as intended.
            case "float" when trimmed.EndsWith("f", StringComparison.OrdinalIgnoreCase) &&
                              float.TryParse(trimmed[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out float suffixed) &&
                              float.IsFinite(suffixed):
                issues.Add(new ValidationIssue(fieldKey, $"The game ignores the 'f' in '{trimmed}'. Remove it.", DiagnosticCodes.FloatSuffixIgnored, false));
                issues.AddRange(RangeCheck(fieldKey, trimmed[..^1], field));
                issues.AddRange(WarningRangeCheck(fieldKey, trimmed[..^1], field));
                if (BladeColorIssue(fieldKey, trimmed, field, suffixed) is { } suffixedBlade)
                {
                    issues.Add(suffixedBlade);
                }

                break;

            case "float":
                if (!float.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ||
                    float.IsNaN(number) || float.IsInfinity(number))
                {
                    issues.Add(new ValidationIssue(fieldKey, $"'{trimmed}' is not a valid finite number.", DiagnosticCodes.InvalidNumber, true));
                    break;
                }

                issues.AddRange(RangeCheck(fieldKey, trimmed, field));
                issues.AddRange(WarningRangeCheck(fieldKey, trimmed, field));
                if (BladeColorIssue(fieldKey, trimmed, field, number) is { } blade)
                {
                    issues.Add(blade);
                }

                break;

            case "vector3":
            {
                string[] components = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (components.Length != 3)
                {
                    issues.Add(new ValidationIssue(fieldKey,
                        $"'{trimmed}' must be three space-separated numbers (x y z).", DiagnosticCodes.VectorCountMismatch, true));
                    break;
                }

                for (int i = 0; i < components.Length; i++)
                {
                    if (field.WholeNumbers && !int.TryParse(components[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                    {
                        issues.Add(new ValidationIssue(fieldKey,
                            $"'{components[i]}' is not a whole number. The game drops everything after the leading digits.", DiagnosticCodes.InvalidInteger, true));
                        break;
                    }

                    if (!float.TryParse(components[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float component) ||
                        float.IsNaN(component) || float.IsInfinity(component))
                    {
                        issues.Add(new ValidationIssue(fieldKey,
                            $"'{components[i]}' is not a valid finite number.", DiagnosticCodes.InvalidNumber, true));
                        break;
                    }

                    if (field.Min.HasValue && component < field.Min.Value)
                    {
                        issues.Add(new ValidationIssue(fieldKey,
                            $"Vector component {i + 1} ({component}) is below minimum {field.Min.Value}.", DiagnosticCodes.RangeBelowMinimum, true));
                    }

                    if (field.Max.HasValue && component > field.Max.Value)
                    {
                        issues.Add(new ValidationIssue(fieldKey,
                            $"Vector component {i + 1} ({component}) is above maximum {field.Max.Value}.", DiagnosticCodes.RangeAboveMaximum, true));
                    }
                }

                break;
            }

            case "range" or "vectorRange" or "colorRange":
                if (NumberRangeIssue(fieldKey, trimmed, field) is { } rangeIssue) issues.Add(rangeIssue);
                break;

            // The game reads the rest of the line as one name.
            case "list" when trimmed.StartsWith('['):
                issues.Add(new ValidationIssue(fieldKey,
                    "The game reads this line as one name. Put '[' and ']' on lines of their own.", DiagnosticCodes.ListBracketOnSameLine, true));
                break;

            // A fixed-count list of numbers in a text field (AUD-10). The game accepts
            // other shapes, so every problem here is a warning and nothing is rewritten.
            case "string" when field.NumberListCount != null:
                if (NumberListIssue(fieldKey, trimmed, field) is { } listIssue) issues.Add(listIssue);
                break;

            // Free text with a list of known names. The list may be incomplete, so only warn.
            case "string" when field.EnumRef != null && WeaponNames.Accepts(field, trimmed, enums.Game):
                if (WeaponNames.UnusualClass(fieldKey, trimmed) is { } unusual) issues.Add(unusual);
                break;

            case "string" when field.EnumRef != null && !field.AllowOtherValues:
                if (enums.GetEnum(field.EnumRef) is { } known && !known.Contains(trimmed) && !field.IsStandalone(trimmed))
                {
                    issues.Add(new ValidationIssue(fieldKey, field.RefKind == WeaponNames.RefKind
                        ? $"'{trimmed}' does not work here. Use a Weapon Class such as weapon_blaster."
                        : $"'{trimmed}' is not a known {field.EnumRef} value.", DiagnosticCodes.UnknownEnumValue, false));
                }

                break;

            case "enum":
            {
                var data = enums.GetEnum(field.EnumRef);
                if (field.StoreEnumIndex)
                {
                    if (!int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index))
                    {
                        issues.Add(new ValidationIssue(fieldKey,
                            $"'{trimmed}' is not a valid {field.EnumRef} index (expected an integer).", DiagnosticCodes.EnumIndexInvalid, true));
                    }
                    else if (data != null && (index < 0 || index >= data.Values.Count))
                    {
                        issues.Add(new ValidationIssue(fieldKey,
                            $"Index {index} is outside the {data.Values.Count} values of {field.EnumRef}.", DiagnosticCodes.EnumIndexOutOfRange, true));
                    }

                    break;
                }

                if (data != null && !WeaponNames.Accepts(field, trimmed, enums.Game) &&
                    data.Values.All(v => !v.Value.Equals(trimmed, StringComparison.OrdinalIgnoreCase)))
                {
                    issues.Add(new ValidationIssue(fieldKey,
                        $"'{trimmed}' is not an allowed {field.EnumRef} value.", DiagnosticCodes.EnumValueNotAllowed, true));
                }

                break;
            }

            case "enumFlags":
            {
                // The class parsers read a lone 0 as "no flags". Repeated keys use other parsers.
                if (trimmed == "0" && !field.Repeated)
                {
                    break;
                }

                var data = enums.GetEnum(field.EnumRef);
                if (data == null)
                {
                    break;
                }

                string[] flags = field.SplitFlags(trimmed);
                if (field.MaxTokens is int limit && flags.Length > limit)
                {
                    issues.Add(new ValidationIssue(fieldKey, $"The game reads only the first {limit} flags of a line.", DiagnosticCodes.FlagCountLimit, false));
                }

                foreach (string token in flags)
                {
                    if (data.Contains(token)) continue;
                    if (WeaponNames.Accepts(field, token, enums.Game))
                    {
                        if (WeaponNames.UnusualClass(fieldKey, token) is { } unusualToken) issues.Add(unusualToken);
                    }
                    else if (data.Values.All(v => !v.Value.Equals(token, StringComparison.OrdinalIgnoreCase)))
                    {
                        issues.Add(new ValidationIssue(fieldKey,
                            $"'{token}' is not an allowed {field.EnumRef} value.", DiagnosticCodes.EnumValueNotAllowed, true));
                    }
                }

                break;
            }

            case "enumLevels":
            {
                var data = enums.GetEnum(field.EnumRef);
                if (data == null)
                {
                    break;
                }

                foreach (string token in trimmed.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    int comma = token.IndexOf(',');
                    string id = (comma > 0 ? token[..comma] : token).Trim();
                    string levelPart = comma > 0 ? token[(comma + 1)..].Trim() : string.Empty;

                    int? parsedLevel = null;
                    if (levelPart.Length > 0)
                    {
                        if (!int.TryParse(levelPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int level))
                        {
                            issues.Add(new ValidationIssue(fieldKey,
                                $"'{id}' level '{levelPart}' is not a valid integer.", DiagnosticCodes.InvalidInteger, true));
                            continue;
                        }

                        int minLevel = field.MinLevel ?? 1;
                        if (level < minLevel)
                        {
                            issues.Add(new ValidationIssue(fieldKey,
                                $"'{id}' level {level} must be at least {minLevel}.", DiagnosticCodes.LevelBelowMinimum, true));
                            continue;
                        }

                        parsedLevel = level;
                    }

                    if (field.IsStandalone(id))
                    {
                        if (!trimmed.Equals(id, StringComparison.OrdinalIgnoreCase))
                            issues.Add(new ValidationIssue(fieldKey, $"'{id}' must appear alone without a level.", DiagnosticCodes.StandaloneMustAppearAlone, true));
                        continue;
                    }

                    var enumValue = data.Values.FirstOrDefault(v => v.Value.Equals(id, StringComparison.OrdinalIgnoreCase));
                    if (enumValue == null)
                    {
                        issues.Add(new ValidationIssue(fieldKey,
                            $"'{id}' is not an allowed {field.EnumRef} value.", DiagnosticCodes.EnumValueNotAllowed, true));
                        continue;
                    }

                    int maxLevel = field.MaxLevel ?? enumValue.MaxRank ?? int.MaxValue;
                    if (parsedLevel.HasValue && parsedLevel.Value > maxLevel)
                    {
                        issues.Add(new ValidationIssue(fieldKey,
                            $"'{id}' level {parsedLevel.Value} exceeds maximum {maxLevel}.", DiagnosticCodes.LevelExceedsMaximum, true));
                    }
                }

                break;
            }

            case "bool":
                if (!IsBoolToken(trimmed))
                {
                    issues.Add(new ValidationIssue(fieldKey,
                        $"'{trimmed}' is not a valid boolean (0/1).", DiagnosticCodes.InvalidBoolean, true));
                }

                break;

            case "forceInfo":
                foreach (var forceIssue in ForceInfo.Validate(trimmed))
                {
                    issues.Add(new ValidationIssue(fieldKey, forceIssue.Message, forceIssue.Code, forceIssue.IsError));
                }

                break;
        }
    }

    /// <summary>The game parses qboolean fields numerically (atof != 0), so any
    /// finite numeric token is a valid boolean in addition to true/false. Leading
    /// punctuation (for example a stray backtick in shipped files) is tolerated.</summary>
    private static bool IsBoolToken(string value)
    {
        if (value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("false", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) &&
            !double.IsNaN(number) && !double.IsInfinity(number))
        {
            return true;
        }

        return BoolNumericPattern.IsMatch(value);
    }

    private static readonly Regex BoolNumericPattern = new(
        @"^[^A-Za-z0-9]*[+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?$",
        RegexOptions.Compiled);

    private static IEnumerable<ValidationIssue> RangeCheck(string fieldKey, string value, FieldTemplate field)
    {
        if (!double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
        {
            yield break;
        }

        if (field.Min.HasValue && number < field.Min.Value)
        {
            yield return new ValidationIssue(fieldKey, $"Value {number} is below minimum {field.Min.Value}.", DiagnosticCodes.RangeBelowMinimum, true);
        }

        if (field.Max.HasValue && number > field.Max.Value)
        {
            yield return new ValidationIssue(fieldKey, $"Value {number} is above maximum {field.Max.Value}.", DiagnosticCodes.RangeAboveMaximum, true);
        }
    }

    /// <summary>Advisory bounds described in text but not enforced by the game (AUD-10):
    /// outside <see cref="FieldTemplate.WarningMin"/>/<see cref="FieldTemplate.WarningMax"/>
    /// is a warning, never an error, and the value is kept as written.</summary>
    private static IEnumerable<ValidationIssue> WarningRangeCheck(string fieldKey, string value, FieldTemplate field)
    {
        if (field.WarningMin == null && field.WarningMax == null)
        {
            yield break;
        }

        if (!double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
        {
            yield break;
        }

        if (field.WarningMin is { } lo && number < lo)
        {
            yield return new ValidationIssue(fieldKey,
                $"Value {number} is below the usual minimum {lo}. The game accepts it.", DiagnosticCodes.WarningRangeBelowMinimum, false);
        }

        if (field.WarningMax is { } hi && number > hi)
        {
            yield return new ValidationIssue(fieldKey,
                $"Value {number} is above the usual maximum {hi}. The game accepts it.", DiagnosticCodes.WarningRangeAboveMaximum, false);
        }
    }

    /// <summary>Blade colours (AUD-10): a token with a decimal point is a hue, which the
    /// game keeps from 0 to 1. Whole numbers name fixed colours and never warn here, so
    /// `1` and `1.0` stay different values.</summary>
    internal static ValidationIssue? BladeColorIssue(string fieldKey, string value, FieldTemplate field, double number)
    {
        if (!field.BladeColor || !value.Contains('.') || (number >= 0 && number <= 1))
        {
            return null;
        }

        return new ValidationIssue(fieldKey,
            $"'{value}' has a decimal point, so the game reads it as a hue, and hues run from 0 to 1. " +
            "A whole number such as 1 or 2 selects a fixed blade color instead.", DiagnosticCodes.BladeColorHueOutOfRange, false);
    }

    /// <summary>Fixed-count number lists in text fields (AUD-10). A wrong count or a
    /// non-number component warns; omitted components warn only when the template does
    /// not allow them. Extra spaces around the separator are fine.</summary>
    internal static ValidationIssue? NumberListIssue(string fieldKey, string value, FieldTemplate field)
    {
        if (field.NumberListCount is not { } count)
        {
            return null;
        }

        string separator = field.NumberListSeparator ?? ",";
        string[] parts = separator == " "
            ? value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            : value.Split(separator);
        string shown = separator == " " ? "space" : $"'{separator}'";
        if (parts.Length != count)
        {
            return new ValidationIssue(fieldKey,
                $"Expected {count} {shown}-separated numbers, but found {parts.Length}.", DiagnosticCodes.NumberListWrongCount, false);
        }

        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i].Trim();
            if (part.Length == 0)
            {
                if (field.NumberListAllowOmitted)
                {
                    continue;
                }

                return new ValidationIssue(fieldKey, $"Number {i + 1} is missing.", DiagnosticCodes.NumberListMissingNumber, false);
            }

            if (field.WholeNumbers &&
                !long.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            {
                return new ValidationIssue(fieldKey, $"'{part}' is not a whole number.", DiagnosticCodes.NumberListInvalidNumber, false);
            }

            if (!field.WholeNumbers &&
                (!float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ||
                 !float.IsFinite(number)))
            {
                return new ValidationIssue(fieldKey, $"'{part}' is not a number.", DiagnosticCodes.NumberListInvalidNumber, false);
            }
        }

        return null;
    }

    /// <summary>Finds the template field for a document key (named fields first,
    /// then dynamic patterns). Null when the key is not part of the template.</summary>
    public static FieldTemplate? FindField(FormatTemplate template, string key)
    {
        return template.Fields.FirstOrDefault(f => f.IsScalar &&
                        f.Matches(key))
               ?? FindDynamic(template, key);
    }

    // The validator uses the same whole-field copy as the form, comparison and
    // MCP tools (AUD-02), instead of the prototype with its own key and label.
    private static FieldTemplate? FindDynamic(FormatTemplate template, string key) =>
        TemplateService.FindDynamicFieldFor(template, key);
}
