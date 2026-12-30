using SoftEngine.Core.Geometry;
using SoftEngine.Core.Gizmos;
using SoftEngine.WinForms.Cameras;
using System.ComponentModel;
using System.Numerics;

namespace SoftEngine.WinForms;

public partial class Panel3D
{
    #region Input

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) switch
    {
        Keys.W or Keys.A or Keys.S or Keys.D or Keys.Q or Keys.E => true,
        Keys.Up or Keys.Down or Keys.Left or Keys.Right => true,
        Keys.X or Keys.Y or Keys.Z or Keys.G or Keys.R or Keys.Delete => true,
        Keys.NumPad0 or Keys.NumPad1 or Keys.NumPad2 or Keys.NumPad3 or Keys.NumPad4 => true,
        Keys.NumPad5 or Keys.NumPad6 or Keys.NumPad7 or Keys.NumPad8 or Keys.NumPad9 => true,
        Keys.Home or Keys.Decimal or Keys.PageUp or Keys.PageDown => true,
        _ => base.IsInputKey(keyData),
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (IsToolRunning)
        {
            HandleTransformKey(e.KeyCode);
            e.Handled = true;
            return;
        }

        if (e.KeyCode == Keys.Escape)
        {
            if (EditSession is null)
            {
                ClearSelectedPixel();
                ClearPick();
            }

            return;
        }

        if (HandleEditKey(e.KeyCode, e.Shift, e.Control, e.Alt))
        {
            e.Handled = true;
            return;
        }

        if (e.KeyCode == Keys.Home)
        {
            ZoomActualSize();
            e.Handled = true;
            return;
        }

        // In Edit Mode the letters belong to the modelling tools, and the camera to the mouse.
        if (EditSession is not null && e.KeyCode is >= Keys.A and <= Keys.Z)
        {
            return;
        }

        if (HandleViewKey(e.KeyCode, e.Shift, e.Control))
        {
            e.Handled = true;
            return;
        }

        if (CameraMotion.IsMovementKey(e.KeyCode) && _heldKeys.Add(e.KeyCode))
        {
            _moveTimer.Enabled = true;
            e.Handled = true;
        }
    }

    private bool HandleEditKey(Keys key, bool shift, bool control, bool alt)
    {
        if (control || alt)
        {
            return false;
        }

        if (key == Keys.A && shift)
        {
            RequestAdd();
            return true;
        }

        if (shift || Scene is null)
        {
            return false;
        }

        var mode = key switch
        {
            Keys.G => GizmoMode.Translate,
            Keys.R => GizmoMode.Rotate,
            Keys.S => GizmoMode.Scale,
            _ => GizmoMode.Off,
        };

        if (EditSession is { } session)
        {
            return mode != GizmoMode.Off && BeginTransform(session, mode);
        }

        if (_selected.Count == 0)
        {
            return false;
        }

        if (key is Keys.X or Keys.Delete)
        {
            DeleteRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        return mode != GizmoMode.Off && BeginTransform(mode);
    }

    public event EventHandler<Point>? AddRequested;

    public event EventHandler? DeleteRequested;

    private void RequestAdd()
    {
        _heldKeys.Clear();
        _moveTimer.Enabled = false;

        var location = PointToClient(Cursor.Position);

        if (!ClientRectangle.Contains(location))
        {
            location = new Point(ClientSize.Width / 2, ClientSize.Height / 2);
        }

        AddRequested?.Invoke(this, PointToScreen(location));
    }

    #region Modal transform

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ModalTransform? Transform { get; set; }

    private void HandleTransformKey(Keys key)
    {
        switch (key)
        {
            case Keys.Escape:
                FinishRunningTool(keep: false);
                return;

            case Keys.Return:
            case Keys.Space:
                FinishRunningTool(keep: true);
                return;

            case Keys.Up when _cutting:
            case Keys.PageUp when _cutting:
                TurnTool(+1);
                return;

            case Keys.Down when _cutting:
            case Keys.PageDown when _cutting:
                TurnTool(-1);
                return;

            case Keys.X:
            case Keys.Y:
            case Keys.Z:
                Transform?.Constrain(key switch
                {
                    Keys.X => GizmoAxis.X,
                    Keys.Y => GizmoAxis.Y,
                    _ => GizmoAxis.Z,
                });

                UpdateTransform();
                return;

            default:
                return;
        }
    }

    private void UpdateTransform()
    {
        if (Transform is not { IsActive: true } transform || Scene is not { } scene)
        {
            return;
        }

        var pixel = CursorSamplePixel();
        transform.Update(scene, pixel.X, pixel.Y);

        GizmoChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    public void CancelTransform()
    {
        if (IsToolRunning)
        {
            FinishRunningTool(keep: false);
        }
    }

    private void TurnTool(int notches)
    {
        _tool?.Turn(notches);
        AfterEdit();
    }

    private void EndTransform()
    {
        _pendingEdit = null;
        _pendingName = null;

        SuspendCameraGestures(false);

        GizmoChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    private Point CursorSamplePixel()
    {
        var location = PointToClient(Cursor.Position);

        if (!ClientRectangle.Contains(location))
        {
            location = new Point(ClientSize.Width / 2, ClientSize.Height / 2);
        }

        return ToSamplePixel(location);
    }

    #endregion

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);

        if (_heldKeys.Remove(e.KeyCode) && _heldKeys.Count == 0)
        {
            _moveTimer.Enabled = false;
        }
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);

        CancelTransform();

        _heldKeys.Clear();
        _moveTimer.Enabled = false;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);

        Focus();
        _mouseDownAt = e.Location;
        _mouseDragged = false;

        if (_box != BoxSelect.Off)
        {
            if (e.Button == MouseButtons.Left && _box == BoxSelect.Armed)
            {
                _box = BoxSelect.Dragging;
                _boxFrom = e.Location;
                _boxTo = e.Location;
            }
            else
            {
                _endedTransform = true;
                EndBoxSelect();
            }

            return;
        }

        if (IsToolRunning)
        {
            _endedTransform = true;
            FinishRunningTool(keep: e.Button == MouseButtons.Left);
            return;
        }

        if (e.Button == MouseButtons.Left && Gizmo is { IsActive: true } gizmo && Scene is { } scene)
        {
            var pixel = ToSamplePixel(e.Location);

            if (gizmo.Begin(scene, pixel.X, pixel.Y))
            {
                SuspendCameraGestures(true);
                Invalidate();
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (Math.Abs(e.X - _mouseDownAt.X) > ArcBallCamera.DragThreshold ||
            Math.Abs(e.Y - _mouseDownAt.Y) > ArcBallCamera.DragThreshold)
        {
            _mouseDragged = true;
        }

        if (Transform is { IsActive: true })
        {
            UpdateTransform();
            return;
        }

        if (_tool is not null)
        {
            FollowTool(e.Location);
            return;
        }

        if (_box != BoxSelect.Off)
        {
            _boxTo = e.Location;
            Invalidate();
            return;
        }

        if (Gizmo is not { IsActive: true } gizmo || Scene is not { } scene)
        {
            return;
        }

        var pixel = ToSamplePixel(e.Location);

        if (gizmo.IsDragging)
        {
            gizmo.Drag(scene, pixel.X, pixel.Y);
            GizmoChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
            return;
        }

        var before = gizmo.HoveredAxis;
        gizmo.Hover(scene, pixel.X, pixel.Y);

        if (gizmo.HoveredAxis != before)
        {
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);

        if (_endedTransform)
        {
            _endedTransform = false;
            return;
        }

        if (_box == BoxSelect.Dragging && e.Button == MouseButtons.Left)
        {
            SelectBox(Box, remove: ModifierKeys.HasFlag(Keys.Control));
            EndBoxSelect();
            return;
        }

        if (e.Button == MouseButtons.Left && Gizmo is { IsDragging: true } gizmo)
        {
            History?.Push(gizmo.End());

            SuspendCameraGestures(false);

            GizmoChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
            return;
        }

        if (e.Button != MouseButtons.Left || _mouseDragged)
        {
            return;
        }

        if (EditSession is not null)
        {
            // The release after a double-click's second press belongs to the loop it chose.
            if (_doubleClicked)
            {
                _doubleClicked = false;
                return;
            }

            EditClick(e.Location, ModifierKeys.HasFlag(Keys.Shift), ModifierKeys.HasFlag(Keys.Alt));
            return;
        }

        SelectPixel(ToBufferPixel(e.Location), ModifierKeys.HasFlag(Keys.Shift));
    }

    private bool _doubleClicked;

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);

        if (e.Button == MouseButtons.Left && EditSession is not null && !IsToolRunning && !_endedTransform)
        {
            _doubleClicked = true;
            EditClick(e.Location, ModifierKeys.HasFlag(Keys.Shift), loop: true);
        }
    }

    private Point ToSamplePixel(Point client) => SampleOf(ToBufferPixel(client));

    private void SuspendCameraGestures(bool suspended)
    {
        if (ArcBall is { } camera)
        {
            camera.GesturesSuspended = suspended;
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);

        if (e is HandledMouseEventArgs handled)
        {
            handled.Handled = true;
        }

        if (_cutting)
        {
            TurnTool(Math.Sign(e.Delta));
            return;
        }

        // In fractions of a notch as they come: a touchpad or a free wheel sends many small ones,
        // and saving them up to a whole one makes it stick and then jump.
        Dolly(e.Delta / (float)SystemInformation.MouseWheelScrollDelta * SpeedModifier(), e.Location);
    }

    private static float SpeedModifier() =>
        CameraMotion.SpeedModifier(ModifierKeys.HasFlag(Keys.Shift), ModifierKeys.HasFlag(Keys.Control));

    private void MoveCamera(object? sender, EventArgs e)
    {
        if (Scene?.Camera is not { } camera || _heldKeys.Count == 0)
        {
            return;
        }

        var direction = CameraMotion.FlyDirection(_heldKeys);

        if (direction == Vector3.Zero)
        {
            return;
        }

        var speed = CameraMotion.FlySpeed(CameraDistance, SpeedModifier());

        var step = Vector3.Normalize(direction) * speed;

        if (ArcBall is { } orbiting)
        {
            orbiting.Fly(step);
        }
        else
        {
            var position = camera.Position;
            camera.Position = CameraMotion.ClampToPivot(position + step, position);
        }

        ZoomChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    #endregion

    #region View orientation

    public const float RotationStep = 15f * MathF.PI / 180f;

    private ArcBallCamera? ArcBall => Scene?.Camera as ArcBallCamera;

    public void LookAlong(AxisView view)
    {
        if (ArcBall is not { } camera)
        {
            return;
        }

        camera.LookAlong(view);
        Invalidate();
    }

    public void FlipView()
    {
        if (ArcBall is not { } camera)
        {
            return;
        }

        camera.FlipView();
        Invalidate();
    }

    public void RotateAroundWorldAxis(Vector3 axis, float radians)
    {
        if (ArcBall is not { } camera)
        {
            return;
        }

        camera.RotateAroundWorldAxis(axis, radians);
        Invalidate();
    }

    public void RotateInView(Vector3 axis, float radians)
    {
        if (ArcBall is not { } camera)
        {
            return;
        }

        camera.RotateInView(axis, radians);
        Invalidate();
    }

    /// <summary>Centres on the picked mesh, or on everything, which is also what the mouse then turns about.</summary>
    public void FrameSelected()
    {
        if (ArcBall is not { } camera || Scene?.World is not { } world)
        {
            return;
        }

        IReadOnlyList<IMesh> meshes = _selected.Count > 0 ? _selected : [.. world.Meshes.Where(mesh => mesh.Visible)];

        var low = new Vector3(float.PositiveInfinity);
        var high = new Vector3(float.NegativeInfinity);

        void Include(IEnumerable<Vector3> vertices, Matrix4x4 matrix)
        {
            foreach (var vertex in vertices)
            {
                var at = Vector3.Transform(vertex, matrix);
                low = Vector3.Min(low, at);
                high = Vector3.Max(high, at);
            }
        }

        if (EditSession is { Selection.IsEmpty: false } session)
        {
            Include(session.Selection.Vertices.Select(v => session.Cage.Vertices[v]), session.WorldMatrix);
        }
        else
        {
            foreach (var mesh in meshes)
            {
                Include(mesh.Vertices, mesh.WorldMatrix);
            }
        }

        if (!(low.X <= high.X))
        {
            return;
        }

        // One vertex has no size to fit; keep the distance and only centre on it.
        var radius = Vector3.Distance(low, high) / 2f;
        camera.Frame((low + high) / 2f, radius > 0f ? radius : camera.Distance * MathF.Sin(camera.FieldOfView / 2f) / 1.1f);
        ZoomChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    private bool HandleViewKey(Keys key, bool shift, bool control)
    {
        if (ArcBall is null)
        {
            return false;
        }

        switch (key)
        {
            case Keys.NumPad1: LookAlong(control ? AxisView.Back : AxisView.Front); return true;
            case Keys.NumPad3: LookAlong(control ? AxisView.Left : AxisView.Right); return true;
            case Keys.NumPad7: LookAlong(control ? AxisView.Bottom : AxisView.Top); return true;
            case Keys.NumPad9: FlipView(); return true;
            case Keys.Decimal: FrameSelected(); return true;
            case Keys.NumPad5: ToggleParallelView(); return true;

            case Keys.NumPad4: RotateAroundWorldAxis(Vector3.UnitY, RotationStep); return true;
            case Keys.NumPad6: RotateAroundWorldAxis(Vector3.UnitY, -RotationStep); return true;
            case Keys.NumPad8: RotateInView(Vector3.UnitX, RotationStep); return true;
            case Keys.NumPad2: RotateInView(Vector3.UnitX, -RotationStep); return true;
        }

        if (control)
        {
            return false;
        }

        var step = shift ? -RotationStep : RotationStep;

        switch (key)
        {
            case Keys.X: RotateAroundWorldAxis(Vector3.UnitX, step); return true;
            case Keys.Y: RotateAroundWorldAxis(Vector3.UnitY, step); return true;
            case Keys.Z: RotateAroundWorldAxis(Vector3.UnitZ, step); return true;
            default: return false;
        }
    }

    #endregion

}
