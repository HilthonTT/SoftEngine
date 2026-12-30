using System.Numerics;

namespace SoftEngine.Core.Modeling.Modifiers;

/// <summary>Catmull-Clark subdivision: every face into quads, and the surface rounded off.</summary>
public sealed record SubdivisionModifier(int Levels = 1) : MeshModifier
{
    public const int MaxLevels = 6;

    public override string Name => "Subdivision Surface";

    public override EditMesh Apply(EditMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh, nameof(mesh));

        for (var level = 0; level < System.Math.Min(Levels, MaxLevels); level++)
        {
            if (mesh.Faces.Sum(face => (long)face.Count) > MaxFaces)
            {
                break;
            }

            mesh = Subdivide(mesh);
        }

        return mesh;
    }

    private static EditMesh Subdivide(EditMesh mesh)
    {
        var topology = mesh.Topology;
        var source = mesh.Vertices;
        var edges = topology.Edges;

        // Old vertices first, then one per edge, then one per face.
        var points = new Vector3[source.Length + edges.Count + mesh.Faces.Length];
        var facePoint = source.Length + edges.Count;
        var edgePoint = new Dictionary<EdgeKey, int>(edges.Count);

        for (var f = 0; f < mesh.Faces.Length; f++)
        {
            points[facePoint + f] = mesh.FaceCenter(f);
        }

        for (var e = 0; e < edges.Count; e++)
        {
            var edge = edges[e];
            var sides = topology.FacesAt(edge);
            var middle = (source[edge.A] + source[edge.B]) * 0.5f;

            edgePoint[edge] = source.Length + e;

            points[source.Length + e] = sides.Count == 2
                ? (middle * 2f + points[facePoint + sides[0]] + points[facePoint + sides[1]]) * 0.25f
                : middle;
        }

        for (var v = 0; v < source.Length; v++)
        {
            points[v] = MoveVertex(mesh, v, points, facePoint);
        }

        var faces = new List<EditFace>(mesh.Faces.Sum(face => face.Count));

        for (var f = 0; f < mesh.Faces.Length; f++)
        {
            var face = mesh.Faces[f];
            var uv = face.TexCoords;
            var center = uv is null ? Vector2.Zero : uv.Aggregate(Vector2.Zero, (sum, at) => sum + at) / uv.Length;

            for (var i = 0; i < face.Count; i++)
            {
                var (next, previous) = (face.Next(i), face.Previous(i));

                faces.Add(face.With(
                    [face.Vertices[i], edgePoint[face.Edge(i)], facePoint + f, edgePoint[face.Edge(previous)]],
                    uv is null ? null : [uv[i], (uv[i] + uv[next]) * 0.5f, center, (uv[i] + uv[previous]) * 0.5f]));
            }
        }

        return new EditMesh(points, [.. faces]);
    }

    private static Vector3 MoveVertex(EditMesh mesh, int vertex, Vector3[] points, int facePoint)
    {
        var topology = mesh.Topology;
        var edges = topology.EdgesAt(vertex);
        var at = mesh.Vertices[vertex];

        if (edges.Count == 0)
        {
            return at;
        }

        var rim = Vector3.Zero;
        var rims = 0;
        var middles = Vector3.Zero;

        foreach (var edge in edges)
        {
            var other = mesh.Vertices[edge.Other(vertex)];
            middles += (at + other) * 0.5f;

            if (topology.FacesAt(edge).Count != 2)
            {
                rim += other;
                rims++;
            }
        }

        // On an open edge the outline is its own curve, whatever the surface beside it does.
        if (rims > 0)
        {
            return rims == 2 ? (at * 0.75f) + (rim * 0.125f) : at;
        }

        var faces = topology.FacesAt(vertex);
        var centers = Vector3.Zero;

        foreach (var face in faces)
        {
            centers += points[facePoint + face];
        }

        var n = (float)edges.Count;

        return ((centers / faces.Count) + (middles * 2f / n) + (at * (n - 3f))) / n;
    }
}
