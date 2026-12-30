using SoftEngine.Core.Geometry;
using SoftEngine.Core.Modeling;

namespace SoftEngine.Core.Editing;

/// <summary>A mesh's geometry replaced as a whole: a modifier changed, or meshes joined.</summary>
public sealed class GeometryEdit : IEditCommand, IMeshEdit
{
    private readonly MeshGeometry _before;
    private readonly MeshGeometry _after;

    private GeometryEdit(Mesh mesh, MeshGeometry before, string description)
    {
        Mesh = mesh;
        Description = description;
        _before = before;
        _after = mesh.Geometry;
    }

    public Mesh Mesh { get; }

    public string Description { get; }

    /// <summary>Gives the mesh a new model, and returns the edit that did.</summary>
    public static GeometryEdit SetModel(Mesh mesh, MeshModel model, string description)
    {
        ArgumentNullException.ThrowIfNull(mesh, nameof(mesh));

        var before = mesh.Geometry;
        mesh.SetModel(model);

        return new GeometryEdit(mesh, before, description);
    }

    /// <summary>The change since an earlier geometry, for one made in steps; null if there was none.</summary>
    public static GeometryEdit? Between(Mesh mesh, MeshGeometry before, string description)
    {
        ArgumentNullException.ThrowIfNull(mesh, nameof(mesh));

        return mesh.Geometry == before ? null : new GeometryEdit(mesh, before, description);
    }

    public void Apply() => Mesh.Geometry = _after;

    public void Revert() => Mesh.Geometry = _before;
}
