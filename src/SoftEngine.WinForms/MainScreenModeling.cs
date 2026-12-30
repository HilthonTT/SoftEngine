using SoftEngine.Core.Editing;
using SoftEngine.Core.Geometry;
using SoftEngine.Core.Geometry.Primitives;
using SoftEngine.Core.Gizmos;
using SoftEngine.Core.Modeling;
using SoftEngine.Gpu;
using System.Numerics;

namespace SoftEngine.WinForms;

/// <summary>Edit Mode, and what Object Mode does to several objects at once: the keys and menus of both.</summary>
public sealed partial class MainScreen
{
    private const string EditHints =
        "Tab  Done   1 2 3  Vertex · Edge · Face   E  Extrude   I  Inset   G R S  Transform   Ctrl+B  Bevel   Ctrl+R  Loop cut   X  Delete";

    /// <summary>A line for the status bar that outlasts the next few refreshes of it.</summary>
    private string? _notice;
    private long _noticeUntil;

    private ContextMenuStrip? _deleteMenu;

    private ToolStripMenuItem[] _objectMenus = [];
    private ToolStripMenuItem[] _editMenus = [];

    private EditSession? Session => panel3D1.EditSession;

    private void InitializeModeling()
    {
        lblMode.Click += (s, e) =>
        {
            ToggleEditMode();
            panel3D1.Focus();
        };

        btnSelectVertices.Click += (s, e) => SetSelectMode(SelectMode.Vertex);
        btnSelectEdges.Click += (s, e) => SetSelectMode(SelectMode.Edge);
        btnSelectFaces.Click += (s, e) => SetSelectMode(SelectMode.Face);

        btnXRay.CheckedChanged += (s, e) =>
        {
            panel3D1.RendererSettings.EditThroughSurface = btnXRay.Checked;
            panel3D1.Invalidate();
        };

        panel3D1.EditChanged += (s, e) =>
        {
            UpdateModeControls();
            UpdateStatus();
        };

        // The path tracer draws no overlays, so there would be no cage to work on.
        panel3D1.BackendChanged += (s, e) =>
        {
            if (panel3D1.Backend == RenderBackend.Trace)
            {
                LeaveEditMode();
            }
        };

        _deleteMenu = new ContextMenuStrip(components)
        {
            BackColor = Theme.Background,
            ForeColor = Theme.TextPrimary,
            ShowImageMargin = false,
            Renderer = new Controls.EditorMenuRenderer(),
        };

        _deleteMenu.Items.AddRange(DeleteItems());

        UpdateModeControls();
    }

    private void UpdateModeControls()
    {
        var mode = Session?.Selection.Mode;
        var editing = mode is not null;

        lblMode.Text = editing ? "Edit Mode" : "Object Mode";
        lblMode.BackColor = editing ? Theme.Accent : Theme.Widget;

        btnSelectVertices.Checked = mode == SelectMode.Vertex;
        btnSelectEdges.Checked = mode == SelectMode.Edge;
        btnSelectFaces.Checked = mode == SelectMode.Face;

        foreach (var button in new[] { btnSelectVertices, btnSelectEdges, btnSelectFaces, btnXRay })
        {
            button.Visible = editing;
        }

        foreach (var menu in _objectMenus)
        {
            menu.Available = !editing;
        }

        foreach (var menu in _editMenus)
        {
            menu.Available = editing;
        }
    }

    private void Notify(string text)
    {
        _notice = text;
        _noticeUntil = Environment.TickCount64 + 5000;
        UpdateStatus();
    }

    private string Hints() =>
        panel3D1.DescribeTool()
        ?? (_notice is { } notice && Environment.TickCount64 < _noticeUntil ? notice : null)
        ?? (Session is null ? DefaultHints : EditHints);

    #region Modes

    private void ToggleEditMode()
    {
        if (Session is not null)
        {
            LeaveEditMode();
        }
        else
        {
            EnterEditMode();
        }
    }

    private void EnterEditMode()
    {
        if (panel3D1.Picked?.Mesh is not { } picked)
        {
            Notify("Select an object to edit first.");
            return;
        }

        if (picked is not Mesh { IsEditable: true } mesh)
        {
            Notify($"{OutlinerName(picked)} is bound to a skeleton; its shape cannot be edited here.");
            return;
        }

        if (panel3D1.Backend == RenderBackend.Trace)
        {
            SelectBackend(RenderBackend.Cpu, remember: false);
        }

        // Handles belong to whole objects; in here G, R and S move what is selected of one.
        _gizmo.Target = null;

        panel3D1.SelectMesh(mesh);
        panel3D1.ClearSelectedPixelMarker();
        panel3D1.EditSession = new EditSession(mesh);
    }

    private void LeaveEditMode()
    {
        if (Session is not { } session)
        {
            return;
        }

        panel3D1.EditSession = null;
        _gizmo.Target = session.Mesh;
        PollEditor();
    }

    private void SetSelectMode(SelectMode mode)
    {
        if (Session is { } session && !panel3D1.IsToolRunning)
        {
            panel3D1.Select(session.Selection.In(session.Cage, mode));
        }

        panel3D1.Focus();
    }

    private void ChangeSelection(Func<EditMesh, MeshSelection, MeshSelection> change)
    {
        if (Session is { } session && !panel3D1.IsToolRunning)
        {
            panel3D1.Select(change(session.Cage, session.Selection));
        }
    }

    #endregion

    #region Edit Mode tools

    private void Extrude() => panel3D1.RunToolThenMove("Extrude", MeshOperators.Extrude, alongNormal: true);

    private void DuplicateGeometry() => panel3D1.RunToolThenMove("Duplicate", MeshOperators.Duplicate, alongNormal: false);

    private void Subdivide() => panel3D1.RunTool("Subdivide", MeshOperators.Subdivide);

    private void MakeFace() => panel3D1.RunTool("Make Face", MeshOperators.MakeFace);

    private void MergeAtCenter() => panel3D1.RunTool("Merge", MeshOperators.MergeAtCenter);

    private void MergeByDistance()
    {
        if (Session is not { } session)
        {
            return;
        }

        var before = session.Cage.Vertices.Length;
        var distance = session.Mesh.BoundingRadius * 1e-3f;

        panel3D1.RunTool("Merge by Distance", (mesh, selection) => MeshOperators.MergeByDistance(mesh, selection, distance));
        Notify($"Removed {before - session.Cage.Vertices.Length:N0} vertices.");
    }

    private void DeleteGeometry(SelectMode what) =>
        panel3D1.RunTool($"Delete {what}", (mesh, selection) => MeshOperators.Delete(mesh, selection, what));

    private void SetSmooth(bool smooth)
    {
        if (Session is not null)
        {
            panel3D1.RunTool(smooth ? "Shade Smooth" : "Shade Flat", (mesh, selection) => MeshOperators.SetSmooth(mesh, selection, smooth));
            return;
        }

        var edits = new List<IEditCommand?>();

        foreach (var mesh in SelectedEditable())
        {
            var model = ModelOf(mesh);
            var all = MeshSelection.All(model.Cage, SelectMode.Face);

            if (MeshOperators.SetSmooth(model.Cage, all, smooth) is { } edit)
            {
                edits.Add(GeometryEdit.SetModel(mesh, model with { Cage = edit.Mesh }, smooth ? "Shade Smooth" : "Shade Flat"));
            }
        }

        PushAndRefresh(CompositeEdit.Combine(edits, smooth ? "Shade Smooth" : "Shade Flat"));
    }

    /// <summary>P: moves the selected faces out into an object of their own.</summary>
    private void Separate()
    {
        if (Session is not { } session || panel3D1.IsToolRunning || panel3D1.Scene?.World is not { } world)
        {
            return;
        }

        if (session.Selection.Faces.Count == 0 || session.Selection.Faces.Count == session.Cage.Faces.Length)
        {
            Notify("Select some of the faces, but not all, to separate them.");
            return;
        }

        var part = MeshOperators.Extract(session.Cage, session.Selection);
        var copy = session.Mesh.Duplicate();
        copy.SetModel(new MeshModel(part, session.Mesh.Model?.Modifiers ?? []));

        PushAndRefresh(CompositeEdit.Combine(
        [
            session.Run("Separate", (mesh, selection) => MeshOperators.Delete(mesh, selection, SelectMode.Face)),
            MeshListEdit.Add(world, copy, world.Meshes.Count),
        ], "Separate"));
    }

    /// <summary>Puts a new primitive into the mesh being edited, where the view is centred.</summary>
    private void AddToCage(EditSession session, Mesh primitive)
    {
        if (!Matrix4x4.Invert(session.WorldMatrix, out var inverse))
        {
            return;
        }

        var placement = ((IMesh)primitive).WorldMatrix * inverse;
        var shape = EditMeshConverter.FromMesh(primitive);

        panel3D1.RunTool("Add", (mesh, selection) => MeshOperators.Append(mesh, shape, placement, selection.Mode));
    }

    #endregion

    #region Several objects

    private IEnumerable<Mesh> SelectedEditable() => panel3D1.SelectedMeshes.OfType<Mesh>().Where(mesh => mesh.IsEditable);

    private void DeleteObjects()
    {
        if (panel3D1.Scene?.World is not { } world || panel3D1.SelectedMeshes.Count == 0)
        {
            return;
        }

        var meshes = panel3D1.SelectedMeshes.ToList();
        var edit = CompositeEdit.Combine([.. meshes.Select(mesh => MeshListEdit.Remove(world, mesh))], $"Delete {meshes.Count} Objects");

        panel3D1.ClearPick();
        PushAndRefresh(edit);
    }

    /// <summary>Shift+D: copies what is selected and hands the copies to the cursor.</summary>
    private void DuplicateObjects()
    {
        if (panel3D1.Scene?.World is not { } world || panel3D1.SelectedMeshes.Count == 0)
        {
            return;
        }

        var copies = panel3D1.SelectedMeshes.Select(mesh => mesh.Duplicate()).ToList();
        var edit = CompositeEdit.Combine([.. copies.Select(copy => MeshListEdit.Add(world, copy, world.Meshes.Count))], "Duplicate");

        panel3D1.SelectMeshes(copies);
        panel3D1.ResetTemporalHistory();

        if (!panel3D1.BeginTransform(GizmoMode.Translate, edit, "Duplicate"))
        {
            _history.Push(edit);
        }

        PollEditor();
    }

    /// <summary>Ctrl+J: brings the other selected objects into the active one.</summary>
    private void JoinObjects()
    {
        if (panel3D1.Scene?.World is not { } world ||
            panel3D1.Picked?.Mesh is not Mesh { IsEditable: true } active ||
            SelectedEditable().Where(mesh => !ReferenceEquals(mesh, active)).ToList() is not { Count: > 0 } others)
        {
            Notify("Select two or more objects to join; the last one selected takes the rest.");
            return;
        }

        if (!Matrix4x4.Invert(((IMesh)active).WorldMatrix, out var inverse))
        {
            Notify("The active object is scaled to nothing; there is no way to place the others in it.");
            return;
        }

        var model = ModelOf(active);
        var cage = model.Cage;

        // The others arrive with their modifiers worked in: the active object's run on what it is given.
        foreach (var other in others)
        {
            cage = MeshOperators.Append(
                cage, ModelOf(other).Evaluate(), ((IMesh)other).WorldMatrix * inverse, SelectMode.Face).Mesh;
        }

        var edits = new List<IEditCommand?> { GeometryEdit.SetModel(active, model with { Cage = cage }, "Join") };
        edits.AddRange(others.Select(other => MeshListEdit.Remove(world, other)));

        panel3D1.SelectMesh(active);
        PushAndRefresh(CompositeEdit.Combine(edits, $"Join {others.Count + 1} Objects"));
    }

    private void SetVisible(IEnumerable<Mesh> meshes, bool visible, string description)
    {
        var changed = meshes.Where(mesh => mesh.Visible != visible).ToList();

        if (changed.Count == 0)
        {
            return;
        }

        var edits = changed.Select(mesh => (IEditCommand?)new MeshValueEdit<bool>(mesh, on => mesh.Visible = on, !visible, visible, description));

        foreach (var mesh in changed)
        {
            mesh.Visible = visible;
        }

        _history.Push(CompositeEdit.Combine([.. edits], description));

        // What cannot be seen should not be left for a key press to act on.
        if (!visible && panel3D1.SelectedMeshes.Any(mesh => !mesh.Visible))
        {
            if (Session is { Mesh.Visible: false })
            {
                LeaveEditMode();
            }

            panel3D1.SelectMeshes(panel3D1.SelectedMeshes.Where(mesh => mesh.Visible).ToList());
        }

        OnVisibilityChanged();
    }

    private void SelectAllObjects() =>
        panel3D1.SelectMeshes(panel3D1.Scene?.World?.Meshes.Where(mesh => mesh.Visible).ToList() ?? []);

    /// <summary>A mesh's polygons and modifiers, read off its triangles if it has never been modelled on.</summary>
    private MeshModel ModelOf(Mesh mesh) =>
        mesh.Model ?? new MeshModel(ReferenceEquals(Session?.Mesh, mesh) ? Session.Cage : EditMeshConverter.FromMesh(mesh));

    private void PushAndRefresh(IEditCommand? edit)
    {
        _history.Push(edit);

        Session?.Sync();

        panel3D1.ResetTemporalHistory();
        panel3D1.Invalidate();

        PollEditor();
        UpdateModeControls();
        UpdateStatus();
    }

    #endregion

    #region Undo

    /// <summary>The meshes a step touched and that are still there, to be selected so it can be seen what changed.</summary>
    private List<IMesh> MeshesOf(IEditCommand command)
    {
        var world = panel3D1.Scene?.World;
        var meshes = new List<IMesh>();

        void Collect(IEditCommand edit)
        {
            switch (edit)
            {
                case CompositeEdit composite:
                    foreach (var part in composite.Edits)
                    {
                        Collect(part);
                    }

                    break;

                case TransformEdit transform:
                    meshes.Add(transform.Mesh);
                    break;

                case MeshListEdit list:
                    meshes.Add(list.Mesh);
                    break;

                case IMeshEdit shape:
                    meshes.Add(shape.Mesh);
                    break;
            }
        }

        Collect(command);

        return [.. meshes.Distinct().Where(mesh => mesh.Visible && world?.Meshes.Contains(mesh) == true)];
    }

    private void AfterHistoryStep(IEditCommand command)
    {
        var touched = MeshesOf(command);

        if (Session is { } session)
        {
            // An edit from before this mesh was opened: step out, to where it was made.
            if (!touched.Contains(session.Mesh) || command is TransformEdit)
            {
                LeaveEditMode();
            }
            else
            {
                session.Sync();
            }
        }

        if (Session is null)
        {
            panel3D1.SelectMeshes(touched);
        }

        panel3D1.ResetTemporalHistory();
        panel3D1.Invalidate();

        PollEditor();
        UpdateModeControls();
        UpdateStatus();
    }

    #endregion

    #region Menus

    private ToolStripMenuItem MenuCommand(string text, string keys, Action action)
    {
        var item = new ToolStripMenuItem(text) { ShortcutKeyDisplayString = keys };

        item.Click += (s, e) =>
        {
            action();
            panel3D1.Focus();
        };

        return item;
    }

    private ToolStripItem[] DeleteItems() =>
    [
        MenuCommand("Vertices", "", () => DeleteGeometry(SelectMode.Vertex)),
        MenuCommand("Edges", "", () => DeleteGeometry(SelectMode.Edge)),
        MenuCommand("Faces", "", () => DeleteGeometry(SelectMode.Face)),
        new ToolStripSeparator(),
        MenuCommand("Dissolve Edges", "", () => panel3D1.RunTool("Dissolve Edges", MeshOperators.DissolveEdges)),
        MenuCommand("Merge at Center", "M", MergeAtCenter),
    ];

    private ToolStripMenuItem[] BuildEditMenus()
    {
        var select = new ToolStripMenuItem("Select");
        select.DropDownItems.AddRange([
            MenuCommand("All", "A", () => ChangeSelection((cage, was) => MeshSelection.All(cage, was.Mode))),
            MenuCommand("None", "Alt+A", () => ChangeSelection((_, was) => MeshSelection.None(was.Mode))),
            MenuCommand("Invert", "Ctrl+I", () => ChangeSelection((cage, was) => was.Inverted(cage))),
            new ToolStripSeparator(),
            MenuCommand("Box Select", "B", panel3D1.BeginBoxSelect),
            MenuCommand("Linked", "Ctrl+L", () => panel3D1.SelectLinked(underCursor: false)),
            MenuCommand("Edge Loops", "Double-click", () => ChangeSelection((cage, was) =>
                MeshSelection.OfEdges(cage, was.Edges.SelectMany(edge => MeshOperators.EdgeLoop(cage, edge))).In(cage, was.Mode))),
            MenuCommand("More", "Ctrl+Numpad +", () => ChangeSelection((cage, was) => was.Grown(cage))),
            MenuCommand("Less", "Ctrl+Numpad −", () => ChangeSelection((cage, was) => was.Shrunk(cage))),
        ]);

        var add = new ToolStripMenuItem("Add");
        add.DropDownItems.AddRange(BuildAddItems());

        var delete = new ToolStripMenuItem("Delete") { ShortcutKeyDisplayString = "X" };
        delete.DropDownItems.AddRange(DeleteItems());

        var normals = new ToolStripMenuItem("Normals");
        normals.DropDownItems.AddRange([
            MenuCommand("Flip", "", () => panel3D1.RunTool("Flip Normals", MeshOperators.FlipNormals)),
            MenuCommand("Recalculate Outside", "Shift+N", RecalculateNormals),
        ]);

        var mesh = new ToolStripMenuItem("Mesh");
        mesh.DropDownItems.AddRange([
            MenuCommand("Extrude", "E", Extrude),
            MenuCommand("Inset Faces", "I", panel3D1.BeginInset),
            MenuCommand("Bevel", "Ctrl+B", panel3D1.BeginBevel),
            MenuCommand("Loop Cut", "Ctrl+R", panel3D1.BeginLoopCut),
            MenuCommand("Subdivide", "", Subdivide),
            new ToolStripSeparator(),
            MenuCommand("Make Face", "F", MakeFace),
            MenuCommand("Merge at Center", "M", MergeAtCenter),
            MenuCommand("Merge by Distance", "", MergeByDistance),
            MenuCommand("Duplicate", "Shift+D", DuplicateGeometry),
            MenuCommand("Separate", "P", Separate),
            new ToolStripSeparator(),
            MenuCommand("Shade Smooth", "", () => SetSmooth(true)),
            MenuCommand("Shade Flat", "", () => SetSmooth(false)),
            normals,
            new ToolStripSeparator(),
            delete,
        ]);

        return [select, add, mesh];
    }

    private void RecalculateNormals() => panel3D1.RunTool("Recalculate Normals", MeshOperators.RecalculateNormals);

    #endregion

    #region Keys

    /// <summary>A key pressed over the viewport in Edit Mode. True when it meant something there.</summary>
    private bool HandleEditModeKey(Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Tab:
                LeaveEditMode();
                return true;

            case Keys.D1:
                SetSelectMode(SelectMode.Vertex);
                return true;

            case Keys.D2:
                SetSelectMode(SelectMode.Edge);
                return true;

            case Keys.D3:
                SetSelectMode(SelectMode.Face);
                return true;

            case Keys.A:
                ChangeSelection((cage, was) => MeshSelection.All(cage, was.Mode));
                return true;

            case Keys.Alt | Keys.A:
                ChangeSelection((_, was) => MeshSelection.None(was.Mode));
                return true;

            case Keys.Control | Keys.I:
                ChangeSelection((cage, was) => was.Inverted(cage));
                return true;

            case Keys.Control | Keys.Add:
                ChangeSelection((cage, was) => was.Grown(cage));
                return true;

            case Keys.Control | Keys.Subtract:
                ChangeSelection((cage, was) => was.Shrunk(cage));
                return true;

            case Keys.B:
                panel3D1.BeginBoxSelect();
                return true;

            case Keys.L:
                panel3D1.SelectLinked(underCursor: true);
                return true;

            case Keys.Control | Keys.L:
                panel3D1.SelectLinked(underCursor: false);
                return true;

            case Keys.Alt | Keys.Z:
                btnXRay.Checked = !btnXRay.Checked;
                return true;

            case Keys.E:
                Extrude();
                return true;

            case Keys.I:
                panel3D1.BeginInset();
                return true;

            case Keys.Control | Keys.B:
                panel3D1.BeginBevel();
                return true;

            case Keys.Control | Keys.R:
                panel3D1.BeginLoopCut();
                return true;

            case Keys.F:
                MakeFace();
                return true;

            case Keys.M:
                MergeAtCenter();
                return true;

            case Keys.P:
                Separate();
                return true;

            case Keys.Shift | Keys.D:
                DuplicateGeometry();
                return true;

            case Keys.Shift | Keys.N:
                RecalculateNormals();
                return true;

            case Keys.X:
            case Keys.Delete:
                _deleteMenu?.Show(Cursor.Position);
                return true;

            // Object Mode's meanings of these would act on the whole object from in here.
            case Keys.H:
            case Keys.Alt | Keys.H:
            case Keys.Alt | Keys.G:
            case Keys.Alt | Keys.R:
            case Keys.Alt | Keys.S:
                return true;

            default:
                return false;
        }
    }

    private bool HandleObjectModeKey(Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Tab:
                EnterEditMode();
                return true;

            case Keys.Control | Keys.Tab:
                CycleSelection(+1);
                return true;

            case Keys.Control | Keys.Shift | Keys.Tab:
                CycleSelection(-1);
                return true;

            case Keys.Control | Keys.A:
                SelectAllObjects();
                return true;

            case Keys.Shift | Keys.D:
                DuplicateObjects();
                return true;

            case Keys.Control | Keys.J:
                JoinObjects();
                return true;

            default:
                return false;
        }
    }

    #endregion
}
