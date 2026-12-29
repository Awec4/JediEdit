using JediEdit.Rendering;
using JediEdit.Services.Preview;

namespace JediEdit.Tests;

public sealed class PreviewSessionTests
{
    private sealed class RecordingBackend : IGraphicsBackend
    {
        public string Name => "Recording";
        public string? Warning { get; set; }
        public List<PreviewFrame> Frames { get; } = [];
        public int Releases { get; private set; }
        public bool Unavailable { get; init; }
        public bool FailDraw { get; init; }

        public void Initialize()
        {
            if (Unavailable) throw new InvalidOperationException("Device unavailable");
        }

        public void Draw(in PreviewFrame frame)
        {
            if (FailDraw) throw new InvalidOperationException("Drawing failed");
            Frames.Add(frame);
        }

        public void Dispose() => Releases++;
    }

    [Fact]
    public void BackendWarningLeavesTheSessionAvailableForTheNextFrame()
    {
        var session = new PreviewSession(PrototypeMesh.Create());
        var backend = new RecordingBackend { Warning = "Glow buffer unavailable." };
        string? status = null;
        session.StatusChanged += message => status = message;
        session.Open(backend);
        session.Render(320, 240);
        Assert.Contains("Glow buffer unavailable", status);
        backend.Warning = null;
        session.Render(640, 480);
        Assert.Equal("Backend  Recording   ·   640 × 480 px", status);
        Assert.Equal(2, backend.Frames.Count);
        Assert.Equal(0, backend.Releases);
        session.Close();
    }

    [Fact]
    public void TexturedFrameSurvivesBackendReplacementAndShapeChanges()
    {
        var session = new PreviewSession(PrototypeMesh.Create());
        var pass = new PreparedPass(new(2, "image", TextureAddress.ClampToEdge, TextureUsage.SrgbColor),
            new(1, 1, new byte[] { 255, 0, 0, 255 }), null);
        var surface = new PreparedMaterial(VisibleFaces.Both, new[] { pass });
        session.SetPreview(surface, PreviewShape.Plane, true);
        var backend = new RecordingBackend();
        session.Open(backend);
        session.Render(800, 600);
        var frame = Assert.Single(backend.Frames);
        Assert.Equal(VisibleFaces.Both, frame.Material.Faces);
        Assert.Equal(PreviewSupport.Approximate, frame.Material.GameShading);
        Assert.Same(surface, frame.Material.Surface);
        Assert.Equal(6, frame.Vertices.Length);
        session.DeviceLost();
        var next = new RecordingBackend();
        session.Open(next);
        session.Render(800, 600);
        Assert.Equal(frame, Assert.Single(next.Frames));
        session.SelectTarget(GameRenderer.Vulkan);
        session.SetPreview(surface, PreviewShape.Cube, false);
        session.Render(800, 600);
        Assert.Same(surface, next.Frames[1].Material.Surface);
        Assert.Equal(VisibleFaces.Both, next.Frames[1].Material.Faces);
        Assert.Equal(36, next.Frames[1].Vertices.Length);
        Assert.Equal(GameRenderer.Vulkan, next.Frames[1].Material.Target);
        session.Close();
    }

    [Fact]
    public void ShaderOnModelUsesMeshWindingAndKeepsTheMaterialClock()
    {
        var scene = ModelPreviewScene.Create(Md3Reader.Read(Md3ReaderTests.Fixture(), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        var session = new PreviewSession(PrototypeMesh.Create());
        var backend = new RecordingBackend();
        var surface = new PreparedMaterial(VisibleFaces.Front, default);
        session.Open(backend);
        session.SetSample(TimeSpan.FromSeconds(2), System.Numerics.Matrix4x4.CreateRotationY(.5f));
        session.SetPreview(surface, scene.Vertices);
        session.Render(800, 600);
        var frame = Assert.Single(backend.Frames);
        Assert.Equal(scene.Vertices, frame.Vertices);
        Assert.Null(frame.Material.Surface);
        Assert.Equal(new MaterialBatch(0, scene.Vertices.Length, surface), Assert.Single(frame.Material.Batches.ToArray()));
        Assert.Equal(TimeSpan.FromSeconds(2), frame.SampleTime);
        Assert.NotEqual(System.Numerics.Matrix4x4.Identity, frame.ModelTransform);
        session.Close();
    }

    [Fact]
    public void TargetSwitchChangesMaterialOnlyAndKeepsBackendIdentity()
    {
        var session = new PreviewSession(PrototypeMesh.Create());
        var backend = new RecordingBackend();
        string? status = null;
        session.StatusChanged += message => status = message;
        session.Camera.Orbit(31, 7);
        session.Camera.Pan(10, -12, 480);
        session.Camera.Zoom(2);
        session.SetSample(TimeSpan.FromSeconds(2), System.Numerics.Matrix4x4.CreateRotationY(1.5f));
        session.Open(backend);
        session.Render(640, 480);
        var original = Assert.Single(backend.Frames);
        Assert.Equal(GameRenderer.Classic, original.Material.Target);
        Assert.Equal(TimeSpan.FromSeconds(2), original.SampleTime);
        Assert.Equal(System.Numerics.Matrix4x4.CreateRotationY(1.5f), original.ModelTransform);
        session.TargetChanged += () => session.Render(640, 480);

        foreach (var target in new[] { GameRenderer.Rend2, GameRenderer.Vulkan, GameRenderer.Classic })
        {
            session.SelectTarget(target);
            session.SelectTarget(target);
            var frame = backend.Frames[^1];
            Assert.Equal(original with { Material = original.Material with { Target = target } }, frame);
            Assert.Equal(PreviewSupport.Unsupported, frame.Material.GameShading);
            Assert.Equal("Backend  Recording   ·   640 × 480 px", status);
        }

        Assert.Equal(4, backend.Frames.Count);
        Assert.Equal(0, backend.Releases);
        session.Close();
    }

    [Fact]
    public void TargetSurvivesDeviceLossAndCannotBeSetToUnknownValue()
    {
        var session = new PreviewSession(PrototypeMesh.Create());
        session.Open(new RecordingBackend());
        session.SelectTarget(GameRenderer.Rend2);
        session.DeviceLost();
        Assert.Throws<ArgumentOutOfRangeException>(() => session.SelectTarget((GameRenderer)100));
        var replacement = new RecordingBackend();
        session.Open(replacement);
        session.Render(640, 480);
        Assert.Equal(GameRenderer.Rend2, Assert.Single(replacement.Frames).Material.Target);
        session.Close();
    }

    [Fact]
    public void RecordsCrystalSceneAndCameraSnapshotsAcrossResize()
    {
        var mesh = PrototypeMesh.Create();
        var session = new PreviewSession(mesh);
        var backend = new RecordingBackend();
        session.Open(backend);
        session.Render(0, 480);
        session.Render(640, 0);
        session.Render(640, 480);
        var frame = Assert.Single(backend.Frames);
        Assert.Equal((640, 480), (frame.Width, frame.Height));
        Assert.Equal(session.Camera.ViewProjection(640f / 480), frame.ViewProjection);
        Assert.Equal(mesh, frame.Vertices.ToArray());
        Assert.Null(frame.Material.Surface);
        Assert.Equal(VisibleFaces.Front, frame.Material.Faces);

        session.Camera.Orbit(50, -20);
        session.Render(800, 400);
        var second = backend.Frames[1];
        Assert.NotEqual(frame.ViewProjection, second.ViewProjection);
        Assert.Equal(session.Camera.ViewProjection(2), second.ViewProjection);
        Assert.Equal(frame.Vertices, second.Vertices);
        session.Close();
        session.Close();
        session.Render(640, 480);
        Assert.Equal(2, backend.Frames.Count);
        Assert.Equal(1, backend.Releases);
    }

    [Theory]
    [InlineData(true, "Device unavailable")]
    [InlineData(false, "Drawing failed")]
    public void FailureReleasesResourcesAndAllowsRetry(bool unavailable, string reason)
    {
        var session = new PreviewSession(PrototypeMesh.Create());
        var failed = new RecordingBackend { Unavailable = unavailable, FailDraw = !unavailable };
        string? status = null;
        session.StatusChanged += message => status = message;
        session.Open(failed);
        session.Render(100, 100);
        Assert.Contains(reason, status);
        Assert.Equal(1, failed.Releases);
        var replacement = new RecordingBackend();
        session.Open(replacement);
        session.Render(100, 100);
        Assert.Single(replacement.Frames);
        Assert.Contains(replacement.Name, status);
        session.Close();
        Assert.Equal(1, failed.Releases);
        Assert.Equal(1, replacement.Releases);
    }

    [Fact]
    public void ContextLossPreservesSceneWithoutCallingDeadDevice()
    {
        var session = new PreviewSession(PrototypeMesh.Create());
        var first = new RecordingBackend();
        session.Open(first);
        session.Camera.Zoom(2);
        session.Render(640, 480);
        session.DeviceLost();
        session.Render(640, 480);
        session.Close();
        Assert.Equal(0, first.Releases);
        var next = new RecordingBackend();
        session.Open(next);
        session.Render(640, 480);
        Assert.Equal(Assert.Single(first.Frames), Assert.Single(next.Frames));
        session.Close();
    }
}
