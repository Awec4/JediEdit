using JediEdit.Models.Fa;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public class DescriptionGeneratorTests
{
    private const string AnakinSample =
        "//Siege class def file.\r\n" +
        "\r\n" +
        "ClassInfo\r\n" +
        "{\r\n" +
        "\tname\t\t\t\"Anakin Skywalker\"\r\n" +
        "\tweapons\t\t\tWP_MELEE|WP_SABER\r\n" +
        "\tforcepowers\t\tFP_SABER_OFFENSE,3|FP_SABER_DEFENSE,2|FP_LEVITATION,2|FP_PUSH,3\r\n" +
        "\tmaxhealth\t\t115\r\n" +
        "\tmodel\t\t\t\"anakin\"\r\n" +
        "}\r\n" +
        "\r\n" +
        "description\t\"Anakin Skywalker\r\n" +
        "\r\n" +
        "Weapons:\r\n" +
        "\r\n" +
        "Melee\r\n" +
        "Blue Lightsaber\r\n" +
        "\r\n" +
        "Force Attributes:\r\n" +
        "\r\n" +
        "Force Jump: (2)\r\n" +
        "Force Push: (3)\r\n" +
        "\r\n" +
        "Details:\r\n" +
        "Chosen One lore paragraph that must survive regeneration.\"\r\n";

    [Fact]
    public void Generate_FollowsArenaAnakinLayout()
    {
        var document = FaParser.Parse(AnakinSample);
        string description = DescriptionGenerator.Generate(document);

        string[] expectedOrder =
        [
            "Anakin Skywalker",
            "Weapons:",
            "Force Attributes:",
            "Details:",
            "Chosen One lore paragraph that must survive regeneration."
        ];

        int last = -1;
        foreach (string marker in expectedOrder)
        {
            int index = description.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(index >= 0, $"missing marker '{marker}' in:\n{description}");
            Assert.True(index > last, $"marker '{marker}' out of order in:\n{description}");
            last = index;
        }

        // Weapons and force levels render with enum labels where available.
        Assert.Contains("Melee", description);
        Assert.Contains("(2)", description);
        Assert.Contains("(3)", description);
    }

    [Fact]
    public void ExtractExistingLore_KeepsTrailingParagraph()
    {
        const string description = "Name\r\n\r\nWeapons:\r\n\r\nMelee\r\n\r\nDetails:\r\nThe lore text.\r\nSecond line.";
        Assert.Equal("The lore text.\nSecond line.",
            DescriptionGenerator.ExtractExistingLore(description));
    }

    [Fact]
    public void ExtractExistingLore_EmptyWhenNoDetails()
    {
        Assert.Equal(string.Empty, DescriptionGenerator.ExtractExistingLore("just some text"));
        Assert.Equal(string.Empty, DescriptionGenerator.ExtractExistingLore(null));
    }

    [Fact]
    public void Generate_ReplacesEmbeddedDoubleQuotes()
    {
        var document = FaParser.Parse("ClassInfo\r\n{\r\n}\r\n");
        document.SetValue("ClassInfo", "name", "Ace \"Pilot\"", quoted: true);

        string description = DescriptionGenerator.Generate(document);

        Assert.DoesNotContain("\"", description);
        Assert.Contains("Ace 'Pilot'", description);
    }

    [Fact]
    public void Generate_FallbackDisplayName_StripsLongestExtendedAbilityPrefix()
    {
        var document = FaParser.Parse(
            "ClassInfo\r\n{\r\n\tname \"x\"\r\n\tattributes\t\tEAS_HI_FLAME|EAS_FP_JUMP\r\n}\r\n");
        string description = DescriptionGenerator.Generate(document, enums: null);

        Assert.Contains("Flame", description);
        Assert.DoesNotContain("Hi Flame", description);
        Assert.Contains("Jump", description);
        Assert.DoesNotContain("Fp Jump", description);
    }

    [Fact]
    public void Generate_UsesEnumLabels_WhenAvailable()
    {
        var enums = new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums"));
        var document = FaParser.Parse(
            "ClassInfo\r\n{\r\n\tname \"x\"\r\n\tweapons WP_BLASTER|WP_SABER\r\n}\r\n");
        string description = DescriptionGenerator.Generate(document, enums);

        Assert.Contains("Blaster", description);
    }
}
