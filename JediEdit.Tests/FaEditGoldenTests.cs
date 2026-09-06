using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// Edit goldens: an edit must change exactly one token and leave every other
/// token structurally identical, and serialization must stay idempotent.
/// </summary>
public class FaEditGoldenTests
{
    private const string MbchSample =
        "//Siege class def file.\r\n" +
        "\r\n" +
        "ClassInfo\r\n" +
        "{\r\n" +
        "\tname\t\t\t\"Arena_Anakin\"\r\n" +
        "\tweapons\t\t\tWP_SABER|WP_MELEE\r\n" +
        "\tmaxhealth\t\t115\r\n" +
        "\tmodel\t\t\t\"anakin\"\r\n" +
        "\tforcepowers\t\tFP_SABER_OFFENSE,3|FP_SABER_DEFENSE,2\r\n" +
        "}\r\n" +
        "\r\n" +
        "description\t\"Anakin Skywalker\r\n" +
        "\r\n" +
        "Melee: (X)\"\r\n";

    [Fact]
    public void EditingOneField_ChangesOnlyThatToken()
    {
        var original = FaParser.Parse(MbchSample);
        var edited = FaParser.Parse(MbchSample);

        edited.SetValue("ClassInfo", "maxhealth", "250", quoted: false);

        // Re-parse the edited serialization: value changed, nothing else moved.
        var reparsed = FaParser.Parse(edited.Serialize());
        Assert.Equal("250", ExtractValue(reparsed, "ClassInfo", "maxhealth"));

        // Token-tree comparison: exactly one top-level token (the subtree
        // containing the edited field) differs from the original.
        var originalTokens = original.Tokens.ToList();
        var editedTokens = edited.Tokens.ToList();
        Assert.Equal(originalTokens.Count, editedTokens.Count);
        int differing = originalTokens.Zip(editedTokens, FaDocument.DeepEquals).Count(equal => !equal);
        Assert.Equal(1, differing);
    }

    [Fact]
    public void EditingQuotedField_KeepsQuotingStyleAndWhitespace()
    {
        var edited = FaParser.Parse(MbchSample);
        edited.SetValue("ClassInfo", "model", "luke", quoted: true);

        string serialized = edited.Serialize();
        Assert.Contains("\tmodel\t\t\t\"luke\"", serialized);

        var reparsed = FaParser.Parse(serialized);
        Assert.Equal("luke", ExtractValue(reparsed, "ClassInfo", "model"));
    }

    [Fact]
    public void EditingIsIdempotent()
    {
        var edited = FaParser.Parse(MbchSample);
        edited.SetValue("ClassInfo", "name", "Arena_Vader", quoted: true);

        string once = edited.Serialize();
        string twice = FaParser.Parse(once).Serialize();
        Assert.Equal(once, twice);
    }

    [Fact]
    public void EditingMultilineValue_PreservesSiblingFields()
    {
        var edited = FaParser.Parse(MbchSample);
        edited.SetValue(null, "description", "New description", quoted: true);

        var reparsed = FaParser.Parse(edited.Serialize());
        Assert.Equal("New description", ExtractValue(reparsed, null, "description"));
        Assert.Equal("Arena_Anakin", ExtractValue(reparsed, "ClassInfo", "name"));
        Assert.Equal("WP_SABER|WP_MELEE", ExtractValue(reparsed, "ClassInfo", "weapons"));
    }

    private static string? ExtractValue(FaDocument document, string? blockKey, string key)
    {
        IEnumerable<FaToken> tokens = blockKey == null
            ? document.Tokens
            : document.FindBlock(blockKey)?.Children ?? [];

        return tokens.OfType<FaKeyValueToken>()
            .FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase))
            ?.Value;
    }
}
