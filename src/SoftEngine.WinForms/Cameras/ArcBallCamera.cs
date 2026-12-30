using SoftEngine.Core.Scenes.Cameras;
using SoftEngine.WinForms.Utilities;
using System.Numerics;

namespace SoftEngine.WinForms.Cameras;

/// <summary>A camera turned about a point by the mouse, as on a turntable.</summary>
/// <remarks>
/// Across turns the scene about the world's vertical and down tips it toward the viewer, by the same
/// angle wherever in the window the drag is. A trackball, which turns by where on an imagined sphere
/// the cursor sits, picks up a lean with every circle of the mouse and offers no way to lose it.
/// </remarks>
public sealed class ArcBallCamera : ICamera
{
    private enum Gesture { None, Orbit, Pan, Dolly }

    private const float RadiansPerPixel = 0.4f * MathF.PI / 180f;

    private const float DollyPerPixel = 0.005f;

    /// <summary>How far the mouse may stray during a click before it is a drag.</summary>
    public const int DragThreshold = 3;

    private Point _pressedAt;
    private Point _last;
    private bool _dragging;

    private MouseButtons _buttons;

    private Control _control;

    private Vector3 _position;

    private float _pivotDepth;

    public ArcBallCamera(Control control)
    {
        Rotation = Quaternion.Identity;
        Control = control;
        _control = control;
    }

    public Quaternion Rotation { get; set; }

    public Vector3 Position
    {
        get => _position;
        set
        {
            _position = value;

            _pivotDepth = value.Z;
        }
    }

    public Vector3 Pivot =>
        Vector3.Transform(new Vector3(0, 0, _pivotDepth) - _position, Quaternion.Inverse(Rotation));

    public float FieldOfView { get; set; } = 40f * MathF.PI / 180f;

    public Matrix4x4 ViewMatrix => Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Position);

    public Control Control
    {
        get => _control;
        set
        {
            Control oldControl = _control;

            if (PropertyChangedHelper.ChangeValue(ref _control, value))
            {
                if (oldControl is not null)
                {
                    oldControl.MouseDown -= Control_MouseDown;
                    oldControl.MouseMove -= Control_MouseMove;
                    oldControl.MouseUp -= Control_MouseUp;
                    oldControl.MouseCaptureChanged -= Control_MouseCaptureChanged;
                }

                if (_control is not null)
                {
                    _control.MouseDown += Control_MouseDown;
                    _control.MouseMove += Control_MouseMove;
                    _control.MouseUp += Control_MouseUp;
                    _control.MouseCaptureChanged += Control_MouseCaptureChanged;
                }
            }
        }
    }

    /// <summary>The camera moved under the mouse; what shows its distance or direction is out of date.</summary>
    public event EventHandler? Moved;

    /// <summary>How far the point turned about is from the eye.</summary>
    public float Distance => MathF.Max(CameraMotion.MinCameraDistance, MathF.Abs(_pivotDepth));

    private void Control_MouseDown(object? sender, MouseEventArgs e)
    {
        _buttons |= e.Button;
        Rest(e.Location);
    }

    private void Control_MouseUp(object? sender, MouseEventArgs e)
    {
        _buttons &= ~e.Button;
        Rest(e.Location);
    }

    private void Control_MouseCaptureChanged(object? sender, EventArgs e)
    {
        if (_control.Capture)
        {
            return;
        }

        _buttons &= Control.MouseButtons;
        Rest(_control.PointToClient(Cursor.Position));
    }

    private void Rest(Point location)
    {
        _pressedAt = location;
        _last = location;

        // Letting go of one of two buttons carries on with the other, not with a fresh click.
        _dragging &= _buttons != MouseButtons.None;

        if (!_dragging)
        {
            _control.Cursor = Cursors.Default;
        }
    }

    private static Gesture GestureFor(MouseButtons buttons, Keys modifiers)
    {
        var left = buttons.HasFlag(MouseButtons.Left);
        var right = buttons.HasFlag(MouseButtons.Right);

        if (left && right)
        {
            return Gesture.Dolly;
        }

        if (left || buttons.HasFlag(MouseButtons.Middle))
        {
            return modifiers.HasFlag(Keys.Shift) ? Gesture.Pan
                : modifiers.HasFlag(Keys.Control) ? Gesture.Dolly
                : Gesture.Orbit;
        }

        return right ? Gesture.Pan : Gesture.None;
    }

    public bool GesturesSuspended { get; set; }

    private void Control_MouseMove(object? sender, MouseEventArgs e)
    {
        var gesture = GestureFor(_buttons, Control.ModifierKeys);

        if (GesturesSuspended || gesture == Gesture.None)
        {
            Rest(e.Location);
            return;
        }

        if (!_dragging)
        {
            if (Math.Abs(e.X - _pressedAt.X) <= DragThreshold && Math.Abs(e.Y - _pressedAt.Y) <= DragThreshold)
            {
                return;
            }

            // From here, not from the press: the view would jump by the slack otherwise.
            _dragging = true;
            _last = e.Location;
        }

        // Step by step rather than from where the drag began, so that changing gesture part way,
        // or pushing on past the pole and coming back, picks up from what is on screen.
        var (x, y) = (e.X - _last.X, e.Y - _last.Y);
        _last = e.Location;

        switch (gesture)
        {
            case Gesture.Orbit:
                _control.Cursor = Cursors.NoMove2D;
                Orbit(x, y);
                break;

            case Gesture.Pan:
                _control.Cursor = Cursors.SizeAll;
                Pan(x, y);
                break;

            default:
                _control.Cursor = Cursors.SizeNS;
                DollyTo(Distance * MathF.Exp(y * DollyPerPixel));
                break;
        }

        Moved?.Invoke(this, EventArgs.Empty);
        _control.Invalidate();
    }

    /// <summary>Turns the scene with a drag of so many pixels: across about the world's vertical, down about the screen's horizontal.</summary>
    public void Orbit(float x, float y)
    {
        var up = Vector3.Transform(Vector3.UnitY, Rotation);
        var pitch = y * RadiansPerPixel;

        // A hair of tolerance, or looking straight down could count as upside down.
        var upright = up.Y >= -1e-4f;

        // Stop at straight down and straight up. Past them the scene hangs upside down and the
        // mouse appears to work backwards. A view the keys have leaned over is left free.
        if (upright && MathF.Abs(up.X) < 1e-3f)
        {
            var elevation = MathF.Atan2(up.Z, MathF.Max(up.Y, 0f));
            pitch = Math.Clamp(elevation + pitch, -MathF.PI / 2f, MathF.PI / 2f) - elevation;
        }

        // Upside down, the near side runs the other way about the vertical; follow the cursor still.
        var yaw = (upright ? x : -x) * RadiansPerPixel;

        TurnTo(
            Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch) *
            Rotation *
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw));
    }

    private void TurnTo(Quaternion rotation)
    {
        rotation = Quaternion.Normalize(rotation);

        var pivot = Pivot;

        Rotation = rotation;

        _position = new Vector3(0, 0, _pivotDepth) - Vector3.Transform(pivot, rotation);
    }

    /// <summary>Slides the view so that what is at the pivot's depth stays under the cursor.</summary>
    public void Pan(float x, float y)
    {
        var scale = WorldUnitsPerPixel;

        _position += new Vector3(x * scale, -y * scale, 0f);
    }

    /// <summary>
    /// Moves to a distance from the pivot, keeping a point of the window where it is: the wheel
    /// goes toward what is under the cursor. Without one, straight in.
    /// </summary>
    public void DollyTo(float distance, Point? toward = null)
    {
        var before = Distance;
        distance = MathF.Max(CameraMotion.MinCameraDistance, distance);

        if (toward is { } at)
        {
            var slide = WorldUnitsPerPixel * ((distance / before) - 1f);
            var size = _control.ClientSize;

            _position += new Vector3((at.X - (size.Width / 2f)) * slide, ((size.Height / 2f) - at.Y) * slide, 0f);
        }

        var depth = MathF.CopySign(distance, _pivotDepth);

        _position.Z += depth - _pivotDepth;
        _pivotDepth = depth;
    }

    /// <summary>Flies: sideways and up take the pivot along, forward closes on it and stops short.</summary>
    public void Fly(Vector3 step)
    {
        _position += step with { Z = 0f };

        DollyTo(MathF.Abs(CameraMotion.ClampToPivot(new Vector3(0f, 0f, _pivotDepth + step.Z), new Vector3(0f, 0f, _pivotDepth)).Z));
    }

    /// <summary>Centres the view on a sphere and backs off until it fits, looking the same way.</summary>
    public void Frame(Vector3 center, float radius)
    {
        var size = _control.ClientSize;
        var aspect = Math.Min(1f, size.Width / MathF.Max(1f, size.Height));
        var half = MathF.Atan(MathF.Tan(FieldOfView * 0.5f) * aspect);

        // A pivot at the origin leaves the sign at zero; every world here is framed from negative Z.
        var side = _pivotDepth > 0f ? 1f : -1f;

        _pivotDepth = side * MathF.Max(CameraMotion.MinCameraDistance, radius / MathF.Sin(half) * 1.1f);
        _position = new Vector3(0f, 0f, _pivotDepth) - Vector3.Transform(center, Rotation);
    }

    private float WorldUnitsPerPixel =>
        2f * Distance * MathF.Tan(FieldOfView * 0.5f) / MathF.Max(1f, _control.ClientSize.Height);

    #region Keyed turns

    public void LookAlong(AxisView view) => TurnTo(RotationFor(view));

    public void FlipView() => RotateInView(Vector3.UnitY, MathF.PI);

    public void RotateAroundWorldAxis(Vector3 axis, float radians) =>
        TurnTo(Rotation * Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), radians));

    public void RotateInView(Vector3 axis, float radians) =>
        TurnTo(Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), radians) * Rotation);

    public AxisView? CurrentAxisView
    {
        get
        {
            foreach (var view in Enum.GetValues<AxisView>())
            {
                if (MathF.Abs(Quaternion.Dot(Quaternion.Normalize(Rotation), RotationFor(view))) >= 0.99995f)
                {
                    return view;
                }
            }

            return null;
        }
    }

    public static Quaternion RotationFor(AxisView view) => view switch
    {
        AxisView.Front => Quaternion.Identity,
        AxisView.Back => Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI),
        AxisView.Right => Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 2f),
        AxisView.Left => Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f),
        AxisView.Top => Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f),
        AxisView.Bottom => Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2f),
        _ => Quaternion.Identity,
    };

    #endregion
}
