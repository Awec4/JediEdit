using System;
using System.Numerics;

namespace JediEdit.Rendering;

public sealed class OrbitCamera
{
    private const float FieldOfView = MathF.PI / 4;
    private float _yaw, _pitch;
    private Vector3 _target;
    internal const float StartDistance = 5;

    public OrbitCamera() => Reset();

    public float Distance { get; private set; }

    /// <summary>Keeps a square in view when the window is narrower than high, instead of cutting off its sides.</summary>
    public bool FitWidth { get; set; }

    public void Reset(bool vehicle = false)
    {
        _yaw = vehicle ? 0.92f : 0.35f;
        _pitch = vehicle ? 0.57f : 0.3f;
        Distance = vehicle ? 4.35f : StartDistance;
        _target = Vector3.Zero;
    }

    private Quaternion Rotation => Quaternion.CreateFromYawPitchRoll(_yaw, -_pitch, 0);

    internal void SetAngles(float yaw, float pitch)
    {
        if (!float.IsFinite(yaw) || !float.IsFinite(pitch) || Math.Abs(pitch) > 90)
            throw new ArgumentException("Expected finite angles and pitch between -90 and 90 degrees.");
        _yaw = (yaw % 360) * (MathF.PI / 180);
        _pitch = pitch * (MathF.PI / 180);
    }

    public void Orbit(float dx, float dy)
    {
        _yaw = MathF.IEEERemainder(_yaw - dx * 0.01f, MathF.Tau);
        _pitch = Math.Clamp(_pitch + dy * 0.01f, -1.55f, 1.55f);
    }

    public void Pan(float dx, float dy, float height)
    {
        float scale = 2 * Distance * MathF.Tan(FieldOfView / 2) / Math.Max(1, height);
        _target += Vector3.Transform(new Vector3(-dx, dy, 0) * scale, Rotation);
    }

    public void Zoom(float steps) =>
        Distance = Math.Clamp(Distance * MathF.Pow(0.86f, steps), 1.6f, 30);

    public Vector3 Right => Vector3.Transform(Vector3.UnitX, Rotation);
    public Vector3 Up => Vector3.Transform(Vector3.UnitY, Rotation);
    public Vector3 Forward => -Vector3.Transform(Vector3.UnitZ, Rotation);

    /// <summary>Half the width of the view at distance 1.</summary>
    internal float HalfWidth(float aspect) => aspect * HalfHeight(aspect);

    internal float HalfHeight(float aspect) => MathF.Tan(FieldOfView / 2) / (FitWidth ? Math.Min(1, aspect) : 1);

    public Vector3 Eye => _target + Vector3.Transform(Vector3.UnitZ, Rotation) * Distance;

    public Matrix4x4 ViewProjection(float aspect)
    {
        var view = Matrix4x4.CreateLookAt(Eye, _target, Up);
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(
            FitWidth ? 2 * MathF.Atan(HalfHeight(aspect)) : FieldOfView, aspect, 0.05f, 100);
        return view * projection;
    }
}
