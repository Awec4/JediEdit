using System.IO.Compression;
using System.Numerics;
using System.Security.Cryptography;
using JediEdit.Models.Preview;
using JediEdit.Rendering;
using JediEdit.Services;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed partial class AssetAuthoringTests
{
    [Fact]
    public async Task RenameKeepsLegacyModelPaddingAndMemberIdentity()
    {
        byte[] bytes = [.. ModelFixtures.TwoLevels(), 0, 1];
        Pack("legacy.pk3", ("old.glm", bytes));
        var member = Assert.Single(_profile.ArchiveMembers);
        var reconstructed = new Models.Game.AssetMember(member.Source, member.Stamp, member.Name,
            member.Size, member.Index, member.Crc, member.AddOrder);
        Assert.NotNull(member.CompressedSize);
        Assert.Equal(member, reconstructed);
        Assert.Equal(member.GetHashCode(), reconstructed.GetHashCode());
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        browser.RenameOrMove("new.glm");
        string path = Path.Combine(_dir, "copy.pk3");
        await browser.SaveAsync(path, Token);
        using var zip = ZipFile.OpenRead(path);
        using var stream = zip.GetEntry("new.glm")!.Open();
        using var output = new MemoryStream();
        stream.CopyTo(output);
        Assert.Equal(bytes, output.ToArray());
    }

    [Fact]
    public void PositionPreviewChecksAllIndicesAndEditsHandleExtremeFiniteComponents()
    {
        var edit = new GlmPositionEdit("a.glm", ModelFixtures.TwoLevels(), Token);
        foreach (int surface in new[] { -1, 2, 3 })
            Assert.Throws<InvalidOperationException>(() => ModelPreviewScene.CreatePositionPreview(edit.Mesh, null, surface, [0]));
        Assert.Throws<InvalidOperationException>(() => ModelPreviewScene.CreatePositionPreview(edit.Mesh, null, 0,
            [.. Enumerable.Repeat(0, 64), 3]));
        edit.SetNormal(0, [0], new(0, 1e-30f, 0));
        edit.Move(0, [0], new(1e30f, 0, 0));
        var vertex = edit.Mesh.Surfaces[0].Vertices[0];
        Assert.Equal(Vector3.UnitY, vertex.Normal);
        Assert.Equal(1e30f, vertex.Position.X);
    }

    private sealed class CancelAfterCopy(CancellationTokenSource source) : IProgress<ArchiveProgress>
    {
        public void Report(ArchiveProgress progress)
        {
            if (progress.BytesTotal > 0 && progress.BytesDone == progress.BytesTotal) source.Cancel();
        }
    }

    [Fact]
    public async Task VerifiedPlayerBuildChecksEveryPayloadBeforePublishAndSupportsRetry()
    {
        const string path = "models/players/hero/model.glm";
        byte[] model = ModelFixtures.TwoLevels();
        byte[] other = Enumerable.Range(0, 65537).Select(i => (byte)(i % 251)).ToArray();
        string source = Pack("base.pk3", (path, model), ("misc/other.bin", other), ("misc/empty.bin", []));
        byte[] original = File.ReadAllBytes(source);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        var row = browser.Selected = browser.Rows.Single(r => r.GamePath == path);
        var editor = await browser.EditPositionsAsync(Token);
        editor.Move(Vector3.UnitZ);
        editor.Stage();
        var payload = Assert.IsType<ModelReplacement>(row.Change!.Payload);
        string target = Path.Combine(_dir, "hero.pk3");
        Assert.Empty(browser.Review(target).Problems);
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => browser.SaveAsync(target, canceled.Token,
            new CancelAfterCopy(canceled)));
        Assert.False(File.Exists(target));
        Assert.True(browser.CanUndoAsset);
        Assert.Same(payload, row.Change!.Payload);

        await browser.SaveAsync(target, Token);
        Assert.False(browser.HasChanges);
        Assert.Equal(original, File.ReadAllBytes(source));
        using var archive = ZipFile.OpenRead(target);
        Assert.Equal(3, archive.Entries.Count);
        Assert.Equal(payload.Bytes, Read(0));
        Assert.Equal(other, Read(1));
        Assert.Empty(Read(2));
        Assert.Equal(Vector3.UnitZ, GlmReader.Read(Read(0), Token).Surfaces[0].Vertices[0].Position);
        SaveService.VerifiedMember[] members = archive.Entries.Select((e, i) =>
            new SaveService.VerifiedMember(e.FullName, e.Length, Convert.ToHexString(SHA256.HashData(Read(i))), i == 0)).ToArray();
        SaveService.VerifyModelArchive(target, members, Token);
        members[1] = members[1] with { Sha256 = members[2].Sha256 };
        Assert.Throws<InvalidDataException>(() => SaveService.VerifyModelArchive(target, members, Token));

        byte[] Read(int index)
        {
            using var stream = archive.Entries[index].Open();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        }
    }

    [Fact]
    public async Task PlayerBuildRejectsInvalidLowerLevelAndChangedSourceWithoutLosingEdits()
    {
        var model = ModelFixtures.TwoLevels();
        string source = Pack("hero.pk3", ("models/players/hero/model.glm", model));
        byte[] original = File.ReadAllBytes(source);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        var row = browser.Selected!;
        int first = BitConverter.ToInt32(model, 148);
        int second = first + BitConverter.ToInt32(model, first);
        BitConverter.GetBytes(int.MaxValue).CopyTo(model, second + 4);
        string input = WriteText("bad.glm", "");
        File.WriteAllBytes(input, model);
        await browser.ReplaceAsync(input, Token);
        string target = Path.Combine(_dir, "new.pk3");
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, Token));
        Assert.Contains("LOD 1", error.Message);
        Assert.False(File.Exists(target));
        Assert.NotNull(row.Change);
        Assert.Equal(original, File.ReadAllBytes(source));
        browser.UndoAsset();
        var editor = await browser.EditPositionsAsync(Token);
        editor.Move(Vector3.UnitX);
        editor.Stage();
        File.SetLastWriteTimeUtc(source, DateTime.UtcNow.AddDays(-1));
        await Assert.ThrowsAsync<IOException>(() => browser.SaveAsync(target, Token));
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);
        Assert.Equal(original, File.ReadAllBytes(source));
    }

    [Fact]
    public async Task DuplicateArchiveNamesMustBeResolvedBeforePublishingPlayerEdits()
    {
        Pack("source.pk3", ("models/players/test/model.glm", ModelFixtures.TwoLevels()), ("a", [1]), ("A", [2]));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        browser.Selected = browser.Rows.Single(r => r.GamePath.EndsWith(".glm"));
        var editor = await browser.EditPositionsAsync(Token);
        editor.Move(Vector3.UnitX);
        editor.Stage();
        string target = Path.Combine(_dir, "player.pk3");
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, Token));
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "A");
        browser.RenameOrMove("other");
        await browser.SaveAsync(target, Token);
        using var output = ZipFile.OpenRead(target);
        Assert.Equal(1, output.GetEntry("a")!.Open().ReadByte());
        Assert.Equal(2, output.GetEntry("other")!.Open().ReadByte());
    }

    [Fact]
    public async Task ForeheadSeamEditsAffectOnlyTheChosenNormalAndUvAndPreserveTangentHandedness()
    {
        byte[] model = GlmReaderTests.Fixture(first: "forehead", second: "seam");
        var mesh = GlmReader.Read(model, Token);
        var surface = mesh.Surfaces[1];
        Assert.Equal(mesh.Surfaces[0].Vertices[0], surface.Vertices[0]);
        Pack("head.pk3", ("models/head.glm", model));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        var editor = await browser.EditPositionsAsync(Token);
        editor.Surface = 1;
        var originalTangent = Tangent(editor.Preview!);
        editor.Normal = "0 3 4";
        editor.SetNormal();
        editor.Uv = "0.125 0.25";
        editor.SetUv();
        editor.Stage();
        string target = Path.Combine(_dir, "head-new.pk3");
        await browser.SaveAsync(target, Token);
        using var zip = ZipFile.OpenRead(target);
        using var stream = zip.Entries.Single().Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var bytes = buffer.ToArray();
        var reopened = ModelValidation.ReadMesh("head.glm", bytes, 0, Token);
        var changed = reopened.Surfaces[1];
        Assert.Equal(new Vector3(0, .6f, .8f), changed.Vertices[0].Normal);
        Assert.Equal(new Vector2(.125f, .25f), changed.TextureCoordinates[0]);
        Assert.Equal(mesh.Surfaces[0].Vertices[0], reopened.Surfaces[0].Vertices[0]);
        int start = surface.VertexOffset;
        Array.Copy(model, start, bytes, start, 12);
        int uv = start + surface.Vertices.Length * 32;
        Array.Copy(model, uv, bytes, uv, 8);
        Assert.Equal(model, bytes);
        var tangent = Tangent(ModelPreviewScene.CreatePositionPreview(reopened, null, 1, [0]));
        Assert.Equal(originalTangent.W, tangent.W);
        Assert.True(Vector4.Dot(originalTangent, tangent) > 1f);

        static Vector4 Tangent(ModelPreviewScene scene)
        {
            var space = new TangentSpace(scene.Vertices.Span);
            space.Update(scene.Vertices.Span);
            return space.Tangents[scene.Surfaces.Single(s => s.Index == 1).First];
        }
    }

    [Fact]
    public async Task ShoulderUsesNormalizedPaletteWeightsInPoseAndHistoryRestoresExactBytes()
    {
        byte[] model = GlmReaderTests.Fixture(second: "shoulder");
        Pack("arm.pk3", ("models/arm.glm", model));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        var row = browser.Selected!;
        var editor = await browser.EditPositionsAsync(Token);
        editor.Surface = 1;
        editor.Weights = "7=3 0=1";
        editor.SetWeights();
        editor.SelectedBone = 3;
        Assert.Equal(7, editor.HeatBone);
        var surface = editor.Preview!.GlmMesh!.Surfaces[1];
        Assert.Equal([767, 256], surface.Weights[0].Select(w => (int)Math.Round(w.Weight * 1023)));
        Assert.Equal(1, surface.Weights[0].Sum(w => w.Weight), 6);
        var bones = Enumerable.Repeat(Matrix4x4.Identity, 8).ToArray();
        bones[7] = Matrix4x4.CreateTranslation(4, 0, 0);
        Assert.Equal(4f * 767 / 1023, SkeletalPose.Skin(surface, 0, bones).Position.X, 5);
        editor.Weights = "2=1";
        Assert.Throws<InvalidOperationException>(editor.SetWeights);
        editor.Weights = "7=0 0=0";
        Assert.Throws<InvalidOperationException>(editor.SetWeights);
        editor.Stage();
        byte[] Read() => SaveService.ReadMember(row.Member, row.Change?.Payload, AssetResolver.MaxAssetBytes, Token);
        var staged = Read();
        Assert.Equal(surface.Weights[0].ToArray(), GlmReader.Read(staged, Token).Surfaces[1].Weights[0].ToArray());
        Array.Copy(model, surface.VertexOffset + 24, staged, surface.VertexOffset + 24, 8);
        Assert.Equal(model, staged);
        browser.UndoAsset();
        Assert.Equal(model, Read());
        browser.RedoAsset();
        Assert.NotNull(row.Change);
    }
}
