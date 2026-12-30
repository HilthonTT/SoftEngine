using System.Numerics;

namespace SoftEngine.Core.Modeling;

/// <summary>
/// A mesh as it is modelled rather than as it is drawn: shared vertices and polygons of any
/// number of sides, with no duplicates along seams.
/// </summary>
/// <remarks>
/// Never changed once built. Every operator returns a new one, so an undo step is a reference to
/// the old mesh and a modal tool can recompute from where it started on each move of the cursor.
/// </remarks>
public sealed class EditMesh
{
    private MeshTopology? _topology;

    public EditMesh(Vector3[] vertices, EditFace[] faces)
    {
        ArgumentNullException.ThrowIfNull(vertices, nameof(vertices));
        ArgumentNullException.ThrowIfNull(faces, nameof(faces));

        foreach (var face in faces)
        {
            foreach (var vertex in face.Vertices)
            {
                if ((uint)vertex >= (uint)vertices.Length)
                {
                    throw new ArgumentException($"A face names vertex {vertex} of {vertices.Length}.", nameof(faces));
                }
            }
        }

        Vertices = vertices;
        Faces = faces;
    }

    private EditMesh(Vector3[] vertices, EditFace[] faces, MeshTopology? topology)
    {
        Vertices = vertices;
        Faces = faces;
        _topology = topology;
    }

    public static EditMesh Empty { get; } = new([], []);

    public Vector3[] Vertices { get; }

    public EditFace[] Faces { get; }

    /// <summary>Which faces meet at each edge and vertex, worked out the first time it is asked for.</summary>
    public MeshTopology Topology => _topology ??= new MeshTopology(this);

    /// <summary>The same faces over moved vertices. Keeps the topology, which moving cannot change.</summary>
    public EditMesh WithVertices(Vector3[] vertices)
    {
        ArgumentNullException.ThrowIfNull(vertices, nameof(vertices));

        if (vertices.Length != Vertices.Length)
        {
            throw new ArgumentException("Moving vertices cannot add or remove any.", nameof(vertices));
        }

        return new EditMesh(vertices, Faces, _topology);
    }

    /// <summary>
    /// A face's normal by Newell's method, which holds for concave and slightly bent polygons;
    /// zero for one with no area.
    /// </summary>
    public Vector3 FaceNormal(int face)
    {
        var area = FaceAreaVector(face);
        var length = area.Length();

        return length > 1e-20f ? area / length : Vector3.Zero;
    }

    /// <summary>The face's normal, as long as twice its area.</summary>
    public Vector3 FaceAreaVector(int face)
    {
        var corners = Faces[face].Vertices;
        var origin = Vertices[corners[0]];
        var sum = Vector3.Zero;

        for (var i = 1; i + 1 < corners.Length; i++)
        {
            sum += Vector3.Cross(Vertices[corners[i]] - origin, Vertices[corners[i + 1]] - origin);
        }

        return sum;
    }

    public Vector3 FaceCenter(int face)
    {
        var sum = Vector3.Zero;
        var corners = Faces[face].Vertices;

        foreach (var vertex in corners)
        {
            sum += Vertices[vertex];
        }

        return sum / corners.Length;
    }
}
