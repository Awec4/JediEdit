using System.Text.Json;
using System.Text.Json.Serialization;
using JediEdit.Services;

namespace JediEdit.Tests.EnumVendoring;

/// <summary>
/// Generates Templates/formats/mbch.json from the vendored mbii-foundry
/// schemas/mbch_schema.json (plan §M2 "comprehensive field list"). Field types
/// come from rules plus explicit overrides; WeaponInfo/ForceInfo definitions
/// become blockList templates. Run the vendor step (JEDITEDIT_REGEN_MBCH=1) to
/// regenerate the committed file.
/// </summary>
public static class MbchTemplateGenerator
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private const string SourceNote =
        "Generated from vendored mbii-foundry schemas/mbch_schema.json v2.0.0 and code-checked against " +
        "Movie Battles III source/game/bg_saga.c (BG_SiegeParseClassFile, ParseWeaponOverrides, " +
        "ParseForceOverrides, BG_SiegeParseTeamFile). Regenerate with JEDITEDIT_REGEN_MBCH=1 " +
        "(tests/EnumVendoring/MbchTemplateGenerator.cs).";

    /// <summary>Multi-value (pipe-separated) fields: field name → (template type, enumRef, maxLevel).</summary>
    private static readonly Dictionary<string, (string Type, string EnumRef, int? MaxLevel)> MultiValueFields =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["weapons"] = ("enumFlags", "weapons", null),
            ["holdables"] = ("enumFlags", "holdables", null),
            ["powerups"] = ("enumFlags", "powerups", null),
            ["classflags"] = ("enumFlags", "class_flags", null),
            ["saberstyle"] = ("enumFlags", "saber_styles", null),
            ["forcepowers"] = ("enumLevels", "force_powers", 3),
            ["attributes"] = ("enumLevels", "attributes", 5)
        };

    /// <summary>Inline enum token (first value) → vendored enum id.</summary>
    private static readonly Dictionary<string, string> InlineEnumRefs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MB_CLASS_SOLDIER"] = "classes",
        ["SS_NONE"] = "saber_styles",
        ["WP_STUN_BATON"] = "weapons",
        ["CFL_STRONGAGAINSTPHYSICAL"] = "class_flags",
        ["FP_HEAL"] = "force_powers",
        ["HI_NONE"] = "holdables",
        ["PW_NONE"] = "powerups",
        ["MB_ATT_NOATTRIBUTE"] = "attributes"
    };

    /// <summary>Explicit type overrides applied before rules and conventions.</summary>
    private static readonly Dictionary<string, string> TypeOverrides = new(StringComparer.OrdinalIgnoreCase)
    {
        ["description"] = "multilineString",
        ["rankModelScale"] = "string",
        ["customSpecIcon_1"] = "shaderRef",
        ["customSpecIcon_2"] = "shaderRef",
        ["customSpecIcon_3"] = "shaderRef",
        ["customveh"] = "fileRef",
        ["spawnerNPC"] = "fileRef",
        ["roundNPC"] = "fileRef",
        ["special1HUD"] = "shaderRef",
        ["special2HUD"] = "shaderRef",
        ["uiglobal"] = "shaderRef",
        ["uioverlay"] = "shaderRef",
        ["uioverlay_l"] = "shaderRef",
        ["uioverlay_c"] = "shaderRef",
        ["uioverlay_r"] = "shaderRef"
    };

    /// <summary>Human labels for fields the generic camel-case splitter mangles.</summary>
    private static readonly Dictionary<string, string> LabelOverrides = new(StringComparer.OrdinalIgnoreCase)
    {
        ["name"] = "Name",
        ["MBClass"] = "MB Class",
        ["forcepowers"] = "Force Powers",
        ["classflags"] = "Class Flags",
        ["saberstyle"] = "Saber Styles",
        ["maxhealth"] = "Max Health",
        ["starthealth"] = "Start Health",
        ["maxarmor"] = "Max Armor",
        ["startarmor"] = "Start Armor",
        ["forcepool"] = "Force Pool",
        ["forceregen"] = "Force Regen",
        ["modelscale"] = "Model Scale",
        ["uishader"] = "UI Shader",
        ["customred"] = "Custom Red",
        ["customgreen"] = "Custom Green",
        ["customblue"] = "Custom Blue",
        ["userRGB"] = "User RGB",
        ["meleeknockback"] = "Melee Knockback",
        ["disableGunBash"] = "Disable Gun Bash",
        ["c_att_skill_0"] = "Custom Skill Slot 0"
    };

    // Tab layout per plan §M2, extended with Saber/Custom Build/Animations tabs
    // for field masses the plan's 8 tabs don't cover.
    private static readonly (string Title, Func<string, bool> Matches)[] SectionRules =
    [
        ("Identity", f => f is "name" or "MBClass"),
        ("Model / Appearance", f =>
            f.StartsWith("model", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("skin", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("customred", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("customgreen", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("customblue", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("userRGB", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("uishader", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("uioverlay", StringComparison.OrdinalIgnoreCase) ||
            f is "uiglobal" or "soundset" or "headSwapModel" or "headSwapSkin"
                or "humanoidSkeleton" or "customveh" or "modelscale"),
        ("Saber", f =>
            f.StartsWith("saber", StringComparison.OrdinalIgnoreCase) || f == "SS_FastPerks"),
        ("Weapons", f => f is "weapons" or "holdables" or "powerups" || f.StartsWith("WP_", StringComparison.OrdinalIgnoreCase)),
        ("Force Powers", f => f is "forcepowers" or "forcepool" or "forceregen"),
        ("Attributes", f => f is "attributes" or "resource"
                            || f.StartsWith("AB_", StringComparison.OrdinalIgnoreCase)),
        ("Class Flags", f => f is "classflags"),
        ("Stats & Balance", f =>
            f.StartsWith("max", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("start", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("speed", StringComparison.OrdinalIgnoreCase) ||
            f.EndsWith("multiplier", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("damage", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("rateOfFire", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("knockback", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("melee", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("rank", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("healthRegen", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("armourRegen", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("resourceRegen", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("blockRegen", StringComparison.OrdinalIgnoreCase) ||
            f is "skillTimerMod" or "hackRate" or "classNumberLimit" or "respawnWait"
                or "respawnCustomTime" or "extralives" or "spawnerNPC" or "roundNPC"),
        ("Custom Build", f =>
            f is "isCustomBuild" or "mbPoints" or "hasCustomSpec" or "isOnlyOneSpec" or "defaultSpec" ||
            f.StartsWith("customSpec", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("c_att_", StringComparison.OrdinalIgnoreCase)),
        ("Animations & Sounds", f =>
            f.EndsWith("Anim", StringComparison.OrdinalIgnoreCase) ||
            f.EndsWith("AnimReleaseFrame", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("run", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("walk", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("crouch", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("jump", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("land", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("pain", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("getup", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("gunbash", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("block", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("kick", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("punch", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("altFire", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("throw", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("jetpack", StringComparison.OrdinalIgnoreCase) ||
            f.EndsWith("SoundOverride", StringComparison.OrdinalIgnoreCase)),
        ("Specials", f =>
            f.StartsWith("special", StringComparison.OrdinalIgnoreCase) ||
            f.StartsWith("meleeSpecial", StringComparison.OrdinalIgnoreCase)),
        ("Description", f => f is "description")
    ];

    /// <summary>
    /// Real-world .mbch files extend variant families far beyond the schema's
    /// _1.._3 (up to _20 in the corpus). Expand each family so the form can
    /// edit every variant slot that shipped files use.
    /// </summary>
    private static readonly (string Base, string Type, string? RefKind, int MaxIndex)[] VariantFamilies =
    [
        ("model", "modelRef", "model", 20),
        ("skin", "skinRef", "skin", 20),
        ("uishader", "shaderRef", "shader", 20),
        ("customred", "float", null, 20),
        ("customgreen", "float", null, 20),
        ("customblue", "float", null, 20),
        ("userRGB", "int", null, 20),
        ("saber1", "fileRef", "saber", 20),
        ("saber2", "fileRef", "saber", 20),
        ("sabercolor", "float", null, 20),
        ("saber2color", "float", null, 20),
        ("saberstyle", "enumFlags", "saber_styles", 20)
    ];

    // Public MB2 FA additions since the reference checkout (R22.0 through R22.7).
    private static readonly (string Field, string Type)[] ExtraClassInfoFields =
    [
        ("spinEnabled", "bool"), ("bargeAnim", "string"), ("petCamShader", "shaderRef"),
        ("petCamTint", "string"), ("AB_GHookFlags", "string"), ("AB_FRepulseFlags", "string"),
        ("WP_MIRVFlags", "string"), ("WP_RockNadeFlags", "string"), ("WP_WelderFlags", "string"),
        ("WP_DLT19Flags", "string"), ("WP_FA3Flags", "string"), ("WP_CyclerFlags", "string"),
        ("WP_EqualizerFlags", "string"), ("WP_ImpactNadeFlags", "string"), ("WP_SmokeNadeFlags", "string"),
        ("WP_FlashNadeFlags", "string"), ("WP_GasNadeFlags", "string"), ("WP_BactaBombFlags", "string"),
        ("SS_FastPerks", "string"), ("c_att_exclusive", "string")
    ];

    /// <summary>
    /// Extra fields inside WeaponInfo blocks that the Movie Battles III
    /// parser does not read. Kept empty so the template only advertises fields
    /// consumed by ParseWeaponOverrides.
    /// </summary>
    private static readonly (string Field, string Type)[] ExtraWeaponInfoFields = [];

    /// <summary>
    /// Extra fields inside ForceInfo blocks that the Movie Battles III parser
    /// does not read. Kept empty so the template only advertises fields
    /// consumed by ParseForceOverrides.
    /// </summary>
    private static readonly (string Field, string Type)[] ExtraForceInfoFields = [];

    /// <summary>String-typed fields that real .mbch files quote (display names
    /// and paths); the schema does not carry quote metadata, so the quote
    /// contract is recorded here for newly added values/fields.</summary>
    private static readonly HashSet<string> QuotedStringFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "name", "WeaponName", "ForcePowerName", "HandShader",
        "c_att_names_0", "c_att_names_1", "c_att_names_2",
        "c_att_descs_0", "c_att_descs_1",
        "DisruptorBeam1", "DisruptorBeam2",
        "jetpackJetAngles", "jetpackJetOffset", "jetpackJetTag",
        "jetpackJet2Angles", "jetpackJet2Offset", "jetpackJet2Tag"
    };

    private static bool ShouldQuote(string fieldName, string type) =>
        type is "multilineString" or "modelRef" or "skinRef" or "shaderRef"
            or "soundRef" or "effectRef" or "fileRef"
        || QuotedStringFields.Contains(fieldName)
        || System.Text.RegularExpressions.Regex.IsMatch(
            fieldName,
            @"^(c_att_names_|c_att_descs_|customSpecName_|customSpecDesc_)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    public static void Generate(string vendorDir, string outputPath)
    {
        string schemaPath = Path.Combine(vendorDir, "schemas", "mbch_schema.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(schemaPath));
        var definitions = doc.RootElement.GetProperty("definitions");

        var fields = new List<FieldTemplate>();
        foreach (var property in definitions.GetProperty("ClassInfo").GetProperty("properties").EnumerateObject())
        {
            if (property.Name.StartsWith("_section_"))
            {
                continue;
            }

            fields.Add(TransformField(property.Name, property.Value));
        }

        // Variant expansion beyond the schema's _1.._3.
        foreach (var (baseName, type, refKind, maxIndex) in VariantFamilies)
        {
            for (int i = 1; i <= maxIndex; i++)
            {
                string variantName = $"{baseName}_{i}";
                if (fields.Any(f => f.Field.Equals(variantName, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                fields.Add(new FieldTemplate
                {
                    Field = variantName,
                    Label = $"{PrettifyFieldLabel(baseName)} {i}",
                    Type = type,
                    RefKind = refKind,
                    EnumRef = baseName == "saberstyle" ? "saber_styles" : null,
                    Multi = type is "enumFlags",
                    Quoted = ShouldQuote(variantName, type)
                });
            }
        }

        // Custom-build skill slots: bg_saga.c loops NUM_FA_SKILLS (45) slots
        // (0..44) under GCJ_FA_TRI_TREES.
        foreach (string baseName in new[] { "c_att_skill", "c_att_names", "c_att_ranks", "c_att_descs" })
        {
            var existing = fields.FirstOrDefault(f => f.Field.Equals($"{baseName}_0", StringComparison.OrdinalIgnoreCase));
            if (existing == null)
            {
                continue;
            }

            for (int i = 0; i <= 44; i++)
            {
                string name = $"{baseName}_{i}";
                if (fields.Any(f => f.Field.Equals(name, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                fields.Add(new FieldTemplate
                {
                    Field = name,
                    Label = PrettifyFieldLabel(name),
                    Type = existing.Type,
                    Quoted = existing.Quoted
                });
            }
        }

        // Schema-adjacent extra fields observed in the corpus.
        foreach (var (fieldName, type) in ExtraClassInfoFields)
        {
            if (fields.All(f => !f.Field.Equals(fieldName, StringComparison.OrdinalIgnoreCase)))
            {
                fields.Add(new FieldTemplate
                {
                    Field = fieldName,
                    Label = PrettifyFieldLabel(fieldName),
                    Type = type,
                    Quoted = ShouldQuote(fieldName, type)
                });
            }
        }

        for (int i = 0; i < 45; i++)
        {
            fields.Add(new FieldTemplate
            {
                Field = $"c_att_{i}",
                Label = $"Combined skill {i}",
                Type = "string",
                Quoted = true,
                Description = "R22.7 point buy slot: attribute|name|costs|description. Use -1 for a pre-purchased level."
            });
        }

        ApplyVisibilityRules(fields);

        // The trailing description block lives outside ClassInfo in real files;
        // the schema omits it. Add it so the Description tab exists.
        if (fields.All(f => !f.Field.Equals("description", StringComparison.OrdinalIgnoreCase)))
        {
            fields.Add(new FieldTemplate
            {
                Field = "description",
                Label = "Description",
                Type = "multilineString",
                Quoted = true,
                Description = "Trailing multiline description block (displayed on the class selection screen)."
            });
        }

        var sections = new List<TemplateSection>();
        var assigned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (title, matches) in SectionRules)
        {
            var sectionFields = fields
                .Where(f => matches(f.Field) && assigned.Add(f.Field))
                .Select(f => f.Field)
                .ToList();
            if (sectionFields.Count > 0)
            {
                sections.Add(new TemplateSection { Title = title, Fields = sectionFields });
            }
        }

        var leftovers = fields
            .Where(f => !assigned.Contains(f.Field))
            .Select(f => f.Field)
            .ToList();
        if (leftovers.Count > 0)
        {
            sections.Add(new TemplateSection { Title = "Other", Fields = leftovers });
        }

        // WeaponInfo0..N / ForceInfo0..N blocks in files bind by name prefix.
        var blockLists = new List<FieldTemplate>();
        foreach (var (blockName, extras) in new[]
                 {
                     ("WeaponInfo", ExtraWeaponInfoFields),
                     ("ForceInfo", ExtraForceInfoFields)
                 })
        {
            var blockFields = new List<FieldTemplate>();
            foreach (var property in definitions.GetProperty(blockName).GetProperty("properties").EnumerateObject())
            {
                if (property.Name.StartsWith("_section_"))
                {
                    continue;
                }

                blockFields.Add(TransformField(property.Name, property.Value));
            }

            foreach (var (fieldName, type) in extras)
            {
                if (blockFields.All(f => !f.Field.Equals(fieldName, StringComparison.OrdinalIgnoreCase)))
                {
                    blockFields.Add(new FieldTemplate
                    {
                        Field = fieldName,
                        Label = PrettifyFieldLabel(fieldName),
                        Type = type,
                        Quoted = ShouldQuote(fieldName, type)
                    });
                }
            }

            blockLists.Add(new FieldTemplate
            {
                Field = blockName,
                Label = blockName,
                Type = "blockList",
                BlockName = blockName,
                Fields = blockFields
            });
        }

        var template = new FormatTemplate
        {
            Format = "mbch",
            Source = SourceNote + " Includes MB2 FA release notes through R22.7.00.",
            Games = ["mb2"],
            Extensions = [".mbch"],
            EntryType = "file",
            EntryNameField = "name",
            Header = new TemplateHeaderRef { Block = "ClassInfo" },
            Fields = fields.Concat(blockLists).ToList(),
            Grid = new TemplateGrid
            {
                Columns =
                [
                    new GridColumnTemplate { Field = "name", Header = "Name", Format = "plain" },
                    new GridColumnTemplate { Field = "MBClass", Header = "Class", Format = "enum" },
                    new GridColumnTemplate { Field = "model", Header = "Model", Format = "plain" },
                    new GridColumnTemplate { Field = "skin", Header = "Skin", Format = "plain" },
                    new GridColumnTemplate { Field = "maxhealth", Header = "HP", Format = "number" },
                    new GridColumnTemplate { Field = "maxarmor", Header = "Armor", Format = "number" },
                    new GridColumnTemplate { Field = "forcepool", Header = "Force Pool", Format = "number" },
                    new GridColumnTemplate { Field = "weapons", Header = "Weapons", Format = "count" },
                    new GridColumnTemplate { Field = "powerEstimate", Header = "Power", Format = "computed" }
                ]
            },
            Sections = sections,
            DynamicFields =
            [
                new DynamicFieldTemplate
                {
                    Pattern = @"^WP_[A-Za-z0-9_]+Flags$",
                    Field = new FieldTemplate
                    {
                        Field = "WP_*Flags",
                        Label = "Custom weapon flags",
                        Type = "string",
                        Description = "Per-weapon custom flag list (weapon_flags.go: key = WP_<name>Flags)."
                    }
                },
                new DynamicFieldTemplate
                {
                    Pattern = @"^AB_[A-Za-z0-9_]+Flags$",
                    Field = new FieldTemplate
                    {
                        Field = "AB_*Flags",
                        Label = "Ability flags",
                        Type = "string"
                    }
                }
            ],
            Computed =
            [
                new ComputedFieldTemplate
                {
                    Field = "powerEstimate",
                    Kind = "mbchPower",
                    Label = "Power estimate"
                }
            ]
        };

        File.WriteAllText(outputPath, JsonSerializer.Serialize(template, WriteOptions));
    }

    internal static FieldTemplate TransformField(string name, JsonElement property)
    {
        string? description = property.TryGetProperty("description", out var descEl) ? descEl.GetString() : null;
        double? min = property.TryGetProperty("minimum", out var minEl) && minEl.ValueKind == JsonValueKind.Number
            ? minEl.GetDouble()
            : null;
        double? max = property.TryGetProperty("maximum", out var maxEl) && maxEl.ValueKind == JsonValueKind.Number
            ? maxEl.GetDouble()
            : null;

        string type;
        string? enumRef = null;
        string? refKind = null;
        bool multi = false;
        int? maxLevel = null;

        if (System.Text.RegularExpressions.Regex.IsMatch(name, @"^saberstyle(_\d+)?$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        {
            type = "enumFlags";
            enumRef = "saber_styles";
            multi = true;
        }
        else if (System.Text.RegularExpressions.Regex.IsMatch(name, @"^saber[12](_\d+)?$",
                     System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        {
            type = "fileRef";
            refKind = "saber";
        }
        else if (System.Text.RegularExpressions.Regex.IsMatch(name, @"^saber2?color(_\d+)?$",
                     System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        {
            type = "float";
        }
        else if (name is "WeaponToReplace" or "ForceToReplace")
        {
            type = "enum";
            enumRef = name == "WeaponToReplace" ? "weapons" : "force_powers";
        }
        else if (MultiValueFields.TryGetValue(name, out var multiField))
        {
            type = multiField.Type;
            enumRef = multiField.EnumRef;
            maxLevel = multiField.MaxLevel;
            multi = true;
        }
        else if (TypeOverrides.TryGetValue(name, out var overridden))
        {
            type = overridden;
        }
        else if (property.ValueKind == JsonValueKind.Object && property.TryGetProperty("enum", out var enumArray))
        {
            var tokens = enumArray.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToList();
            if (tokens.Count > 0 && InlineEnumRefs.TryGetValue(tokens[0], out var inlineRef))
            {
                type = "enum";
                enumRef = inlineRef;
            }
            else
            {
                type = "string";
            }
        }
        else
        {
            type = ClassifySchemaType(name, property);
        }

        return new FieldTemplate
        {
            Field = name,
            Label = LabelOverrides.TryGetValue(name, out var label) ? label : PrettifyFieldLabel(name),
            Type = type,
            EnumRef = enumRef,
            StandaloneValues = name.Equals("forcepowers", StringComparison.OrdinalIgnoreCase)
                ? [new EnumValue("FP_ALL", "All Force Powers", "Grants all Force powers at level 3.")]
                : null,
            RefKind = refKind,
            MaxLevel = maxLevel,
            Multi = multi,
            Quoted = ShouldQuote(name, type),
            Description = description,
            Min = min,
            Max = max
        };
    }

    private static string ClassifySchemaType(string name, JsonElement property)
    {
        if (property.ValueKind != JsonValueKind.Object || !property.TryGetProperty("type", out var typeEl))
        {
            return "string";
        }

        string schemaType = typeEl.GetString() ?? "string";
        if (schemaType == "integer")
        {
            return "int";
        }

        if (schemaType == "number")
        {
            return "float";
        }

        if (schemaType == "boolean")
        {
            return "bool";
        }

        if (schemaType != "string")
        {
            return "string";
        }

        // Reference-typed strings by naming convention.
        string lower = name.ToLowerInvariant();
        if (lower.Contains("sound"))
        {
            return "soundRef";
        }

        if (lower.Contains("model"))
        {
            return "modelRef";
        }

        if (lower.Contains("skin"))
        {
            return "skinRef";
        }

        if (lower.EndsWith("effect", StringComparison.OrdinalIgnoreCase))
        {
            return "effectRef";
        }

        if (lower.Contains("uishader") || lower.Contains("uioverlay") ||
            lower.Equals("icon", StringComparison.Ordinal))
        {
            return "shaderRef";
        }

        return "string";
    }

    internal static string PrettifyFieldLabel(string name)
    {
        var parts = System.Text.RegularExpressions.Regex
            .Split(name.Replace("_", " "), @"(?<!^)(?=[A-Z])")
            .Select(w => w.Trim())
            .Where(w => w.Length > 0)
            .ToArray();

        if (parts.Length == 0)
        {
            return name;
        }

        var words = string.Join(" ", parts).Split(' ');
        return string.Join(" ", words.Select(w =>
            w.Length <= 3 && w.All(char.IsUpper) || w.Length > 0 && w.All(char.IsDigit)
                ? w
                : w.Length > 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w));
    }

    /// <summary>
    /// Visibility rules (M10): variant slots (model_2, skin_3, …) show only when
    /// the previous slot of their family is populated, and the custom-build spec
    /// fields stay hidden unless the build system that owns them is enabled.
    /// Applied in the generator so regeneration is idempotent.
    /// </summary>
    internal static void ApplyVisibilityRules(List<FieldTemplate> fields)
    {
        // Variant families: slot N is visible only when slot N-1 is populated.
        foreach (var field in fields)
        {
            var match = System.Text.RegularExpressions.Regex.Match(
                field.Field, @"^(?<family>.+)_(?<slot>\d+)$");
            if (match.Success &&
                VariantFamilies.Any(v => v.Base.Equals(match.Groups["family"].Value, StringComparison.OrdinalIgnoreCase)))
            {
                field.VariantGroup = match.Groups["family"].Value;
            }
        }

        // Custom-build system: spec-tab contents are gated by hasCustomSpec,
        // everything else custom-build related by isCustomBuild.
        foreach (var field in fields)
        {
            string name = field.Field;
            if (field.VisibleWhen != null)
            {
                continue;
            }

            if (name.StartsWith("customSpec", StringComparison.OrdinalIgnoreCase) ||
                name is "isOnlyOneSpec" or "defaultSpec")
            {
                field.VisibleWhen = new FieldVisibilityCondition { Field = "hasCustomSpec", Equal = "1" };
            }
            else if (name is "mbPoints" ||
                     name.StartsWith("c_att_", StringComparison.OrdinalIgnoreCase))
            {
                field.VisibleWhen = new FieldVisibilityCondition { Field = "isCustomBuild", Equal = "1" };
            }
        }
    }
}
