using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.Tests;

/// <summary><c>Fixtures/ShippedKeys.txt</c> lists the keys and values that base game, MB2 and
/// community files use. Templates must keep accepting all of them. Each line holds an extension or
/// file name, a template block path or "-" for the main fields, a key, and values: every one used
/// for enum fields, the smallest and largest for numbers. Add lines when new files use new keys.</summary>
public sealed class ShippedKeysTests
{
    [Fact]
    public void TemplatesRecognizeEveryShippedKeyAndValue()
    {
        var templates = TestApp.Templates();
        var problems = new List<string>();
        int checkedKeys = 0;
        foreach (string line in File.ReadLines(TestPaths.Fixture("ShippedKeys.txt")))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            checkedKeys++;
            var field = FindField(templates, parts[0], parts[1], parts[2]);
            if (field == null)
            {
                problems.Add($"{parts[0]} {parts[1]} {parts[2]}: unknown key");
                continue;
            }

            var enums = EnumsFor(templates, parts[0]);
            problems.AddRange(parts.Skip(3)
                .Where(value => MbchValidator.ValidateValue(parts[2], value, field, enums) != null)
                .Select(value => $"{parts[0]} {parts[1]} {parts[2]}: unknown value {value}"));
        }

        Assert.True(checkedKeys > 500, $"Only {checkedKeys} keys were read.");
        Assert.True(problems.Count == 0,
            $"{problems.Count} problems, first 20:\n" + string.Join("\n", problems.Take(20)));
    }

    internal static EnumDataService EnumsFor(TemplateService templates, string extension) =>
        extension is ".scl" or ".team" ? templates.Enums.ForGame(GameKind.JA) : templates.Enums;

    /// <summary>Looks only in the named block, so a key that belongs in one block is not accepted in another.</summary>
    internal static FieldTemplate? FindField(TemplateService templates, string file, string block, string key)
    {
        var template = TemplateFor(templates, file);
        IEnumerable<FieldTemplate>? fields = template.Fields;
        if (block != "-")
            foreach (string name in block.Split('/'))
                fields = fields?.SingleOrDefault(f => f.Field == name)?.Fields;
        return fields?.FirstOrDefault(f => f.Type is not ("block" or "blockList" or "classList") &&
                f.Field.Equals(key, StringComparison.OrdinalIgnoreCase))
            ?? (block == "-" ? templates.FindDynamicField(template, key) : null);
    }

    /// <param name="file">An extension such as ".npc", or a file name for formats that share one.</param>
    private static FormatTemplate TemplateFor(TemplateService templates, string file) =>
        templates.FindForFile(file[0] == '.' ? "any" + file : file)
        ?? throw new InvalidOperationException($"No template for {file}.");

    [Theory]
    [InlineData(".mbch", "-", "WeaponToReplace")]
    [InlineData(".mbch", "ForceInfo", "WeaponToReplace")]
    [InlineData(".siege", "-", "objdesc")]
    [InlineData("items.dat", "-", "weaponclass")]
    [InlineData("weapons.dat", "-", "itemname")]
    public void KeysAreNotAcceptedOutsideTheirBlockOrFile(string file, string block, string key) =>
        Assert.Null(FindField(TestApp.Templates(), file, block, key));

    /// <summary>The least that shipped files of each format contain. A new requirement or limit
    /// that rejects these would stop people from saving files the game loads.</summary>
    [Theory]
    [InlineData("a.npc", "guard\n{\n\tplayerModel stormtrooper\n}\n")]
    [InlineData("a.veh", "speeder\n{\n\tname speeder\n\ttype VH_SPEEDER\n}\n")]
    [InlineData("a.vwp", "laser\n{\n\tname laser\n\tdamage 10\n}\n")]
    [InlineData("a.sab", "single\n{\n\tsaberType SABER_SINGLE\n\tsaberModel \"models/a.glm\"\n}\n")]
    [InlineData("a.jkb", "reflex 50\naccuracy 1.5\n")]
    [InlineData("a.mbtc", "name \"Team\"\nClasses\n{\n\tclass1 \"a\"\n}\n")]
    [InlineData("a.team", "name \"Team\"\nClasses\n{\n\tclass1 \"a\"\n}\n")]
    [InlineData("a.scl", "ClassInfo\n{\n\tname \"Scout\"\n\tweapons WP_MELEE\n\tuishader \"gfx/a\"\n\tclass_shader \"gfx/b\"\n}\n")]
    [InlineData("a.siege", "Teams\n{\n\tteam1 A\n\tteam2 B\n}\nA\n{\n\tRequiredObjectives 1\n}\nB\n{\n\tRequiredObjectives 1\n}\n")]
    [InlineData("items.dat", "{\n\titemname ITM_MEDPAK_PICKUP\n\tclassname item_medpak\n}\n")]
    [InlineData("a.itm", "{\n\titemname ITM_TUSKEN_RIFLE_PICKUP\n\ticon gfx/a\n}\n")]
    [InlineData("weapons.dat", "{\n\tweapontype WP_MELEE\n\tweaponclass weapon_melee\n}\n{\n\tammo AMMO_FORCE\n\tammomax 100\n}\n")]
    public void MinimalFiles_HaveNoErrors(string name, string text)
    {
        var templates = TestApp.Templates();
        var template = templates.FindForFile(name)!;
        var document = FaParser.Parse(text);
        Assert.DoesNotContain(FileDiagnosticsService.Scan(document, template, EnumsFor(templates, Path.GetExtension(name))),
            i => i.Severity == DiagnosticSeverity.Error || i.Message.StartsWith("Unknown", StringComparison.Ordinal) ||
                i.Message.StartsWith("Unrecognized", StringComparison.Ordinal));
        Assert.Empty(LoadErrorCheck.Find(document, template));
    }
}
