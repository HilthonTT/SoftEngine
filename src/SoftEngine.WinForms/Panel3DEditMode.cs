using SoftEngine.Core.Editing;
using SoftEngine.Core.Geometry;
using SoftEngine.Core.Gizmos;
using SoftEngine.Core.Modeling;
using SoftEngine.Core.Picking;
using SoftEngine.Core.Scenes.Projections;
using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Numerics;

namespace SoftEngine.WinForms;

public partial class Panel3D
{
    /// <summary>How near the cursor, in window pixels, a vertex or edge has to be to be the one meant.</summary>
    private const float PickRadius = 14f;

    private enum BoxSelect
    {
        Off,

        /// <summary>Asked for; the next press sets the first corner.</summary>
        Armed,

        Dragging,
    }

    private BoxSelect _box;
    private Point _boxFrom;
    private Point _boxTo;

    private ModalMeshTool? _tool;
    private Point _toolFrom;

    // The loop cut follows the cursor from ring to ring.
    private bool _cutting;
    private EdgeKey? _cutAcross;

    /// <summary>What was already done when a transform began, to be undone with it: the copy a duplicate made.</summary>
    private IEditCommand? _pendingEdit;
    private string? _pendingName;

    /// <summary>The mesh open in Edit Mode, or null in Object Mode.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public EditSession? EditSession
    {
        get => RendererSettings.EditSession;
        set
        {
            if (ReferenceEquals(RendererSettings.EditSession, value))
            {
                return;
            }

            CancelTransform();

            RendererSettings.EditSession = value;
            _heldKeys.Clear();
            _moveTimer.Enabled = false;

            EditChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    }

    /// <summary>Edit Mode was entered or left, or what is selected in it changed.</summary>
    public event EventHandler? EditChanged;

    /// <summary>Whether the cursor belongs to a tool: a transform, a box, an inset part way through.</summary>
    public bool IsToolRunning => Transform is { IsActive: true } || _tool is not null || _box != BoxSelect.Off;

    /// <summary>What the running tool is doing and which keys it takes; null when none runs.</summary>
    public string? DescribeTool()
    {
        const string finish = "     LMB · Enter  Confirm     RMB · Esc  Cancel";

        if (Transform is { IsActive: true } transform)
        {
            return $"{transform.Describe()}     X Y Z  Axis     0-9  Type a value{finish}";
        }

        if (_tool is { } tool)
        {
            return _cutting
                ? $"{tool.Describe()}     Move  Choose the ring     Wheel · 0-9  Number of cuts{finish}"
                : $"{tool.Describe()}     Move  Set the size     0-9  Type a value{finish}";
        }

        return _box != BoxSelect.Off ? "Box select: drag a box     Ctrl  Deselect     Esc  Cancel" : null;
    }

    #region Selecting

    public void Select(MeshSelection selection)
    {
        if (EditSession is not { } session)
        {
            return;
        }

        session.Select(selection);
        EditChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    /// <summary>Selects what is under a point of the window.</summary>
    /// <param name="at">The point.</param>
    /// <param name="extend">Adds it, or takes it away if it was selected, rather than starting over.</param>
    /// <param name="loop">Takes the whole loop the edge there belongs to.</param>
    internal void EditClick(Point at, bool extend, bool loop)
    {
        if (EditSession is not { } session || Scene is not { } scene)
        {
            return;
        }

        var pixel = SampleOf(at);
        var point = new Vector2(pixel.X, pixel.Y);
        var radius = PickRadius * _superSampling;
        var through = RendererSettings.EditThroughSurface;
        var cage = session.Cage;
        var selection = session.Selection;
        var mode = selection.Mode;

        if (loop)
        {
            if (EditPicker.Edge(scene, session, point, radius, through) is { } edge)
            {
                var found = mode == SelectMode.Face
                    ? MeshSelection.OfFaces(cage, MeshOperators.EdgeRing(cage, edge).SelectMany(e => cage.Topology.FacesAt(e)))
                    : MeshSelection.OfEdges(cage, MeshOperators.EdgeLoop(cage, edge)).In(cage, mode);

                Select(extend ? Union(cage, selection, found) : found);
            }

            return;
        }

        switch (mode)
        {
            case SelectMode.Vertex:
                Select(MeshSelection.OfVertices(cage, Pick(selection.Vertices, EditPicker.Vertex(scene, session, point, radius, through), extend)));
                break;

            case SelectMode.Edge:
                Select(MeshSelection.OfEdges(cage, Pick(selection.Edges, EditPicker.Edge(scene, session, point, radius, through), extend)));
                break;

            default:
                Select(MeshSelection.OfFaces(cage, Pick(selection.Faces, EditPicker.Face(scene, session, point), extend)));
                break;
        }
    }

    private static HashSet<T> Pick<T>(IReadOnlySet<T> selected, T? found, bool extend)
        where T : struct
    {
        // Missing with Shift held is a slip, not a wish to lose the selection built up so far.
        var next = extend ? new HashSet<T>(selected) : [];

        if (found is { } item && !next.Add(item))
        {
            next.Remove(item);
        }

        return next;
    }

    internal static MeshSelection Union(EditMesh cage, MeshSelection a, MeshSelection b) => a.Mode switch
    {
        SelectMode.Edge => MeshSelection.OfEdges(cage, a.Edges.Union(b.Edges)),
        SelectMode.Face => MeshSelection.OfFaces(cage, a.Faces.Union(b.Faces)),
        _ => MeshSelection.OfVertices(cage, a.Vertices.Union(b.Vertices)),
    };

    private static MeshSelection Without(EditMesh cage, MeshSelection a, MeshSelection b) => a.Mode switch
    {
        SelectMode.Edge => MeshSelection.OfEdges(cage, a.Edges.Except(b.Edges)),
        SelectMode.Face => MeshSelection.OfFaces(cage, a.Faces.Except(b.Faces)),
        _ => MeshSelection.OfVertices(cage, a.Vertices.Except(b.Vertices)),
    };

    /// <summary>Everything connected to what is under the cursor, or to the selection when nothing is.</summary>
    public void SelectLinked(bool underCursor)
    {
        if (EditSession is not { } session || Scene is not { } scene)
        {
            return;
        }

        var seed = session.Selection;

        if (underCursor)
        {
            var pixel = CursorSamplePixel();

            if (EditPicker.Face(scene, session, new Vector2(pixel.X, pixel.Y)) is not { } face)
            {
                return;
            }

            seed = MeshSelection.OfVertices(session.Cage, session.Cage.Faces[face].Vertices);
        }

        var linked = MeshSelection.OfVertices(session.Cage, seed.Vertices).Linked(session.Cage).In(session.Cage, session.Selection.Mode);

        Select(underCursor ? Union(session.Cage, session.Selection, linked) : linked);
    }

    public void BeginBoxSelect()
    {
        if (EditSession is null || IsToolRunning)
        {
            return;
        }

        _box = BoxSelect.Armed;
        Cursor = Cursors.Cross;
        SuspendCameraGestures(true);
        GizmoChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void SelectBox(Rectangle box, bool remove)
    {
        if (EditSession is not { } session || Scene is not { } scene)
        {
            return;
        }

        var low = new Vector2(box.Left, box.Top) * _superSampling;
        var high = new Vector2(box.Right + 1, box.Bottom + 1) * _superSampling;
        var found = EditPicker.Box(scene, session, low, high, RendererSettings.EditThroughSurface);

        Select(remove
            ? Without(session.Cage, session.Selection, found)
            : Union(session.Cage, session.Selection, found));
    }

    private void EndBoxSelect()
    {
        _box = BoxSelect.Off;
        Cursor = Cursors.Default;
        SuspendCameraGestures(false);
        GizmoChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    private Rectangle Box => Rectangle.FromLTRB(
        Math.Min(_boxFrom.X, _boxTo.X), Math.Min(_boxFrom.Y, _boxTo.Y),
        Math.Max(_boxFrom.X, _boxTo.X), Math.Max(_boxFrom.Y, _boxTo.Y));

    private void DrawBoxSelect(Graphics g)
    {
        if (_box != BoxSelect.Dragging)
        {
            return;
        }

        using var fill = new SolidBrush(Color.FromArgb(24, 255, 255, 255));
        using var line = new Pen(Color.White) { DashStyle = DashStyle.Dash };

        g.FillRectangle(fill, Box);
        g.DrawRectangle(line, Box);
    }

    #endregion

    #region Tools

    /// <summary>Runs a tool that needs nothing chosen, as one undoable step.</summary>
    public bool RunTool(string name, Func<EditMesh, MeshSelection, MeshEdit?> tool)
    {
        if (EditSession is not { } session || IsToolRunning)
        {
            return false;
        }

        var edit = session.Run(name, tool);

        History?.Push(edit);
        AfterEdit();

        return edit is not null;
    }

    /// <summary>Makes new geometry and hands it to the cursor to place: an extrusion, a duplicate.</summary>
    public bool RunToolThenMove(string name, Func<EditMesh, MeshSelection, MeshEdit?> tool, bool alongNormal)
    {
        if (EditSession is not { } session || IsToolRunning)
        {
            return false;
        }

        // Read before the tool runs: new walls would weigh in on which way the selection faces.
        var normal = session.Normal;

        session.Begin();

        if (!session.Show(tool) || !BeginTransform(session, GizmoMode.Translate, name, alongNormal ? normal : null))
        {
            session.Cancel();
            return false;
        }

        return true;
    }

    public void BeginInset() => BeginDistanceTool("Inset", MeshOperators.Inset);

    public void BeginBevel() => BeginDistanceTool("Bevel", MeshBevel.Bevel);

    private void BeginDistanceTool(string name, Func<EditMesh, MeshSelection, float, MeshEdit?> tool)
    {
        if (EditSession is not { } session || IsToolRunning || session.Selection.Edges.Count == 0)
        {
            return;
        }

        _toolFrom = PointToClient(Cursor.Position);
        _tool = ModalMeshTool.Distance(session, name, LocalUnitsPerPixel(session), tool);

        BeginTool();
    }

    public void BeginLoopCut()
    {
        if (EditSession is not { } session || IsToolRunning)
        {
            return;
        }

        _cutting = true;
        _cutAcross = null;

        _tool = ModalMeshTool.Count(session, "Loop Cut", (cage, selection, cuts) =>
            _cutAcross is { } edge
                ? MeshOperators.LoopCut(cage, edge, cuts, selection.Mode == SelectMode.Face ? SelectMode.Edge : selection.Mode)
                : null);

        FollowTool(PointToClient(Cursor.Position));
        BeginTool();
    }

    private void BeginTool()
    {
        SuspendCameraGestures(true);

        _heldKeys.Clear();
        _moveTimer.Enabled = false;

        AfterEdit();
    }

    private void FollowTool(Point at)
    {
        if (_tool is not { } tool || EditSession is not { } session || Scene is not { } scene)
        {
            return;
        }

        if (_cutting)
        {
            var pixel = SampleOf(at);
            var edge = EditPicker.Edge(
                scene, session, new Vector2(pixel.X, pixel.Y), PickRadius * 4f * _superSampling, RendererSettings.EditThroughSurface);

            if (edge == _cutAcross)
            {
                return;
            }

            _cutAcross = edge;
            tool.Refresh();
        }
        else
        {
            tool.Drag(Vector2.Distance(new Vector2(at.X, at.Y), new Vector2(_toolFrom.X, _toolFrom.Y)));
        }

        AfterEdit();
    }

    private void FinishTool(bool keep)
    {
        if (_tool is not { } tool)
        {
            return;
        }

        _tool = null;
        _cutting = false;

        if (keep)
        {
            History?.Push(tool.Confirm());
        }
        else
        {
            tool.Cancel();
        }

        SuspendCameraGestures(false);
        AfterEdit();
    }

    /// <summary>Ends whichever tool is running, keeping its result or putting everything back.</summary>
    internal void FinishRunningTool(bool keep)
    {
        if (_tool is not null)
        {
            FinishTool(keep);
        }
        else if (_box != BoxSelect.Off)
        {
            EndBoxSelect();
        }
        else if (Transform is { IsActive: true } transform)
        {
            if (keep)
            {
                History?.Push(CompositeEdit.Combine([_pendingEdit, transform.Confirm(EditSession is null ? null : _pendingName)], _pendingName ?? "Move"));
            }
            else
            {
                // The copy a duplicate made stays, where the original is, when only its move is called off.
                transform.Cancel();
                History?.Push(_pendingEdit);
            }

            EndTransform();
        }
    }

    private void AfterEdit()
    {
        ResetTemporalHistory();
        EditChanged?.Invoke(this, EventArgs.Empty);
        GizmoChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    /// <summary>How far one window pixel reaches across the selection, in the mesh's own units.</summary>
    private float LocalUnitsPerPixel(EditSession session)
    {
        if (Scene is not { } scene)
        {
            return 0f;
        }

        var height = MathF.Max(1f, ClientSize.Height);

        var world = scene.Projection is OrthographicProjection parallel
            ? parallel.ViewHeight / height
            : 2f * MathF.Abs(Vector3.Transform(session.Pivot, scene.Camera.ViewMatrix).Z)
                * MathF.Tan((ArcBall?.FieldOfView ?? 0.7f) / 2f) / height;

        var scale = MathF.Cbrt(MathF.Abs(session.WorldMatrix.GetDeterminant()));

        return scale > 1e-12f ? world / scale : 0f;
    }

    protected override bool IsInputChar(char charCode) => IsToolRunning || base.IsInputChar(charCode);

    /// <summary>Digits come as characters, not keys: which key types a digit depends on the keyboard.</summary>
    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);

        if (TypeIntoTool(e.KeyChar))
        {
            e.Handled = true;
        }
    }

    internal bool TypeIntoTool(char character)
    {
        if (_tool is { } tool)
        {
            if (character == '\b')
            {
                tool.Backspace();
            }
            else if (!tool.Type(character))
            {
                return false;
            }

            AfterEdit();
            return true;
        }

        if (Transform is not { IsActive: true } transform)
        {
            return false;
        }

        if (character == '\b')
        {
            transform.Backspace();
        }
        else if (!transform.Type(character))
        {
            return false;
        }

        GizmoChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();

        return true;
    }

    #endregion

    #region Several objects

    private readonly List<IMesh> _selected = [];

    /// <summary>Every selected mesh, the active one — <see cref="Picked"/> — among them.</summary>
    public IReadOnlyList<IMesh> SelectedMeshes => _selected;

    /// <summary>Selects several meshes, the last of them active.</summary>
    public void SelectMeshes(IEnumerable<IMesh> meshes)
    {
        ArgumentNullException.ThrowIfNull(meshes, nameof(meshes));

        var world = Scene?.World;
        var present = meshes.Where(mesh => world?.Meshes.Contains(mesh) == true).Distinct().ToList();

        if (world is null || present.Count == 0)
        {
            ClearPick();
            return;
        }

        CancelTransform();

        _selected.Clear();
        _selected.AddRange(present);

        SetActive(present[^1]);
    }

    /// <summary>Adds a mesh to the selection and makes it active, or takes it out if it already was.</summary>
    public void ToggleMesh(IMesh mesh)
    {
        if (!_selected.Contains(mesh))
        {
            SelectMeshes([.. _selected, mesh]);
        }
        else if (ReferenceEquals(Picked?.Mesh, mesh))
        {
            SelectMeshes([.. _selected.Where(other => !ReferenceEquals(other, mesh))]);
        }
        else
        {
            SelectMeshes([.. _selected.Where(other => !ReferenceEquals(other, mesh)), mesh]);
        }
    }

    private void SetActive(IMesh mesh)
    {
        Picked = new PickHit(mesh, Scene!.World.Meshes.IndexOf(mesh), -1, 0f, mesh.WorldMatrix.Translation, Vector3.Zero);
        PickedChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    /// <summary>
    /// The renderer is told which meshes to outline by number, and the numbers move as meshes come
    /// and go, so they are read off afresh for each frame.
    /// </summary>
    private void RefreshHighlight()
    {
        var highlighted = RendererSettings.HighlightedMeshes;
        highlighted.Clear();

        // In Edit Mode the cage says which mesh it is, and the outline would cover it.
        if (EditSession is not null || Scene?.World is not { } world)
        {
            return;
        }

        foreach (var mesh in _selected)
        {
            if (world.Meshes.IndexOf(mesh) is >= 0 and var index)
            {
                highlighted.Add(index);
            }
        }
    }

    /// <summary>
    /// Moves, turns or scales everything selected with the cursor. An edit already made — the
    /// copies a duplicate is about to place — can be handed over to be undone along with it.
    /// </summary>
    public bool BeginTransform(GizmoMode mode, IEditCommand? after = null, string? name = null)
    {
        if (IsToolRunning || _selected.Count == 0 || Transform is not { } transform || Scene is not { } scene)
        {
            return false;
        }

        var pixel = CursorSamplePixel();

        if (!transform.Begin(scene, _selected, mode, pixel.X, pixel.Y))
        {
            return false;
        }

        _pendingEdit = after;
        _pendingName = name;

        BeginTransform();
        return true;
    }

    private bool BeginTransform(EditSession session, GizmoMode mode, string? name = null, Vector3? along = null)
    {
        if (Transform is not { } transform || Scene is not { } scene)
        {
            return false;
        }

        var pixel = CursorSamplePixel();

        if (!transform.Begin(scene, session, mode, pixel.X, pixel.Y, along))
        {
            return false;
        }

        _pendingName = name;

        BeginTransform();
        return true;
    }

    private void BeginTransform()
    {
        SuspendCameraGestures(true);

        _heldKeys.Clear();
        _moveTimer.Enabled = false;

        GizmoChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    #endregion

    #region Parallel view

    private PerspectiveProjection? _perspective;

    public bool IsParallelView => _perspective is not null;

    /// <summary>Numpad 5: the same view without foreshortening, and back.</summary>
    public void ToggleParallelView()
    {
        if (Scene is not { } scene || ArcBall is null)
        {
            return;
        }

        if (_perspective is { } perspective)
        {
            _perspective = null;
            scene.Projection = perspective;
        }
        else if (scene.Projection is PerspectiveProjection current)
        {
            _perspective = current;
            FitParallelView();
        }

        ResetTemporalHistory();
        ZoomChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    /// <summary>Forgets the toggle, for when the scene is about to be given a projection of its own.</summary>
    public void LeaveParallelView()
    {
        if (_perspective is not null)
        {
            ToggleParallelView();
        }
    }

    /// <summary>
    /// A parallel view has no distance, only a height. Taking it from the camera's distance every
    /// frame leaves zooming, panning and orbiting to work as they do in perspective.
    /// </summary>
    private void FitParallelView()
    {
        if (_perspective is not { } perspective || Scene is not { } scene || ArcBall is not { } camera)
        {
            return;
        }

        // As deep as the scene and no more: depth is spread evenly here, and spread over the
        // perspective view's far plane there would be too little of it to tell surfaces apart.
        var reach = 2f * MathF.Max(_referenceDistance, camera.Distance);

        scene.Projection = new OrthographicProjection(
            2f * camera.Distance * MathF.Tan(perspective.FieldOfView / 2f), camera.Distance - reach, camera.Distance + reach);
    }

    #endregion
}
