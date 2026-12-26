using System.Security.Cryptography;
using System.Text.Json;
using JediEdit.Services;

namespace JediEdit.Tests;

public class ResolvedTemplateTests
{
    // Captured before composition, including nested metadata and both field and tab order.
    [Theory]
    [InlineData("veh", "B250B482A78BD87234D79DA7861E934282468A4E034992716DA795231BDF653B")]
    [InlineData("sab", "B2FB169DB05799D4BD0559E92F05EF5E897F7587DE2BFD29C7B27A6B6C02384B")]
    [InlineData("npc", "9AAAE67F59333BC7A8C23EC1BD861281DF503E1A393D3BD65D909855FEE134CE")]
    [InlineData("mbtc", "E009E894F5BA7CB18A3BEDA43BCA054809BD60FFD61AE6D02F06B5C0644AC2BB")]
    [InlineData("vwp", "0D1B05052963EA40B5C59022EE98AD43F3EEA17E38A195B1A0EDF275C951F3B5")]
    [InlineData("jkb", "2771AF16485BF212DE8F2030DEABA8E4260FB592356CB0265692F74F88927B85")]
    [InlineData("shader", "0F2F0D011AE036D1B762EB9DEBCDF6ADEA7C9DE5D736BC281B08D4E92E123495")]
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
