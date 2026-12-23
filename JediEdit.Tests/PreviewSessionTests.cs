using JediEdit.Rendering;

namespace JediEdit.Tests;

public sealed class PreviewSessionTests
{
    private sealed class RecordingBackend : IGraphicsBackend
    {
        public string Name => "Recording";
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
        Assert.True(frame.Material.DepthTest);
        Assert.True(frame.Material.CullBackFaces);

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
