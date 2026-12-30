using System.Security.Cryptography;
using System.Text.Json;
using JediEdit.Services;

namespace JediEdit.Tests;

public class ResolvedTemplateTests
{
    // Reviewed after composition, including nested metadata and both field and tab order.
    [Theory]
    [InlineData("veh", "7D2F7097A1B0D504CE2489F8970E0AE3C8E22F34E15F0E096474B836BF814C1B")]
    [InlineData("sab", "818408F9822716CC24D4C5493A7CD35E75552735D2A10C32D23ED01F9C43121C")]
    [InlineData("npc", "C3B396A5675E5ACD4EF8F3FA21D3C70CC358ED83D2F2F1C7B4055C9A3AF1807A")]
    [InlineData("mbtc", "64B22C223BA68D99B85A79137D69B84D4B1DF5CDA17D14B20127CF6A135A75E6")]
    [InlineData("vwp", "13962F0260D0F9448547F93ED6E0C9228AD4B31995DFD6C7FE5FC11C32088E10")]
    [InlineData("jkb", "2771AF16485BF212DE8F2030DEABA8E4260FB592356CB0265692F74F88927B85")]
    [InlineData("shader", "D1365FFA65FA1DBBE6F0FED0541A86BF78FC9C6A44043D29546BB54251600022")]
    public void MatchesOriginalInlineSchema(string format, string expected)
    {
        var root = Path.Combine(TestPaths.RepoRoot, "Templates");
        var service = new TemplateService(Path.Combine(root, "formats"),
            new EnumDataService(Path.Combine(root, "enums")));
        var template = service.FindForExtension("." + format);
        Assert.NotNull(template);
        var json = JsonSerializer.SerializeToUtf8Bytes(template);
        var fingerprint = Convert.ToHexString(SHA256.HashData(json));
        Assert.Equal(expected, fingerprint);
    }
}
