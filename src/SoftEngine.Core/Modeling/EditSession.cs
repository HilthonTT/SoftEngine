using SoftEngine.Core.Editing;
using SoftEngine.Core.Geometry;
using System.Numerics;

namespace SoftEngine.Core.Modeling;

/// <summary>
/// One mesh open in Edit Mode: the polygons being worked on and what is selected of them. The mesh
/// itself is not touched until the first edit, so looking inside one changes nothing.
/// </summary>
public sealed class EditSession
{
    private readonly record struct State(MeshGeometry Geometry, EditMesh Cage, MeshSelection Selection);

    private State? _before;

    public EditSession(Mesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh, nameof(mesh));

        if (!mesh.IsEditable)
        {
            throw new ArgumentException("This mesh's geometry is tied to its skeleton.", nameof(mesh));
        }

        Mesh = mesh;
        Cage = mesh.Model?.Cage ?? EditMeshConverter.FromMesh(mesh);
        Selection = MeshSelection.All(Cage, SelectMode.Vertex);

        Remember();
    }

    public Mesh Mesh { get; }

    public Matrix4x4 WorldMatrix => ((IMesh)Mesh).WorldMatrix;

    public EditMesh Cage { get; private set; }

    public MeshSelection Selection { get; private set; }

    /// <summary>The cage a running tool works from, or the one there is when none runs.</summary>
    public EditMesh Start => _before?.Cage ?? Cage;

    /// <summary>The world direction the selection faces; zero when it has none.</summary>
    public Vector3 Normal
    {
        get
        {
            var local = MeshOperators.AverageNormal(Cage, Selection);

            // By the inverse transpose, or an uneven scale tilts it off the surface.
            return Matrix4x4.Invert(WorldMatrix, out var inverse)
                ? Vector3.TransformNormal(local, Matrix4x4.Transpose(inverse))
                : local;
        }
    }

    /// <summary>Edges to show as a preview, for a tool choosing where to cut.</summary>
    public IReadOnlyList<EdgeKey> Preview { get; set; } = [];

    /// <summary>Whether a tool is part way through, showing a result it may still take back.</summary>
    public bool IsPreviewing => _before is not null;

    public void Select(MeshSelection selection) => Selection = selection;

    public void SetMode(SelectMode mode) => Selection = Selection.In(Cage, mode);

    /// <summary>Runs an operator as one undoable step; null when it had nothing to do.</summary>
    public IEditCommand? Run(string name, Func<EditMesh, MeshSelection, MeshEdit?> tool)
    {
        ArgumentNullException.ThrowIfNull(tool, nameof(tool));

        Begin();
        Show(tool);

        return Confirm(name);
    }

    /// <summary>Starts a tool that shows its result as it goes. Its steps all work from here.</summary>
    public void Begin() => _before ??= new State(Mesh.Geometry, Cage, Selection);

    /// <summary>Shows an operator's result, worked out from where the tool began.</summary>
    public bool Show(Func<EditMesh, MeshSelection, MeshEdit?> tool)
    {
        if (_before is not { } before)
        {
            return false;
        }

        if (tool(before.Cage, before.Selection) is not { } edit)
        {
            Restore(before);
            return false;
        }

        Put(edit);
        return true;
    }

    /// <summary>Moves on from the current result, keeping the same undo step: an extrude, then its move.</summary>
    public void Put(MeshEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit, nameof(edit));

        Cage = edit.Mesh;
        Selection = edit.Selection;
        Mesh.SetModel(new MeshModel(edit.Mesh, Mesh.Model?.Modifiers ?? []));
    }

    public IEditCommand? Confirm(string name)
    {
        if (_before is not { } before)
        {
            return null;
        }

        _before = null;

        return ReferenceEquals(before.Cage, Cage)
            ? null
            : new Step(this, before, new State(Mesh.Geometry, Cage, Selection), name);
    }

    public void Cancel()
    {
        if (_before is { } before)
        {
            _before = null;
            Restore(before);
        }
    }

    private void Restore(State state)
    {
        Mesh.Geometry = state.Geometry;
        Cage = state.Cage;
        Selection = state.Selection;
    }

    /// <summary>Catches up with a mesh changed from outside: an undo of an earlier session's work.</summary>
    public void Sync()
    {
        if (Mesh.Model is { } model ? ReferenceEquals(model.Cage, Cage) : ReferenceEquals(_unmodelled, Cage))
        {
            return;
        }

        var before = Cage;
        Cage = Mesh.Model?.Cage ?? EditMeshConverter.FromMesh(Mesh);

        // Recoloured, say: the same vertices under the same number of faces is the same shape.
        if (!ReferenceEquals(before.Vertices, Cage.Vertices) || before.Faces.Length != Cage.Faces.Length)
        {
            Selection = MeshSelection.None(Selection.Mode);
        }

        Remember();
    }

    /// <summary>The cage read off a mesh that has no model yet, so that undoing back to it is recognised.</summary>
    private EditMesh? _unmodelled;

    private void Remember() => _unmodelled = Mesh.Model is null ? Cage : _unmodelled;

    /// <summary>The middle of what is selected, in world space.</summary>
    public Vector3 Pivot => Vector3.Transform(MeshOperators.Center(Cage, Selection), WorldMatrix);

    private sealed class Step(EditSession session, State before, State after, string name) : IEditCommand, IMeshEdit
    {
        public string Description { get; } = name;

        public Mesh Mesh => session.Mesh;

        public void Apply() => session.Restore(after);

        public void Revert() => session.Restore(before);
    }
}
