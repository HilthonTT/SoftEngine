namespace SoftEngine.Core.Modeling;

/// <summary>
/// What is selected of an <see cref="EditMesh"/>. One of the three sets was chosen, as
/// <see cref="Mode"/> says; the other two follow from it, so an operator can read whichever suits it.
/// </summary>
public sealed class MeshSelection
{
    private MeshSelection(SelectMode mode, HashSet<int> vertices, HashSet<EdgeKey> edges, HashSet<int> faces)
    {
        Mode = mode;
        Vertices = vertices;
        Edges = edges;
        Faces = faces;
    }

    public SelectMode Mode { get; }

    public IReadOnlySet<int> Vertices { get; }

    /// <summary>With vertices chosen, the edges with both ends selected.</summary>
    public IReadOnlySet<EdgeKey> Edges { get; }

    /// <summary>With vertices or edges chosen, the faces selected all the way round.</summary>
    public IReadOnlySet<int> Faces { get; }

    public bool IsEmpty => Vertices.Count == 0;

    public static MeshSelection None(SelectMode mode) => new(mode, [], [], []);

    public static MeshSelection All(EditMesh mesh, SelectMode mode) => mode switch
    {
        SelectMode.Edge => OfEdges(mesh, mesh.Topology.Edges),
        SelectMode.Face => OfFaces(mesh, Enumerable.Range(0, mesh.Faces.Length)),
        _ => OfVertices(mesh, Enumerable.Range(0, mesh.Vertices.Length)),
    };

    public static MeshSelection OfVertices(EditMesh mesh, IEnumerable<int> vertices)
    {
        var chosen = new HashSet<int>(vertices);
        var edges = new HashSet<EdgeKey>();
        var faces = new HashSet<int>();

        foreach (var vertex in chosen)
        {
            foreach (var edge in mesh.Topology.EdgesAt(vertex))
            {
                if (chosen.Contains(edge.Other(vertex)))
                {
                    edges.Add(edge);
                }
            }

            foreach (var face in mesh.Topology.FacesAt(vertex))
            {
                if (!faces.Contains(face) && Array.TrueForAll(mesh.Faces[face].Vertices, chosen.Contains))
                {
                    faces.Add(face);
                }
            }
        }

        return new MeshSelection(SelectMode.Vertex, chosen, edges, faces);
    }

    public static MeshSelection OfEdges(EditMesh mesh, IEnumerable<EdgeKey> edges)
    {
        var chosen = new HashSet<EdgeKey>(edges);
        var vertices = new HashSet<int>();
        var faces = new HashSet<int>();

        foreach (var edge in chosen)
        {
            vertices.Add(edge.A);
            vertices.Add(edge.B);

            foreach (var f in mesh.Topology.FacesAt(edge))
            {
                var face = mesh.Faces[f];

                if (!faces.Contains(f) && Enumerable.Range(0, face.Count).All(i => chosen.Contains(face.Edge(i))))
                {
                    faces.Add(f);
                }
            }
        }

        return new MeshSelection(SelectMode.Edge, vertices, chosen, faces);
    }

    public static MeshSelection OfFaces(EditMesh mesh, IEnumerable<int> faces)
    {
        var chosen = new HashSet<int>(faces);
        var vertices = new HashSet<int>();
        var edges = new HashSet<EdgeKey>();

        foreach (var f in chosen)
        {
            var face = mesh.Faces[f];

            for (var i = 0; i < face.Count; i++)
            {
                vertices.Add(face.Vertices[i]);
                edges.Add(face.Edge(i));
            }
        }

        return new MeshSelection(SelectMode.Face, vertices, edges, chosen);
    }

    /// <summary>The same selection read in another mode, keeping only what that mode can hold.</summary>
    public MeshSelection In(EditMesh mesh, SelectMode mode) => mode == Mode
        ? this
        : mode switch
        {
            SelectMode.Edge => OfEdges(mesh, Edges),
            SelectMode.Face => OfFaces(mesh, Faces),
            _ => OfVertices(mesh, Vertices),
        };

    /// <summary>Everything that is not selected.</summary>
    public MeshSelection Inverted(EditMesh mesh) => Mode switch
    {
        SelectMode.Edge => OfEdges(mesh, mesh.Topology.Edges.Where(edge => !Edges.Contains(edge))),
        SelectMode.Face => OfFaces(mesh, Enumerable.Range(0, mesh.Faces.Length).Where(face => !Faces.Contains(face))),
        _ => OfVertices(mesh, Enumerable.Range(0, mesh.Vertices.Length).Where(vertex => !Vertices.Contains(vertex))),
    };

    /// <summary>One ring further out.</summary>
    public MeshSelection Grown(EditMesh mesh)
    {
        var topology = mesh.Topology;

        if (Mode == SelectMode.Face)
        {
            return OfFaces(mesh, Vertices.SelectMany(vertex => topology.FacesAt(vertex)));
        }

        var vertices = new HashSet<int>(Vertices);

        foreach (var vertex in Vertices)
        {
            foreach (var edge in topology.EdgesAt(vertex))
            {
                vertices.Add(edge.Other(vertex));
            }
        }

        return Mode == SelectMode.Edge
            ? OfEdges(mesh, Vertices.SelectMany(vertex => topology.EdgesAt(vertex)))
            : OfVertices(mesh, vertices);
    }

    /// <summary>One ring further in.</summary>
    public MeshSelection Shrunk(EditMesh mesh) => Inverted(mesh).Grown(mesh).Inverted(mesh);

    /// <summary>Everything connected to what is selected.</summary>
    public MeshSelection Linked(EditMesh mesh)
    {
        var seen = new HashSet<int>(Vertices);
        var pending = new Stack<int>(seen);

        while (pending.TryPop(out var vertex))
        {
            foreach (var edge in mesh.Topology.EdgesAt(vertex))
            {
                if (seen.Add(edge.Other(vertex)))
                {
                    pending.Push(edge.Other(vertex));
                }
            }
        }

        return OfVertices(mesh, seen).In(mesh, Mode);
    }
}
