using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using JediEdit.Services;
using ModelContextProtocol;
using static JediEdit.Tests.ModelFixtures;

namespace JediEdit.Tests;

public sealed partial class McpTests
{
    [Theory]
    [InlineData("specularMap")]
    [InlineData("ormMap")]
    public void Rend2ReportsMissingLightingMapsAndTracksResolvedSources(string specularKey)
    {
        var token = TestContext.Current.CancellationToken;
        var mesh = Path.Combine(_dir, "model.glm");
        var rig = Path.Combine(_dir, "rig.gla");
        File.WriteAllBytes(mesh, Glm("rig", Mesh("body", default)));
        File.WriteAllBytes(rig, Gla((Turn(0), default)));
        string shader = WriteText("demo.shader", "textures/test\n{\n {\n map $whiteimage\n rgbGen lightingDiffuse\n" +
            $" normalMap normal\n {specularKey} packed\n }}\n}}\n");
        _profile.LoosePaths.AddRange([mesh, rig, shader]);
        var tools = Tools();
        int id = JsonDocument.Parse(tools.Search("model.glm")).RootElement.GetProperty("Matches")[0].GetProperty("id").GetInt32();
        Assert.DoesNotContain("texture.missing", tools.ModelReport(id, cancellation: token));
        var report = tools.ModelReport(id, cancellation: token, renderer: "Rend2");
        var missing = JsonDocument.Parse(report).RootElement.GetProperty("issues").EnumerateArray()
            .Where(i => i.GetProperty("code").GetString() == "texture.missing")
            .Select(i => i.GetProperty("expected").GetString()).Distinct().Order();
        Assert.Equal(new[] { "normal", "packed" }, missing);

        string normal = Path.Combine(_dir, "normal.tga");
        File.WriteAllBytes(normal, [0,0,2,0,0,0,0,0,0,0,0,0,1,0,1,0,24,32,0,0,120]);
        _profile.LoosePaths.Add(normal);
        tools = Tools();
        id = JsonDocument.Parse(tools.Search("model.glm")).RootElement.GetProperty("Matches")[0].GetProperty("id").GetInt32();
        File.AppendAllText(normal, "changed");
        Assert.Throws<McpException>(() => tools.ModelReport(id, cancellation: token, renderer: "Rend2"));
        Assert.DoesNotContain("texture.missing", tools.ModelReport(id, cancellation: token));
    }

    [Fact]
    public void ModelReadsCheckDependenciesAfterReadingAndExplainInvalidSkinsAndBones()
    {
        var token = TestContext.Current.CancellationToken;
        var mesh = Path.Combine(_dir, "model.glm");
        var rig = Path.Combine(_dir, "rig.gla");
        var skin = Path.Combine(_dir, "model.skin");
        File.WriteAllBytes(mesh, Glm("rig", Mesh("body", default)));
        File.WriteAllBytes(rig, GlaReaderTests.Fixture());
        File.WriteAllBytes(skin, [0, 1, 2, 0]);
        _profile.LoosePaths.AddRange([mesh, rig, skin]);
        var tools = Tools();
        int id = JsonDocument.Parse(tools.Search("model.glm")).RootElement.GetProperty("Matches")[0].GetProperty("id").GetInt32();
        var surfaces = JsonDocument.Parse(tools.InspectModel(id, cancellation: token)).RootElement;
        Assert.Contains("embedded", surfaces.GetProperty("skinWarning").GetString());
        var ex = Assert.Throws<McpException>(() => tools.InspectModel(id, "joints", cancellation: token));
        Assert.Contains("GLA bone count at byte 84", ex.Message);
        Assert.DoesNotContain(_dir, ex.Message);
        var catalog = new McpCatalog(_profile, null);
        var member = catalog.Items.Single(i => i.Member.GamePath == "model.glm").Member;
        Assert.Throws<IOException>(() => catalog.ReadModel(member, assets =>
        {
            var bytes = assets.ReadBytes("rig.gla", cancellation: token);
            File.AppendAllText(rig, "changed");
            return bytes;
        }));
    }

    [Fact]
    public void ChangedRigOnlyInvalidatesQueriesThatReadIt()
    {
        var token = TestContext.Current.CancellationToken;
        var mesh = Path.Combine(_dir, "model.glm");
        var rig = Path.Combine(_dir, "rig.gla");
        File.WriteAllBytes(mesh, Glm("rig", Mesh("body", default)));
        File.WriteAllBytes(rig, Gla((Turn(0), default)));
        _profile.LoosePaths.AddRange([mesh, rig]);
        var tools = Tools();
        int id = JsonDocument.Parse(tools.Search("model.glm")).RootElement.GetProperty("Matches")[0].GetProperty("id").GetInt32();
        Assert.Contains("joints", tools.InspectModel(id, "joints", cancellation: token));
        File.AppendAllText(rig, "modified");
        Assert.Contains("surfaces", tools.InspectModel(id, cancellation: token));
        Assert.Throws<McpException>(() => tools.InspectModel(id, "joints", cancellation: token));
        Assert.Throws<McpException>(() => tools.ModelReport(id, cancellation: token));
    }

    [Fact]
    public void ModelPagesKeepIndicesAndVersionedReportsMatchCliForPackageAndMalformedLod()
    {
        var path = Path.Combine(_dir, "players.pk3");
        var model = Glm("rig", Mesh("body", default), Mesh("body", default), Mesh("helmet", default), Tag("*r_hand", default));
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            void AddMember(string name, ReadOnlySpan<byte> data)
            {
                using var stream = zip.CreateEntry(name).Open();
                stream.Write(data);
            }
            AddMember("player.glm", model);
            AddMember("rig.gla", Gla((Turn(0),default)));
            AddMember("player_default.skin", "helmet,*off\n"u8);
            BinaryPrimitives.WriteInt32LittleEndian(model.AsSpan(148), int.MaxValue);
            AddMember("broken.glm", model);
            AddMember("unsafe.glm", Glm("../rig", Mesh("body", default)));
        }
        _profile.Pk3Paths.Add(path);
        var unrelated = WriteText("other.txt", "unrelated");
        _profile.LoosePaths.Add(unrelated);
        var tools = Tools();
        static JsonElement Read(string text) => JsonDocument.Parse(text).RootElement;
        int Find(string name) => Read(tools.Search(name)).GetProperty("Matches")[0].GetProperty("id").GetInt32();
        int id = Find("player.glm");
        File.Delete(unrelated);
        var token = TestContext.Current.CancellationToken;
        int unsafeId = Find("unsafe.glm");
        Assert.Single(Read(tools.InspectModel(unsafeId, cancellation: token)).GetProperty("items").EnumerateArray());
        Assert.Equal(3, Read(tools.InspectModel(unsafeId, "influences", cancellation: token)).GetProperty("items").GetArrayLength());
        foreach (string section in new[] { "joints", "bolts" })
        {
            var ex = Assert.Throws<McpException>(() => tools.InspectModel(unsafeId, section, cancellation: token));
            Assert.DoesNotContain(_dir, ex.Message);
            Assert.DoesNotContain("../rig", ex.Message);
        }
        Assert.Throws<McpException>(() => tools.InspectModel(-1, cancellation: token));
        Assert.Throws<McpException>(() => tools.InspectModel(Find("rig.gla"), cancellation: token));
        Assert.Throws<McpException>(() => tools.InspectModel(id, "other", cancellation: token));
        Assert.Contains("GLM detail level", Assert.Throws<McpException>(() =>
            tools.InspectModel(id, level: 2, cancellation: token)).Message);
        Assert.Throws<McpException>(() => tools.InspectModel(id, "influences", 7, cancellation: token));
        Assert.Throws<OperationCanceledException>(() => tools.InspectModel(id, cancellation: new(true)));
        Assert.Throws<OperationCanceledException>(() => tools.ModelReport(id, cancellation: new(true)));
        var first = Read(tools.InspectModel(id, limit: 1, cancellation: token));
        string page = first.GetProperty("nextPage").GetString()!;
        var next = Read(tools.InspectModel(id, page: page, cancellation: token)).GetProperty("items");
        Assert.Equal("body", first.GetProperty("items")[0].GetProperty("name").GetString());
        Assert.Equal("body", next[0].GetProperty("name").GetString());
        Assert.Equal(1, next[0].GetProperty("index").GetInt32());
        Assert.False(next[1].GetProperty("visible").GetBoolean());
        Assert.Equal(3, Read(tools.InspectModel(id,"bolts", cancellation: token)).GetProperty("items")[0].GetProperty("index").GetInt32());
        Assert.Equal(-1, Read(tools.InspectModel(id,"joints", cancellation: token)).GetProperty("items")[0].GetProperty("parent").GetInt32());
        var influences = Read(tools.InspectModel(id,"influences",1, cancellation: token)).GetProperty("items");
        Assert.All(influences.EnumerateArray(), v => Assert.Equal(1, v.GetProperty("influences").EnumerateArray()
            .Sum(w => w.GetProperty("weight").GetSingle()), .00001f));
        Assert.Throws<McpException>(() => tools.InspectModel(id,"joints",page:page, cancellation: token));
        Assert.Throws<McpException>(() => tools.InspectModel(id,page:"expired", cancellation: token));
        Assert.Throws<McpException>(() => tools.InspectModel(id,limit:101, cancellation: token));

        string Cli(string member, int expected, params string[] flags)
        {
            using var output = new StringWriter();
            Assert.Equal(expected, CommandLine.Run(["--model-report",path,member,..flags],output));
            return output.ToString().Trim();
        }
        string package = Cli("player.glm",0);
        Assert.Equal(package, Cli("/player.glm", 0));
        Assert.Equal(package, Cli("./player.glm", 0));
        using var missing = new StringWriter();
        Assert.Equal(2, CommandLine.Run(["--model-report", path + ".absent.pk3", "player.glm"], missing));
        Assert.Contains("PK3 not found", missing.ToString());
        Assert.Equal(package, tools.ModelReport(id, cancellation: token));
        Assert.Contains("portrait.missing", package);
        Assert.Equal(1, Read(package).GetProperty("skins")[1].GetProperty("hidden").GetInt32());
        void CheckPaths(JsonElement node)
        {
            if (node.ValueKind == JsonValueKind.String)
                Assert.DoesNotContain(_dir, node.GetString()!, StringComparison.OrdinalIgnoreCase);
            if (node.ValueKind == JsonValueKind.Array)
                foreach (var child in node.EnumerateArray()) CheckPaths(child);
            if (node.ValueKind == JsonValueKind.Object)
                foreach (var property in node.EnumerateObject()) CheckPaths(property.Value);
        }
        CheckPaths(Read(package));
        Assert.Equal(Cli("player.glm", 0, "--renderer", "rend2", "--game", "mb2"),
            tools.ModelReport(id, renderer: "Rend2", cancellation: token));
        Assert.Contains("Choose", Assert.Throws<McpException>(() =>
            tools.ModelReport(id, renderer: "wrong", cancellation: token)).Message);
        var binary = Cli("player.glm",0,"--binary-only");
        Assert.Equal(binary, tools.ModelReport(id,true, cancellation: token));
        Assert.Empty(Read(binary).GetProperty("issues").EnumerateArray());
        var broken = Cli("broken.glm",1);
        Assert.Equal(broken, tools.ModelReport(Find("broken.glm"), cancellation: token));
        var error = Assert.Single(Read(broken).GetProperty("issues").EnumerateArray());
        Assert.Equal("glm.invalid",error.GetProperty("code").GetString());
        Assert.Equal(148,error.GetProperty("offset").GetInt32());
        Assert.Equal("error",error.GetProperty("severity").GetString());
        string store = WriteText("profiles.json", JsonSerializer.Serialize(new[] { _profile }));
        using var incomplete = new StringWriter();
        Assert.Equal(2, CommandLine.Run(["--model-report", _profile.Id.ToString(), "player.glm"], incomplete, store));
        Assert.Contains("Incomplete model profile", incomplete.ToString());
        File.AppendAllText(path,"changed");
        Assert.Throws<McpException>(() => tools.InspectModel(id,page:page, cancellation: token));
    }
}
