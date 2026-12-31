using System;
using System.Numerics;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

public readonly record struct PreviewVertex(Vector3 Position, Vector3 Color, Vector2 UV = default, float Alpha = 1,
    Vector3 Normal = default);

public enum GameRenderer
{
    Classic,
    Rend2,
    Vulkan
}

public enum PreviewSupport
{
    Unsupported,
    Approximate,
    Verified
}

public readonly record struct PreviewMaterial(GameRenderer Target, PreparedMaterial? Surface = null,
    VisibleFaces GeometryFaces = VisibleFaces.Front, ReadOnlyMemory<MaterialBatch> Batches = default)
{
    public VisibleFaces Faces => Surface?.Faces ?? GeometryFaces;
    /// <summary>Every material that later frames can use, when the batches change from frame to frame.</summary>
    public ReadOnlyMemory<PreparedMaterial> Library { get; init; }
    internal bool HasNormalMaps => Any(static pass => pass.Lighting?.Normal != null);
    internal bool IsLit => Any(static pass => pass.Lighting != null);

    private bool Any(Func<PreparedPass, bool> condition)
    {
        if (Surface != null) return AnyPass(Surface);
        foreach (var batch in Batches.Span)
            if (AnyPass(batch.Material)) return true;
        return false;

        bool AnyPass(PreparedMaterial material)
        {
            foreach (var pass in material.Passes.Span)
                if (condition(pass)) return true;
            return false;
        }
    }

    public PreviewSupport GameShading => Surface == null && Batches.IsEmpty ? PreviewSupport.Unsupported : PreviewSupport.Approximate;
}

/// <summary>Triangle list with System.Numerics clip depth [0,w]. Sizes are physical pixels.</summary>
public readonly record struct PreviewFrame(
    int Width, int Height, Matrix4x4 ViewProjection, Vector4 Background,
    ReadOnlyMemory<PreviewVertex> Vertices, PreviewMaterial Material,
    TimeSpan SampleTime, Matrix4x4 ModelTransform)
{
    public PreviewDrawing Drawing { get; init; }
    public Vector3 Eye { get; init; }
    /// <summary>Points from the scene to the light. It stays still while the model turns.</summary>
    public Vector3 Light { get; init; }
    /// <summary>One per vertex when a material has normal maps, otherwise empty.</summary>
    public ReadOnlyMemory<Vector4> Tangents { get; init; }
}

public interface IGraphicsBackend : IDisposable
{
    string Name { get; }
    string? Warning => null;
    void Initialize();
    void Draw(in PreviewFrame frame);
}

/// <summary>The surface calls these methods while its device is current.</summary>
public sealed partial class PreviewSession
{
    private ReadOnlyMemory<PreviewVertex> _vertices;
    private PreparedMaterial? _surface;
    private PreviewShape? _shape;
    private bool _tile;
    private IGraphicsBackend? _backend;
    internal bool IsOpen => _backend != null;

    public PreviewSession(ReadOnlyMemory<PreviewVertex> vertices) => _vertices = _mesh = vertices;

    public OrbitCamera Camera { get; } = new();
    public TimeSpan SampleTime { get; private set; }
    public Matrix4x4 ModelTransform { get; private set; } = Matrix4x4.Identity;

    public void SetSample(TimeSpan time, Matrix4x4 transform)
    {
        if (SampleTime != time) _geometryDirty = true;
        SampleTime = time;
        ModelTransform = transform;
    }

    // Shared corners come from the first pose and stay the same for the others.
    private ReadOnlyMemory<PreviewVertex> _mesh;
    private TangentSpace? _tangentSpace;
    private bool _tangentsCurrent;

    // Close to the light in the model vertex colours, so switching renderers compares only the materials.
    public const double DefaultLightYaw = -27, DefaultLightPitch = 53;
    public Vector3 Light { get; private set; } = Direction(DefaultLightYaw, DefaultLightPitch);

    public void SetLight(double yaw, double pitch) => Light = Direction(yaw, pitch);

    private static Vector3 Direction(double yaw, double pitch)
    {
        var (sinYaw, cosYaw) = Math.SinCos(yaw * Math.PI / 180);
        var (sin, cos) = Math.SinCos(pitch * Math.PI / 180);
        return new((float)(sinYaw * cos), (float)sin, (float)(cosYaw * cos));
    }

    internal void SetPose(ReadOnlyMemory<PreviewVertex> vertices)
    {
        _vertices = vertices;
        _geometryDirty = true;
        _tangentsCurrent = false;
    }

    private void SetMesh(ReadOnlyMemory<PreviewVertex> vertices)
    {
        if (!vertices.Equals(_mesh)) _tangentSpace = null;
        _mesh = _vertices = vertices;
        _geometryDirty = true;
        _tangentsCurrent = false;
    }

    private ReadOnlyMemory<Vector4> Tangents()
    {
        if (!Material.HasNormalMaps) return default;
        _tangentSpace ??= new(_mesh.Span);
        if (!_tangentsCurrent) _tangentSpace.Update(Geometry.Span);
        _tangentsCurrent = true;
        return _tangentSpace.Tangents;
    }

    public GameRenderer Target { get; private set; } = GameRenderer.Classic;
    private VisibleFaces _geometryFaces = VisibleFaces.Front;
    private ReadOnlyMemory<MaterialBatch> _batches;
    public PreviewMaterial Material => new(Target, _surface, _geometryFaces, _batches);

    internal void SetBatches(ReadOnlyMemory<MaterialBatch> batches)
    {
        _batches = batches;
        _geometryDirty = true;
        _tangentsCurrent = false;
    }

    public void SetModel(ReadOnlyMemory<PreviewVertex> vertices, bool resetCamera = true,
        ReadOnlyMemory<MaterialBatch> batches = default)
    {
        _weights = [];
        _checker = null;
        _batches = batches;
        _combined = null;
        _effect = null;
        Camera.FitWidth = false;
        SetMesh(vertices);
        _surface = null;
        _shape = null;
        _geometryFaces = VisibleFaces.Both;
        SetSample(TimeSpan.Zero, Matrix4x4.Identity);
        if (resetCamera) Camera.Reset();
    }

    private bool _synthetic;
    public void SetPreview(PreparedMaterial surface, PreviewShape shape, bool tile, bool synthetic = false)
    {
        _weights = [];
        _checker = null;
        _combined = null;
        _batches = default;
        _effect = null;
        Camera.FitWidth = false;
        if (shape != _shape || tile != _tile || synthetic != _synthetic)
            SetMesh(PreviewGeometry.Create(shape, tile, synthetic));
        _synthetic = synthetic;
        _shape = shape;
        _tile = tile;
        _geometryDirty = true;
        _tangentsCurrent = false;
        _surface = surface;
    }

    public void SetPreview(PreparedMaterial surface, ReadOnlyMemory<PreviewVertex> vertices)
    {
        // Mesh batches use clockwise winding. Generated shapes use the opposite winding.
        var time = SampleTime;
        var transform = ModelTransform;
        SetModel(vertices, false, new MaterialBatch[] { new(0, vertices.Length, surface) });
        SetSample(time, transform);
    }

    private EffectScene? _effect;

    /// <summary>Draws an effect instead of a mesh. The scene builds new triangles for every frame.</summary>
    public void SetEffect(EffectScene effect)
    {
        _combined = null;
        _effect = effect;
        Camera.FitWidth = true;
        _surface = null;
        _shape = null;
        _batches = default;
    }

    private CombinedFrame? _combined;
    internal void SetModelEffects(ModelEffects? effects, MotionPlayback? motion = null) =>
        _combined = effects == null && motion == null ? null : new(effects ?? new(0, null, null), motion);
    internal void SampleEffects(TimeSpan time, Matrix4x4? placement, Matrix4x4? mount = null)
    {
        _combined?.Sample(time, placement, mount);
    }

    public event Action? TargetChanged;
    public event Action<string>? StatusChanged;

    public void SelectTarget(GameRenderer target)
    {
        if (!Enum.IsDefined(target)) throw new ArgumentOutOfRangeException(nameof(target));
        if (Target == target) return;
        Target = target;
        TargetChanged?.Invoke();
    }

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

    internal TriangleHit? Pick(Vector2 ndc, float aspect) =>
        TriangleHit.Pick(Geometry.Span, ModelTransform * Camera.ViewProjection(aspect),
            ndc, Material.Faces, !_batches.IsEmpty, _batches);

    internal PreviewFrame BuildFrame(int width, int height)
    {
        float aspect = (float)width / height;
        var (vertices, material) = (Geometry, Material);
        if (_effect != null)
        {
            (vertices, var batches) = _effect.Build(SampleTime, Camera, aspect);
            material = new(Target, Batches: batches) { Library = _effect.Library };
        }

        var frame = new PreviewFrame(width, height, Camera.ViewProjection(aspect),
            Drawing.Glow == GlowDisplay.Mask ? new Vector4(0, 0, 0, 1) : Background,
            vertices, material, SampleTime, ModelTransform)
            { Drawing = Drawing, Eye = Camera.Eye, Light = Light, Tangents = _effect == null ? Tangents() : default };
        return _combined?.Build(frame, Camera, aspect) ?? frame;
    }

    public void Render(int width, int height)
    {
        if (_backend == null || width < 1 || height < 1) return;
        try
        {
            _backend.Draw(BuildFrame(width, height));
        }
        catch (Exception ex)
        {
            Fail(ex);
            return;
        }

        string warning = _backend.Warning is { } message ? $"   ·   {message}" : string.Empty;
        if (_effect is { IsIncomplete: true } || _combined?.Incomplete == true)
            warning += "   ·   Too much to draw. Some copies are left out.";
        StatusChanged?.Invoke($"Backend  {_backend.Name}   ·   {width} × {height} px{warning}");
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
