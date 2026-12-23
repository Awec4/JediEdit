using System;
using System.Numerics;

namespace JediEdit.Rendering;

public sealed class OrbitCamera
{
    private const float FieldOfView = MathF.PI / 4;
    private float _yaw, _pitch;
    private Vector3 _target;

    public OrbitCamera() => Reset();

    public float Distance { get; private set; }

    public void Reset()
    {
        _yaw = 0.35f;
        _pitch = 0.3f;
        Distance = 5;
        _target = Vector3.Zero;
    }

    private Quaternion Rotation => Quaternion.CreateFromYawPitchRoll(_yaw, -_pitch, 0);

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

    public Matrix4x4 ViewProjection(float aspect)
    {
        var eye = _target + Vector3.Transform(Vector3.UnitZ, Rotation) * Distance;
        var view = Matrix4x4.CreateLookAt(eye, _target, Vector3.UnitY);
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, aspect, 0.05f, 100);
        // Convert System.Numerics depth [0,w] to OpenGL clip depth [-w,w].
        projection.M33 = 2 * projection.M33 - projection.M34;
        projection.M43 *= 2;
        return view * projection;
    }
}
