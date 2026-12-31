using System;
using System.Numerics;

namespace JediEdit.Rendering;

internal enum ModelView { Perspective, Front, Side, Rear, Top }

public sealed class OrbitCamera
{
    private ModelView _view;
    private (float Yaw, float Pitch, float Distance, Vector3 Target, float Degrees) _perspective;
    internal ModelView View
    {
        get => _view;
        set
        {
            if (value == _view) return;
            if (_view == ModelView.Perspective) _perspective = (_yaw, _pitch, Distance, _target, _degrees);
            _view = value;
            if (value == ModelView.Perspective)
                (_yaw, _pitch, Distance, _target, _degrees) = _perspective;
            else
            {
                // GLM forward is game -Y, display +X after the root rotation.
                _yaw = value switch { ModelView.Front => MathF.PI / 2, ModelView.Rear => -MathF.PI / 2, _ => 0 };
                _pitch = value == ModelView.Top ? MathF.PI / 2 : 0;
            }
        }
    }
    private float _degrees = 45;
    public float FieldOfViewDegrees
    {
        get => _degrees;
        set
        {
            if (!float.IsFinite(value)) return;
            float previous = MathF.Tan(FieldOfView / 2);
            _degrees = Math.Clamp(value, 10, 90);
            // Preserve the framing at the orbit target when changing focal length.
            Distance = Math.Clamp(Distance * previous / MathF.Tan(FieldOfView / 2), 1.6f, 75);
        }
    }
    private float FieldOfView => _degrees * (MathF.PI / 180);

    private float _yaw, _pitch;
    private Vector3 _target;
    internal const float StartDistance = 5;

    public OrbitCamera() => Reset();

    public float Distance { get; private set; }

    /// <summary>Keeps a square in view when the window is narrower than high, instead of cutting off its sides.</summary>
    public bool FitWidth { get; set; }

    public void Reset(bool vehicle = false)
    {
        _degrees = 45;
        if (View == ModelView.Perspective)
        {
            _yaw = vehicle ? 0.92f : 0.35f;
            _pitch = vehicle ? 0.57f : 0.3f;
        }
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
        if (View != ModelView.Perspective) return;
        _yaw = MathF.IEEERemainder(_yaw - dx * 0.01f, MathF.Tau);
        _pitch = Math.Clamp(_pitch + dy * 0.01f, -1.55f, 1.55f);
    }

    public void Pan(float dx, float dy, float height)
    {
        float scale = 2 * Distance * MathF.Tan(FieldOfView / 2) / Math.Max(1, height);
        _target += Vector3.Transform(new Vector3(-dx, dy, 0) * scale, Rotation);
    }

    public void Zoom(float steps) =>
        Distance = Math.Clamp(Distance * MathF.Pow(0.86f, steps), 1.6f, _degrees < 45 ? 75 : 30);

    public Vector3 Right => Vector3.Transform(Vector3.UnitX, Rotation);
    public Vector3 Up => Vector3.Transform(Vector3.UnitY, Rotation);
    public Vector3 Forward => -Vector3.Transform(Vector3.UnitZ, Rotation);

    /// <summary>Half the width of the view at distance 1.</summary>
    internal float HalfWidth(float aspect) => aspect * HalfHeight(aspect);

    internal float HalfHeight(float aspect) => MathF.Tan(FieldOfView / 2) / (FitWidth ? Math.Min(1, aspect) : 1);

    public Vector3 Eye => _target + Vector3.Transform(Vector3.UnitZ, Rotation) * Distance;

    public Matrix4x4 ViewProjection(float aspect)
    {
        if (View != ModelView.Perspective)
        {
            float height = Distance * 2 * HalfHeight(aspect);
            return Matrix4x4.CreateLookAt(_target - 50 * Forward, _target, Up) *
                Matrix4x4.CreateOrthographic(height * aspect, height, .05f, 100);
        }
        var view = Matrix4x4.CreateLookAt(Eye, _target, Up);
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(
            FitWidth ? 2 * MathF.Atan(HalfHeight(aspect)) : FieldOfView, aspect, 0.05f, 100);
        return view * projection;
    }
}
