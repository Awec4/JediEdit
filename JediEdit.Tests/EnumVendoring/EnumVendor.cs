using System.Text.Json;
using System.Text.Json.Serialization;
using JediEdit.Services;

namespace JediEdit.Tests.EnumVendoring;

/// <summary>
/// Transforms vendored mbii-foundry enum metadata (schemas/enums/*.json + data/*.json)
/// into JediEdit's unified Templates/enums/*.json shape, with source attribution
/// per plan §3.3. Run via the accompanying test; regenerate when the vendored
/// source metadata changes.
/// </summary>
public static class EnumVendor
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public sealed record VendorSource(
        string EnumId,
        string SchemaFile,
        string? DataFile,
        string RootKey,
        string SourceNote);

    public static readonly VendorSource[] Sources =
    [
        new("attributes", "attributes.json", "attributes.json", "attributes",
            "mbii-foundry schemas/enums/attributes.json (bg_public.h MB_ATT_*) + data/attributes.json"),
        new("weapons", "weapons.json", "weapons.json", "weapons",
            "mbii-foundry schemas/enums/weapons.json (bg_weapons.h WP_*) + data/weapons.json"),
        new("classes", "classes.json", "classes.json", "classes",
            "mbii-foundry schemas/enums/classes.json (bg_public.h MB_CLASS_*) + data/classes.json"),
        new("class_flags", "class_flags.json", "class_flags.json", "class_flags",
            "mbii-foundry schemas/enums/class_flags.json (bg_public.h CFL_*) + data/class_flags.json"),
        new("saber_styles", "saber_styles.json", "saber_styles.json", "saber_styles",
            "mbii-foundry schemas/enums/saber_styles.json (bg_saber.h SS_*) + data/saber_styles.json"),
        new("force_powers", "force_powers.json", null, "force_powers",
            "mbii-foundry schemas/enums/force_powers.json and OpenJK / SWGL FPTable"),
        new("holdables", "holdables.json", null, "holdables",
            "mbii-foundry schemas/enums/holdables.json (bg_public.h HI_*); extended_abilities (EAS_*) excluded"),
        new("powerups", "powerups.json", null, "powerups",
            "mbii-foundry schemas/enums/powerups.json (bg_public.h PW_*)")
    ];

    public static void VendorAll(string vendorDir, string outputDir)
    {
        Directory.CreateDirectory(outputDir);

        foreach (var source in Sources)
        {
            string schemaPath = Path.Combine(vendorDir, "schemas", "enums", source.SchemaFile);
            var values = ParseSchemaFile(schemaPath, source.RootKey);

            values.RemoveAll(v => NonAuthorable.Contains(v.Value));
            if (ReleaseTokens.TryGetValue(source.EnumId, out var tokens))
            {
                foreach (string token in tokens)
                {
                    if (values.All(v => !v.Value.Equals(token, StringComparison.OrdinalIgnoreCase)))
                        values.Add(new EnumValue(token, PrettifyLabel(token, null)));
                }
            }

            if (source.DataFile != null)
            {
                string dataPath = Path.Combine(vendorDir, "data", source.DataFile);
                MergeDataDocs(values, dataPath);
            }

            if (source.EnumId == "force_powers")
                ApplyForceProfiles(values);

            if (source.EnumId == "classes")
                values.Sort((a, b) => StringComparer.Ordinal.Compare(a.Value, b.Value));

            var enumData = new EnumData
            {
                Id = source.EnumId,
                Games = source.EnumId == "weapons" ? ["mb2"] : null,
                Source = source.SourceNote + "; MB2 parser and R22 release adjustments (see Templates/enums/README.md)",
                Values = values
            };

            string target = Path.Combine(outputDir, source.EnumId + ".json");
            File.WriteAllText(target, JsonSerializer.Serialize(enumData, WriteOptions));
        }
    }

    // OpenJK NPC_stats.cpp and SWGL NPC_spawn.cpp define SP powers.
    // Both MP loaders use bg_saga.c. The vendored schema supplies the MB2 set.
    private static void ApplyForceProfiles(List<EnumValue> values)
    {
        values.RemoveAll(v => v.Value == "FP_ALL");
        foreach (string id in new[] { "FP_BLAST", "FP_FEAR", "FP_GRASP", "FP_LIGHTNING_STRIKE" })
            values.Add(new EnumValue(id, PrettifyLabel(id, null), Games: ["swgl"], Mode: "sp"));

        for (int i = 0; i < values.Count; i++)
        {
            var power = values[i];
            string label = power.Value switch
            {
                "FP_BATTLEMED" => "Battle Meditation",
                "FP_DARKRAGE" => "Dark Rage",
                "FP_DEADLYSIGHT" => "Deadly Sight",
                "FP_SABERTHROW" => "Saber Throw",
                _ => power.Label
            };
            values[i] = power.Value switch
            {
                "FP_TEAM_FORCE" or "FP_TEAM_HEAL" => power with { Mode = "mp" },
                "FP_DESTRUCTION" or "FP_STASIS" => power with { Games = ["swgl", "mb2"], Mode = "sp" },
                "FP_BATTLEMED" or "FP_BLIND" or "FP_DARKRAGE" or "FP_DEADLYSIGHT" or "FP_DOMINATION"
                    or "FP_PROJECTION" or "FP_SUMMON" => power with { Label = label, Games = ["mb2"] },
                _ => power with { Label = label }
            };
        }
        values.Sort((a, b) => StringComparer.Ordinal.Compare(a.Value, b.Value));
    }

    // Header sentinels, non-stance values and SP-only additions absent from MB2 WPTable.
    private static readonly HashSet<string> NonAuthorable = new(StringComparer.OrdinalIgnoreCase)
    {
        "MB_ATT_INVALID", "NO_OF_MB_ATTRIBUTES", "NO_OF_CLASSES", "FP_INVALID", "FP_FIRST",
        "NUM_FORCE_POWERS", "HI_NUM_HOLDABLE", "PW_NUM_POWERUPS", "SS_NUM_SABER_STYLES",
        "SS_SINGLE", "WP_NUM_WEAPONS", "WP_ATST_MAIN", "WP_ATST_SIDE", "WP_BOT_LASER",
        "WP_TIE_FIGHTER", "WP_RAPID_FIRE_CONC", "WP_JAWA", "WP_TUSKEN_RIFLE",
        "WP_TUSKEN_STAFF", "WP_SCEPTER", "WP_NOGHRI_STICK"
    };

    // The reference checkout predates the public FA changes. Keep these independent
    // of the local corpus, which also contains other games and misspellings.
    private static readonly Dictionary<string, string[]> ReleaseTokens = new()
    {
        ["attributes"] =
        [
            // R22.0 and R22.2
            "MB_ATT_SPEEDLUNGE", "MB_ATT_BARGE", "MB_ATT_SPRINT", "MB_ATT_SABER",
            "MB_ATT_PETCONTROL", "MB_ATT_SELFEXPLODE", "MB_ATT_ENEMYSCANNER",
            "MB_ATT_FLECHETTE_ALT_NUM", "MB_ATT_DEMP2_BLASTS", "MB_ATT_PSHIELD", "MB_ATT_SLAVE",
            // R22.3
            "MB_ATT_FP_SUMMON", "MB_ATT_MIRV", "MB_ATT_ROCK_NADE", "MB_ATT_WELDER", "MB_ATT_FAKE_WOOKIEE",
            // R22.5
            "MB_ATT_DLT19", "MB_ATT_FA3_FLECHETTE", "MB_ATT_CYCLER", "MB_ATT_EQUALIZER",
            "MB_ATT_IMPACT_NADE", "MB_ATT_SMOKE_NADE", "MB_ATT_FLASH_NADE", "MB_ATT_GAS_NADE",
            "MB_ATT_BACTA_BOMB", "MB_ATT_TEMP_CLOAK", "MB_ATT_TEMP_PSHIELD", "MB_ATT_TEMP_GRAP_HOOKS",
            "MB_ATT_CYBERNETICS"
        ],
        ["weapons"] =
        [
            "NULL", "WP_MIRV", "WP_ROCK_NADE", "WP_WELDER", "WP_FA3_FLECHETTE", "WP_CYCLER",
            "WP_EQUALIZER", "WP_IMPACT_NADE", "WP_SMOKE_NADE", "WP_FLASH_NADE", "WP_GAS_NADE", "WP_BACTA_BOMB"
        ],
        ["classes"] = ["MB_CLASS_OPERATIVE", "MB_CLASS_SHOCKTROOPER"],
        ["force_powers"] = ["FP_DARKRAGE", "FP_SUMMON"]
    };

    /// <summary>
    /// Flattens the heterogeneous mbii-foundry enum schemas into ordered
    /// (Value, Label, Description, MaxRank) lists. Handles all known shapes:
    ///   * v2 enum catalogs: &lt;root&gt;.enumValues.&lt;TOKEN&gt; = number
    ///     (attributes.json v2+)
    ///   * attributes.json v1: &lt;root&gt;.&lt;CATEGORY&gt;.values[] = {id, name, maxRank, description}
    ///   * all others (v1/v2): &lt;root&gt;.&lt;TOKEN&gt; = {value?, description, ...}
    /// </summary>
    private static List<EnumValue> ParseSchemaFile(string schemaPath, string rootKey)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(schemaPath));
        var root = doc.RootElement;

        var values = new List<EnumValue>();

        // mbii-foundry v2+ schema catalogs expose numeric enum values as an
        // id→value map instead of per-category metadata arrays.
        if (root.TryGetProperty("enumValues", out var enumValues) &&
            enumValues.ValueKind == JsonValueKind.Object)
        {
            foreach (var entry in enumValues.EnumerateObject())
            {
                string token = entry.Name;
                if (token.StartsWith("_", StringComparison.Ordinal))
                {
                    continue;
                }

                values.Add(new EnumValue(token, PrettifyLabel(token, null)));
            }

            return values;
        }

        if (!root.TryGetProperty(rootKey, out var section) || section.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"Enum schema {schemaPath} has no '{rootKey}' section.");
        }

        foreach (var prop in section.EnumerateObject())
        {
            if (prop.Value.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (prop.Value.TryGetProperty("values", out var arrayElement) &&
                arrayElement.ValueKind == JsonValueKind.Array)
            {
                // attributes.json shape: category objects with a values array.
                // The foundry expands some attributes into per-level ids
                // (MB_ATT_PISTOL1..5); collapse those into the base token with
                // MaxRank = highest level, matching the "TOKEN,level" syntax
                // real .mbch files use.
                foreach (var entry in arrayElement.EnumerateArray())
                {
                    string id = entry.GetProperty("id").GetString() ?? string.Empty;
                    string label = entry.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? id : id;
                    string? entryDescription = entry.TryGetProperty("description", out var entryDescEl)
                        ? entryDescEl.GetString()
                        : null;
                    int? maxRank = entry.TryGetProperty("maxRank", out var rankEl) && rankEl.ValueKind == JsonValueKind.Number
                        ? rankEl.GetInt32()
                        : null;

                    string baseId = CollapseLevelSplitId(id);
                    if (baseId != id)
                    {
                        int collapsedRank = int.Parse(id[^1..], System.Globalization.CultureInfo.InvariantCulture);
                        maxRank = Math.Max(maxRank ?? 0, collapsedRank);
                        label = System.Text.RegularExpressions.Regex.Replace(label, @"\s+\d+$", string.Empty);
                        entryDescription ??= $"Merged from level-split id {id} in the reference schema.";
                    }

                    var existing = values.FindIndex(v => v.Value.Equals(baseId, System.StringComparison.OrdinalIgnoreCase));
                    if (existing >= 0)
                    {
                        var prior = values[existing];
                        values[existing] = prior with
                        {
                            Label = label.Length > 0 && !string.Equals(prior.Label, label, System.StringComparison.Ordinal) &&
                                    prior.Label.Length <= 1 ? label : prior.Label,
                            MaxRank = Math.Max(prior.MaxRank ?? 0, maxRank ?? 0)
                        };
                        continue;
                    }

                    values.Add(new EnumValue(baseId, label, entryDescription, maxRank));
                }

                continue;
            }

            // Flat shape: each property is one enum token with metadata.
            string token = prop.Name;
            if (token.StartsWith("_"))
            {
                continue;
            }

            string? description = prop.Value.TryGetProperty("description", out var descEl)
                ? descEl.GetString()
                : null;

            values.Add(new EnumValue(token, PrettifyLabel(token, description), description));
        }

        return values;
    }

    private static void MergeDataDocs(List<EnumValue> values, string dataPath)
    {
        if (!File.Exists(dataPath))
        {
            return;
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        var byId = values
            .GroupBy(v => v.Value, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        foreach (var entry in doc.RootElement.EnumerateArray())
        {
            string id = entry.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? string.Empty : string.Empty;
            if (!byId.TryGetValue(id, out var matches))
            {
                continue;
            }

            string? name = entry.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : null;
            string? overview = entry.TryGetProperty("overview", out var overviewEl) ? overviewEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(overview) &&
                entry.TryGetProperty("description", out var descriptionEl))
            {
                overview = descriptionEl.GetString();
            }

            int? maxLevel = entry.TryGetProperty("max_level", out var maxLevelEl) &&
                            maxLevelEl.ValueKind == JsonValueKind.Number
                ? maxLevelEl.GetInt32()
                : null;

            var levels = new List<EnumLevelDoc>();
            if (entry.TryGetProperty("levels", out var levelsEl) && levelsEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var levelProp in levelsEl.EnumerateObject())
                {
                    if (!int.TryParse(levelProp.Name, out int level) || levelProp.Value.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    string? levelName = levelProp.Value.TryGetProperty("name", out var ln) ? ln.GetString() : null;
                    string? effect = levelProp.Value.TryGetProperty("effect", out var ef) ? ef.GetString() : null;
                    int? fpCost = levelProp.Value.TryGetProperty("fp_cost", out var fc) && fc.ValueKind == JsonValueKind.Number
                        ? fc.GetInt32()
                        : null;
                    levels.Add(new EnumLevelDoc(level, levelName, effect, fpCost));
                }
            }

            foreach (var match in byId[id].ToList())
            {
                var updated = match;
                if (!string.IsNullOrWhiteSpace(name))
                {
                    updated = updated with { Label = name };
                }

                if (!string.IsNullOrWhiteSpace(overview))
                {
                    updated = updated with { Description = overview };
                }

                if (levels.Count > 0)
                {
                    updated = updated with { Levels = levels };
                }

                if (maxLevel.HasValue)
                {
                    updated = updated with { MaxRank = maxLevel };
                }

                int index = values.IndexOf(match);
                if (index >= 0)
                {
                    values[index] = updated;
                }
            }
        }
    }

    /// <summary>
    /// Collapses foundry per-level attribute ids (MB_ATT_PISTOL3) to their base
    /// token (MB_ATT_PISTOL). Only trailing single digits are collapsed.
    /// </summary>
    internal static string CollapseLevelSplitId(string id)
    {
        if (id.Length > 1 && char.IsDigit(id[^1]))
        {
            return id[..^1];
        }

        return id;
    }

    /// <summary>
    /// Derives a display label from the token: strips known prefixes and
    /// title-cases the remainder ("WP_DLT19" → "DLT19", "CFL_NOPICKUPS" →
    /// "Nopickups"). Data-file names override this where available; for enums
    /// without a data file, the description's leading "Name - ..." fragment is
    /// used when present.
    /// </summary>
    internal static string PrettifyLabel(string token, string? description)
    {
        if (!string.IsNullOrWhiteSpace(description))
        {
            int dash = description.IndexOf(" - ", StringComparison.Ordinal);
            string candidate = (dash > 0 ? description[..dash] : description).Trim();
            if (candidate.Length > 0 && candidate.Length <= 40 && !candidate.Contains('\n') &&
                candidate.All(c => !char.IsControl(c)))
            {
                return candidate;
            }
        }

        string body = token;
        foreach (var prefix in new[] { "WP_", "MB_CLASS_", "CFL_", "FP_", "HI_", "PW_", "SS_", "MB_ATT_", "EAS_", "EAS_FP_", "EAS_HI_" })
        {
            if (body.StartsWith(prefix, StringComparison.Ordinal) && body.Length > prefix.Length)
            {
                body = body[prefix.Length..];
                break;
            }
        }

        var words = body.Split('_', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", words.Select(w =>
            w.Length <= 1 || char.IsDigit(w[^1]) || w.Length <= 3 && w.All(char.IsDigit)
                ? w
                : char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()));
    }
}
