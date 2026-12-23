using System;
using System.Numerics;

namespace JediEdit.Rendering;

public readonly record struct PreviewVertex(Vector3 Position, Vector3 Color);

public readonly record struct PreviewMaterial(bool DepthTest, bool CullBackFaces);

/// <summary>Triangle list with System.Numerics clip depth [0,w]. Sizes are physical pixels.</summary>
public readonly record struct PreviewFrame(
    int Width, int Height, Matrix4x4 ViewProjection, Vector4 Background,
    ReadOnlyMemory<PreviewVertex> Vertices, PreviewMaterial Material);

public interface IGraphicsBackend : IDisposable
{
    string Name { get; }
    void Initialize();
    void Draw(in PreviewFrame frame);
}

/// <summary>The surface calls these methods while its device is current.</summary>
public sealed class PreviewSession
{
    private readonly ReadOnlyMemory<PreviewVertex> _vertices;
    private IGraphicsBackend? _backend;

    public PreviewSession(ReadOnlyMemory<PreviewVertex> vertices) => _vertices = vertices;

    public OrbitCamera Camera { get; } = new();
    public event Action<string>? StatusChanged;

    public void Open(IGraphicsBackend backend)
    {
        Close();
        _backend = backend;
        try
        {
            backend.Initialize();
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    public void Render(int width, int height)
    {
        if (_backend == null || width < 1 || height < 1) return;

        var frame = new PreviewFrame(width, height, Camera.ViewProjection((float)width / height),
            new Vector4(0.045f, 0.065f, 0.105f, 1), _vertices, new PreviewMaterial(true, true));
        try
        {
            _backend.Draw(frame);
        }
        catch (Exception ex)
        {
            Fail(ex);
            return;
        }

        StatusChanged?.Invoke($"{_backend.Name}   ·   {width} × {height} px");
    }

    private void Fail(Exception ex)
    {
        Close();
        StatusChanged?.Invoke($"Preview unavailable. {ex.Message}");
    }

    public void Close()
    {
        var backend = _backend;
        _backend = null;
        backend?.Dispose();
    }

    public void DeviceLost()
    {
        // The destroyed context already owned the resources. No device calls are legal here.
        _backend = null;
        StatusChanged?.Invoke("Graphics context lost. Waiting for recovery.");
    }
}
