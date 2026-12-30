using SoftEngine.Core.Editing;
using SoftEngine.Core.Geometry;
using SoftEngine.Core.Modeling;
using SoftEngine.Core.Picking;
using SoftEngine.Core.Scenes;
using System.Globalization;
using System.Numerics;

namespace SoftEngine.Core.Gizmos;

public sealed class ModalTransform
{
    private IMesh[] _targets = [];
    private TransformState[] _starts = [];

    private EditSession? _session;
    private EditMesh? _cage;
    private Matrix4x4 _toWorld;
    private Matrix4x4 _toLocal;

    private Ray _ray;
    private string _typed = string.Empty;
    private Vector3? _along;
    private Vector3 _moved;
    private Vector3 _stretched = Vector3.One;

    private Vector3 _origin;
    private Vector3 _normal;
    private Ray _grabRay;

    private Vector3 _grabPoint;
    private float _grabRadius;
    private float _grabScale = 1f;

    private float _turned;

    /// <summary>The mesh being moved, or the one whose vertices are; the first of several.</summary>
    public IMesh? Target { get; private set; }

    /// <summary>The number typed so far, which stands in for the cursor; empty while it is in charge.</summary>
    public string Typed => _typed;

    public GizmoMode Mode { get; private set; } = GizmoMode.Off;

    public GizmoAxis Axis { get; private set; } = GizmoAxis.None;

    public bool IsActive => Mode != GizmoMode.Off && Target is not null;

    public GizmoSnap Snap { get; set; } = new();

    public bool Begin(Scene scene, IMesh target, GizmoMode mode, int pixelX, int pixelY) =>
        Begin(scene, [target], mode, pixelX, pixelY);

    /// <summary>Takes several meshes together, turning and scaling them about their middle.</summary>
    public bool Begin(Scene scene, IReadOnlyList<IMesh> targets, GizmoMode mode, int pixelX, int pixelY)
    {
        ArgumentNullException.ThrowIfNull(scene, nameof(scene));
        ArgumentNullException.ThrowIfNull(targets, nameof(targets));

        Cancel();

        if (targets.Count == 0)
        {
            return false;
        }

        ArgumentNullException.ThrowIfNull(targets[0], nameof(targets));

        var pivot = Vector3.Zero;

        foreach (var target in targets)
        {
            pivot += target.WorldMatrix.Translation / targets.Count;
        }

        if (!Grab(scene, pivot, mode, pixelX, pixelY))
        {
            return false;
        }

        _targets = [.. targets];
        _starts = Array.ConvertAll(_targets, TransformState.Of);
        Target = _targets[0];

        return true;
    }

    /// <summary>
    /// Takes the selected vertices of a mesh in Edit Mode. Given a direction, a move keeps to it
    /// until an axis is asked for: an extrusion goes the way its faces point.
    /// </summary>
    public bool Begin(Scene scene, EditSession session, GizmoMode mode, int pixelX, int pixelY, Vector3? along = null)
    {
        ArgumentNullException.ThrowIfNull(scene, nameof(scene));
        ArgumentNullException.ThrowIfNull(session, nameof(session));

        Cancel();

        if (session.Selection.IsEmpty ||
            !Matrix4x4.Invert(session.WorldMatrix, out _toLocal) ||
            !Grab(scene, session.Pivot, mode, pixelX, pixelY))
        {
            return false;
        }

        session.Begin();

        _session = session;
        _cage = session.Cage;
        _toWorld = session.WorldMatrix;
        _along = along is { } direction && direction.LengthSquared() > 1e-12f ? Vector3.Normalize(direction) : null;
        Target = session.Mesh;

        return true;
    }

    private bool Grab(Scene scene, Vector3 pivot, GizmoMode mode, int pixelX, int pixelY)
    {
        if (mode == GizmoMode.Off)
        {
            return false;
        }

        _origin = pivot;
        _normal = GizmoMath.ViewDirection(scene);
        _grabRay = ScenePicker.RayThrough(scene, pixelX + 0.5f, pixelY + 0.5f);

        if (!GizmoMath.PlanePoint(_grabRay, _origin, _normal, out _grabPoint, out _))
        {
            return false;
        }

        _ray = _grabRay;
        _grabRadius = (_grabPoint - _origin).Length();
        _grabScale = TransformGizmo.HandleScale(scene, _origin);

        Mode = mode;
        Axis = GizmoAxis.None;

        return true;
    }

    /// <summary>
    /// Takes a character of a number: how far, how many degrees or how many times. A minus sign
    /// anywhere turns the number round. Says whether it was one it could use.
    /// </summary>
    public bool Type(char character)
    {
        if (!IsActive)
        {
            return false;
        }

        if (character == '-')
        {
            _typed = _typed.StartsWith('-') ? _typed[1..] : "-" + _typed;
        }
        else if (char.IsAsciiDigit(character) || (character == '.' && !_typed.Contains('.')))
        {
            _typed += character;
        }
        else
        {
            return false;
        }

        Solve();
        return true;
    }

    public void Backspace()
    {
        if (IsActive && _typed.Length > 0)
        {
            _typed = _typed[..^1];
            Solve();
        }
    }

    private float? Number =>
        float.TryParse(_typed, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && float.IsFinite(number)
            ? number
            : null;

    public void Constrain(GizmoAxis axis)
    {
        if (!IsActive)
        {
            return;
        }

        Axis = Axis == axis ? GizmoAxis.None : axis;
    }

    public void Update(Scene scene, int pixelX, int pixelY)
    {
        ArgumentNullException.ThrowIfNull(scene, nameof(scene));

        if (!IsActive)
        {
            return;
        }

        _ray = ScenePicker.RayThrough(scene, pixelX + 0.5f, pixelY + 0.5f);

        Solve();
    }

    private void Solve()
    {
        switch (Mode)
        {
            case GizmoMode.Translate:
                Translate(_ray);
                break;

            case GizmoMode.Scale:
                Scale(_ray);
                break;

            case GizmoMode.Rotate:
                Rotate(_ray);
                break;

            default:
                break;
        }
    }

    private void Translate(in Ray ray)
    {
        Vector3? line = Axis != GizmoAxis.None ? TransformGizmo.Direction(Axis) : _along;
        Vector3 delta;

        if (Number is { } typed)
        {
            // A distance with no axis to it goes along X.
            delta = (line ?? Vector3.UnitX) * typed;
        }
        else if (line is { } direction)
        {
            if (!GizmoMath.ClosestOnAxis(_grabRay, _origin, direction, out var from) ||
                !GizmoMath.ClosestOnAxis(ray, _origin, direction, out var to))
            {
                return;
            }

            delta = direction * (to - from);

            if (Snap.Enabled)
            {
                // Only the constrained coordinate snaps; rounding the other two would move the
                // object off the axis it is locked to.
                var start = Axis == GizmoAxis.None ? 0f : Vector3.Dot(_origin, direction);

                delta = direction * (Snap.Round(start + Vector3.Dot(delta, direction), Snap.TranslateStep) - start);
            }
        }
        else
        {
            if (!GizmoMath.PlanePoint(ray, _origin, _normal, out var point, out _))
            {
                return;
            }

            delta = point - _grabPoint;

            if (Snap.Enabled)
            {
                var landing = _origin + delta;

                delta = new Vector3(
                    Snap.Round(landing.X, Snap.TranslateStep),
                    Snap.Round(landing.Y, Snap.TranslateStep),
                    Snap.Round(landing.Z, Snap.TranslateStep)) - _origin;
            }
        }

        _moved = delta;

        MoveVertices(at => at + delta);

        for (var i = 0; i < _targets.Length; i++)
        {
            _targets[i].Position = _starts[i].Position + GizmoMath.ToLocal(_targets[i], delta);
        }
    }

    private void Scale(in Ray ray)
    {
        var typed = Number;
        var factor = typed ?? 1f;

        if (typed is null)
        {
            if (!GizmoMath.PlanePoint(ray, _origin, _normal, out var point, out _))
            {
                return;
            }

            factor = MathF.Max(1f + (((point - _origin).Length() - _grabRadius) / _grabScale), 0.01f);
        }

        // One mesh lands on a round scale of its own; several, or vertices, share a round factor.
        var alone = _targets.Length == 1 && typed is null;
        var shared = alone || typed is not null ? factor : Stretch(1f, factor);

        _stretched = Axis switch
        {
            GizmoAxis.X => new Vector3(shared, 1f, 1f),
            GizmoAxis.Y => new Vector3(1f, shared, 1f),
            GizmoAxis.Z => new Vector3(1f, 1f, shared),
            _ => new Vector3(shared),
        };

        var stretch = _stretched;
        var origin = _origin;

        MoveVertices(at => origin + ((at - origin) * stretch));

        for (var i = 0; i < _targets.Length; i++)
        {
            var start = _starts[i].Scale;

            float One(float value) => alone ? Stretch(value, factor) : value * shared;

            _targets[i].Scale = Axis switch
            {
                GizmoAxis.X => new Vector3(One(start.X), start.Y, start.Z),
                GizmoAxis.Y => new Vector3(start.X, One(start.Y), start.Z),
                GizmoAxis.Z => new Vector3(start.X, start.Y, One(start.Z)),
                _ => new Vector3(One(start.X), One(start.Y), One(start.Z)),
            };

            Carry(i, offset => offset * stretch);
        }
    }

    private void Rotate(in Ray ray)
    {
        // About the view axis until X, Y or Z names a world axis instead. Either way the angle is
        // the one the cursor has swept around the object since the grab, so constraining half way
        // through re-reads the same gesture rather than jumping.
        var axis = Axis == GizmoAxis.None ? _normal : TransformGizmo.Direction(Axis);

        float delta;

        if (Number is { } degrees)
        {
            delta = degrees * MathF.PI / 180f;
        }
        else
        {
            if (!AngleAround(_grabRay, axis, out var from) || !AngleAround(ray, axis, out var to))
            {
                return;
            }

            delta = GizmoMath.Wrap(to - from);

            if (Snap.Enabled)
            {
                delta = Snap.Round(delta, Snap.RotateStep);
            }
        }

        _turned = delta;

        var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), delta);
        var origin = _origin;

        MoveVertices(at => origin + Vector3.Transform(at - origin, turn));

        for (var i = 0; i < _targets.Length; i++)
        {
            // Composed as quaternions and read back as Euler angles: an Euler triple can only turn
            // about its own three axes, and the view axis is almost never one of them.
            var local = GizmoMath.ToLocal(_targets[i], axis);

            if (local.LengthSquared() < 1e-12f)
            {
                continue;
            }

            var start = new Math.Rotation3D(_starts[i].Pitch, _starts[i].Yaw, _starts[i].Roll).ToQuaternion();
            var localTurn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(local), delta);

            _targets[i].Rotation = Math.Rotation3D.FromQuaternion(Quaternion.Concatenate(start, localTurn));

            Carry(i, offset => Vector3.Transform(offset, turn));
        }
    }

    /// <summary>Moves one of several meshes about the middle of them all. One on its own is that middle.</summary>
    private void Carry(int index, Func<Vector3, Vector3> about)
    {
        if (_targets.Length < 2)
        {
            return;
        }

        var target = _targets[index];

        target.Position = _starts[index].Position;

        var offset = target.WorldMatrix.Translation - _origin;

        target.Position = _starts[index].Position + GizmoMath.ToLocal(target, about(offset) - offset);
    }

    private void MoveVertices(Func<Vector3, Vector3> move)
    {
        if (_session is not { } session || _cage is not { } cage)
        {
            return;
        }

        var vertices = (Vector3[])cage.Vertices.Clone();

        foreach (var v in session.Selection.Vertices)
        {
            vertices[v] = Vector3.Transform(move(Vector3.Transform(vertices[v], _toWorld)), _toLocal);
        }

        session.Put(new MeshEdit(cage.WithVertices(vertices), session.Selection));
    }

    private bool AngleAround(in Ray ray, Vector3 axis, out float angle)
    {
        angle = 0f;

        if (!GizmoMath.PlanePoint(ray, _origin, axis, out var point, out _))
        {
            return false;
        }

        var offset = point - _origin;

        if (offset.LengthSquared() < 1e-12f)
        {
            return false;
        }

        angle = GizmoMath.Angle(offset, axis);
        return true;
    }

    private float Stretch(float start, float factor)
    {
        var scaled = start * factor;
        var snapped = Snap.Round(scaled, Snap.ScaleStep);

        if (snapped != 0f)
        {
            return snapped;
        }

        return scaled < 0f ? -Snap.ScaleStep : Snap.ScaleStep;
    }

    /// <summary>Keeps the result. An edit made of more than the move, such as an extrusion, names itself.</summary>
    public IEditCommand? Confirm(string? name = null)
    {
        var verb = name ?? Mode switch
        {
            GizmoMode.Scale => "Scale",
            GizmoMode.Rotate => "Rotate",
            _ => "Move",
        };

        var edit = _session is { } session
            ? session.Confirm(name ?? $"{verb} {session.Selection.Mode}")
            : CompositeEdit.Combine(
                [.. _targets.Select((target, i) => TransformEdit.Between(target, _starts[i], verb))],
                $"{verb} {_targets.Length} Objects");

        Reset();

        return edit;
    }

    public void Cancel()
    {
        _session?.Cancel();

        for (var i = 0; i < _targets.Length; i++)
        {
            _starts[i].ApplyTo(_targets[i]);
        }

        Reset();
    }

    public string Describe()
    {
        if (Target is not { } target)
        {
            return string.Empty;
        }

        var along = Axis != GizmoAxis.None ? Axis.ToString() : _along is null ? "view" : "normal";
        var typed = _typed.Length > 0 ? $"   [{_typed}]" : string.Empty;
        var alone = _targets.Length == 1;

        return Mode switch
        {
            GizmoMode.Scale => $"Scale along {along}: {Show(alone ? target.Scale : _stretched)}{typed}",
            GizmoMode.Rotate => $"Rotate about {along}: {_turned * 180f / MathF.PI:0.#}°{typed}",
            _ => $"Move along {along}: {Show(alone ? target.Position : _moved)}{typed}",
        };

        static string Show(Vector3 value) => $"({value.X:0.###}, {value.Y:0.###}, {value.Z:0.###})";
    }

    private void Reset()
    {
        Target = null;
        Mode = GizmoMode.Off;
        Axis = GizmoAxis.None;

        _targets = [];
        _starts = [];
        _session = null;
        _cage = null;
        _along = null;
        _typed = string.Empty;
        _turned = 0f;
        _moved = Vector3.Zero;
        _stretched = Vector3.One;
    }
}
