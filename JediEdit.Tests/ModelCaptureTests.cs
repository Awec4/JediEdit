using System.IO.Compression;
using System.Numerics;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services;
using JediEdit.Views;
using SkiaSharp;

namespace JediEdit.Tests;

public sealed class ModelCaptureTests : TempFolderTests
{
    [Fact]
    public async Task CancelledReplacementAndUnavailableClipboardLeaveExistingImageIntact()
    {
        string path = Path.Combine(_dir, "capture.png");
        byte[] png = OpenGlBackend.Encode(1, 1, [0, 100, 0, 255], null);
        File.WriteAllBytes(path, [42]);
        await MainView.SaveCaptureAsync(path, png, () => Task.FromResult(false));
        await Assert.ThrowsAsync<InvalidOperationException>(() => MainView.CopyCaptureAsync(null, png));
        Assert.Equal(new byte[] { 42 }, File.ReadAllBytes(path));
        await MainView.SaveCaptureAsync(path, png, () => Task.FromResult(true));
        Assert.Equal(png, File.ReadAllBytes(path));
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Fact]
    public void ReadbackFlipsRowsAndKeepsHairCoverageAndAdditiveGlow()
    {
        byte[] black = [0, 0, 0, 255, 0, 32, 64, 255, 200, 80, 20, 255, 64, 0, 0, 255];
        byte[] white = [255, 255, 255, 255, 255, 255, 255, 255, 200, 80, 20, 255, 191, 127, 127, 255];
        using var bitmap = SKBitmap.Decode(OpenGlBackend.Encode(2, 2, black, white));
        Assert.Equal(new SKColor(200, 80, 20), bitmap.GetPixel(0, 0));
        Assert.Equal(new SKColor(128, 0, 0, 128), bitmap.GetPixel(1, 0));
        Assert.Equal(0, bitmap.GetPixel(0, 1).Alpha);
        Assert.Equal(new SKColor(0, 128, 255, 64), bitmap.GetPixel(1, 1));
        using var opaque = SKBitmap.Decode(OpenGlBackend.Encode(2, 2, black, null));
        Assert.Equal(SKColors.Black, opaque.GetPixel(0, 1));
    }

    private const string Model = "models/test/model.glm", Skin = "models/test/model_blue.skin";

    private GameProfile Profile(bool texture = true)
    {
        string path = Path.Combine(_dir, "model.pk3");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            void Add(string name, ReadOnlySpan<byte> data)
            {
                using var output = zip.CreateEntry(name).Open();
                output.Write(data);
            }
            Add(Model, ModelFixtures.Glm("models/test/rig", ModelFixtures.Mesh("body", default)));
            Add("models/test/rig.gla", ModelFixtures.Gla((Quaternion.Identity, default),
                (Quaternion.Identity, Vector3.UnitX)));
            Add(Skin, "body,textures/blue.png\n"u8);
            if (texture) Add("textures/blue.png", OpenGlBackend.Encode(1, 1, [12, 34, 230, 255], null));
        }
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadPk3(profile, path);
        return profile;
    }

    [Fact]
    public async Task CaptureUsesExactPoseAndWinningSkinAtRequestedSize()
    {
        var token = TestContext.Current.CancellationToken;
        var profile = Profile();
        var first = await ModelCapture.PrepareAsync(profile, Model, Skin, 0, 0, 0, token);
        var next = await ModelCapture.PrepareAsync(profile, Model, Skin, 1, 90, 0, token);
        var pixels = OpenGlPreviewSurface.CaptureSize(new(500, 350), 1.5);
        var frame = next.BuildFrame(pixels.Width, pixels.Height);
        Assert.Equal((750, 525), (frame.Width, frame.Height));
        Assert.True(Vector3.Distance(Vector3.UnitX * 5, frame.Eye) < .0001f);
        Assert.True(frame.Vertices.Span[0].Position.Z < first.BuildFrame(750, 525).Vertices.Span[0].Position.Z);
        var image = frame.Material.Batches.Span[0].Material.Passes.Span[0].Image;
        Assert.Equal(new byte[] { 12, 34, 230, 255 }, image.Rgba.ToArray());
    }

    [Theory]
    [InlineData(Skin, -1, "frame")]
    [InlineData(Skin, 2, "frame")]
    [InlineData("missing.skin", 0, "missing.skin")]
    [InlineData(Skin, 0, "blue.png")]
    public async Task MissingInputsAndInvalidFramesCannotProduceAFallback(string skin, int frame, string message)
    {
        var profile = Profile(texture: false);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            ModelCapture.PrepareAsync(profile, Model, skin, frame, 0, 0, TestContext.Current.CancellationToken));
        Assert.Contains(message, error.Message);
    }
}
