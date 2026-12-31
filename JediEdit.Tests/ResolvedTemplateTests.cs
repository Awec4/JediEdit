using System.Security.Cryptography;
using System.Text.Json;
using JediEdit.Services;

namespace JediEdit.Tests;

public sealed class ResolvedTemplateTests : TempFolderTests
{
    [Fact]
    public void UnsupportedComputedKindIsReportedDuringLoad()
    {
        WriteText("test.json", """
            { "Format": "npc", "Extensions": [".npc"],
              "Grid": {"Columns":[{"Field":"powerEstimate","Format":"computed"}]},
              "Computed":[{"Field":"powerEstimate","Kind":"ncpPower"}] }
            """);
        var templates = new TemplateService(_dir, TestApp.Enums());
        Assert.Contains(templates.LoadProblems, message => message.Contains("ncpPower"));
        Assert.Empty(templates.Templates);
    }


    // Reviewed after composition, including nested metadata and both field and tab order.
    [Theory]
    [InlineData("scl", "88ED744B01ACCCCCDD79513F939AB3C312FAF66668DD4B38905D4B50516B1850")]
    [InlineData("wpn", "50BC78FD88DBAC85380FCDDB53E2F740D26F3D0CBF316EE5E19504B52CA44A8D")]
    [InlineData("veh", "2E464AA6467F301DFEB6F519C685996599585AEAC7476A62E872D0B2DC8BEA50")]
    [InlineData("sab", "818408F9822716CC24D4C5493A7CD35E75552735D2A10C32D23ED01F9C43121C")]
    [InlineData("npc", "60B6098F869771EE7D6AEBDCC739C6C73813211D74CEEFDDDDA15C0284510CBD")]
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
