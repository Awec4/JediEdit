using System.Security.Cryptography;
using System.Text.Json;
using JediEdit.Services;

namespace JediEdit.Tests;

public class ResolvedTemplateTests
{
    // Captured before composition, including nested metadata and both field and tab order.
    [Theory]
    [InlineData("veh", "227163AC6B2CE658CDCD1097A879166C63C3F1FE60F11B0F83FFFBE36312F5BE")]
    [InlineData("sab", "84ECB59280DEBEC0518F4681D1D50D3B15423A9601DD70C4BA757306F8A4B5CC")]
    [InlineData("npc", "C3B396A5675E5ACD4EF8F3FA21D3C70CC358ED83D2F2F1C7B4055C9A3AF1807A")]
    [InlineData("mbtc", "64B22C223BA68D99B85A79137D69B84D4B1DF5CDA17D14B20127CF6A135A75E6")]
    [InlineData("vwp", "14F5C91C57B6DDAF52B745BD8C6EE1BD31D1FC212F4B0E947F77474FAC66D33E")]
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
