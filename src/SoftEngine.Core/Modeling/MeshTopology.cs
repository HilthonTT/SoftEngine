namespace SoftEngine.Core.Modeling;

/// <summary>What touches what in an <see cref="EditMesh"/>.</summary>
public sealed class MeshTopology
{
    private readonly Dictionary<EdgeKey, List<int>> _edgeFaces = [];
    private readonly List<int>[] _vertexFaces;
    private readonly List<EdgeKey>[] _vertexEdges;

    internal MeshTopology(EditMesh mesh)
    {
        _vertexFaces = new List<int>[mesh.Vertices.Length];
        _vertexEdges = new List<EdgeKey>[mesh.Vertices.Length];

        for (var i = 0; i < _vertexFaces.Length; i++)
        {
            _vertexFaces[i] = [];
            _vertexEdges[i] = [];
        }

        var edges = new List<EdgeKey>();

        for (var f = 0; f < mesh.Faces.Length; f++)
        {
            var face = mesh.Faces[f];

            for (var i = 0; i < face.Count; i++)
            {
                _vertexFaces[face.Vertices[i]].Add(f);

                var edge = face.Edge(i);

                if (!_edgeFaces.TryGetValue(edge, out var faces))
                {
                    _edgeFaces[edge] = faces = new List<int>(2);
                    edges.Add(edge);
                    _vertexEdges[edge.A].Add(edge);
                    _vertexEdges[edge.B].Add(edge);
                }

                faces.Add(f);
            }
        }

        Edges = edges;
    }

    /// <summary>Every edge once, in the order the faces first name them.</summary>
    public IReadOnlyList<EdgeKey> Edges { get; }

    public IReadOnlyList<int> FacesAt(EdgeKey edge) => _edgeFaces.TryGetValue(edge, out var faces) ? faces : [];

    public IReadOnlyList<int> FacesAt(int vertex) => _vertexFaces[vertex];

    public IReadOnlyList<EdgeKey> EdgesAt(int vertex) => _vertexEdges[vertex];

    public bool Contains(EdgeKey edge) => _edgeFaces.ContainsKey(edge);
}
