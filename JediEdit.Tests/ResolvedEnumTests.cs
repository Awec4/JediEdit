using System.Security.Cryptography;
using System.Text.Json;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.Tests;

public class ResolvedEnumTests
{
    private static string Fingerprint(EnumData? data)
    {
        if (data == null)
            return "missing";

        var bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Data = data,
            DisplayLabels = data.Values.Select(v => v.DisplayLabel)
        });
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    [Fact]
    public void AllLookups_MatchReviewedEnumFingerprints()
    {
        var directory = Path.Combine(TestPaths.RepoRoot, "Templates", "enums");
        var enums = new EnumDataService(directory);
        var expected = File.ReadAllLines(Path.Combine(TestPaths.RepoRoot, "JediEdit.Tests", "EnumFingerprints.txt"));
        Assert.Equal(29, expected.Length);
        foreach (string line in expected)
        {
            // Enum ID, unscoped, JA, SWGL, MB2. A dash repeats the unscoped fingerprint.
            string[] columns = line.Split(' ');
            Assert.Equal(5, columns.Length);
            string id = columns[0];
            Check("unscoped", enums, columns[1]);
            Check("ja", enums.ForGame(GameKind.JA), columns[2]);
            Check("swgl", enums.ForGame(GameKind.SWGL), columns[3]);
            Check("mb2", enums.ForGame(GameKind.MB2), columns[4]);

            void Check(string profile, EnumDataService service, string hash)
            {
                string actual = Fingerprint(service.GetEnum(id));
                Assert.True(actual == (hash == "-" ? columns[1] : hash), $"{id} ({profile}) resolved to {actual}");
            }
        }
    }
}
