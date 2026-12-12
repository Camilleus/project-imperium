using System;
using Godot;

namespace Imperium.Prototypes.Diorama;

public enum ViewLevel
{
    Strategic,
    Regional,
    Local,
}

/// <summary>One continuous orbit camera. Pitch follows zoom distance; the presentation level is derived from distance, never a separate mode.</summary>
public partial class CameraRig : Node3D
{
    public const float StrategicFrom = 110f;
    public const float LocalBelow = 38f;

    private Camera3D _camera = null!;
    private Vector3 _target;
    private float _yaw = Mathf.DegToRad(-24f);
    private float _distance = 160f;
    private float _targetDistance = 160f;
    private Func<float, float, float> _height = (_, _) => 0f;

    public float Distance => _distance;

    public ViewLevel Level => _distance > StrategicFrom ? ViewLevel.Strategic : _distance < LocalBelow ? ViewLevel.Local : ViewLevel.Regional;

    public Camera3D Camera => _camera;

    public void Init(Func<float, float, float> height, Godot.Environment env, CameraAttributes attrs)
    {
        _height = height;
        _camera = new Camera3D { Fov = 34f, Near = 0.5f, Far = 900f, Environment = env, Attributes = attrs, Current = true };
        AddChild(_camera);
    }

    public void Set(Vector3 target, float distance, float yawDegrees)
    {
        _target = target;
        _distance = _targetDistance = distance;
        _yaw = Mathf.DegToRad(yawDegrees);
        Apply();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } mb)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp)
            {
                _targetDistance = Mathf.Max(12f, _targetDistance * 0.9f);
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown)
            {
                _targetDistance = Mathf.Min(260f, _targetDistance * 1.1f);
            }
        }
        else if (e is InputEventMouseMotion mm)
        {
            if (mm.ButtonMask.HasFlag(MouseButtonMask.Middle) || mm.ButtonMask.HasFlag(MouseButtonMask.Right))
            {
                if (Input.IsKeyPressed(Key.Shift))
                {
                    _yaw -= mm.Relative.X * 0.005f;
                }
                else
                {
                    Vector3 right = new(Mathf.Cos(_yaw), 0, -Mathf.Sin(_yaw));
                    Vector3 fwd = new(Mathf.Sin(_yaw), 0, Mathf.Cos(_yaw));
                    float k = _distance * 0.0016f;
                    _target += (-right * mm.Relative.X + -fwd * mm.Relative.Y) * k;
                }
            }
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        Vector2 move = Input.GetVector("ui_left", "ui_right", "ui_up", "ui_down");
        if (move != Vector2.Zero)
        {
            Vector3 right = new(Mathf.Cos(_yaw), 0, -Mathf.Sin(_yaw));
            Vector3 fwd = new(Mathf.Sin(_yaw), 0, Mathf.Cos(_yaw));
            _target += (right * move.X + fwd * move.Y) * _distance * 0.8f * dt;
        }

        if (Input.IsKeyPressed(Key.Q))
        {
            _yaw += dt;
        }

        if (Input.IsKeyPressed(Key.E))
        {
            _yaw -= dt;
        }

        _distance = Mathf.Lerp(_distance, _targetDistance, 1f - Mathf.Exp(-10f * dt));
        Apply();
    }

    private void Apply()
    {
        _target.X = Mathf.Clamp(_target.X, -TerrainModel.Half, TerrainModel.Half);
        _target.Z = Mathf.Clamp(_target.Z, -TerrainModel.Half, TerrainModel.Half);
        _target.Y = Mathf.Lerp(_target.Y, _height(_target.X, _target.Z), 0.15f);

        float zoom = Mathf.SmoothStep(14f, 190f, _distance);
        float pitch = Mathf.DegToRad(Mathf.Lerp(30f, 58f, zoom));
        Vector3 dir = new(Mathf.Sin(_yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(_yaw) * Mathf.Cos(pitch));
        Vector3 pos = _target + dir * _distance;
        _camera.GlobalPosition = pos;
        _camera.LookAt(_target, Vector3.Up);
    }
}
