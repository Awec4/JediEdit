using System.Security.Cryptography;
using System.Text.Json;
using JediEdit.Services;

namespace JediEdit.Tests;

public class ResolvedTemplateTests
{
    // Captured before composition, including nested metadata and both field and tab order.
    [Theory]
    [InlineData("veh", "B250B482A78BD87234D79DA7861E934282468A4E034992716DA795231BDF653B")]
    [InlineData("sab", "E77D462631C6524272F28A9CC2F0F86A8D114DD0193E8127C8DF4AE9A6EA98AA")]
    [InlineData("npc", "9AAAE67F59333BC7A8C23EC1BD861281DF503E1A393D3BD65D909855FEE134CE")]
    [InlineData("mbtc", "86C0205F54BFC1177310D2F172B67FB5D431D2AD158DEB1060D6D92C5523C9CC")]
    [InlineData("vwp", "37BF5088ADD5CBFCB3A6882A273388CEF072F8875411153E915433EDFE7722DC")]
    [InlineData("jkb", "2771AF16485BF212DE8F2030DEABA8E4260FB592356CB0265692F74F88927B85")]
    [InlineData("shader", "B4021AB16B9F0586F8B9A3C07528B18B41FAD45C3CF3A02D4D74DD01898FD672")]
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
