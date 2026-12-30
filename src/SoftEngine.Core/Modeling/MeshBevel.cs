using System.Numerics;

namespace SoftEngine.Core.Modeling;

/// <summary>Replaces edges with a strip of face: a chamfer.</summary>
/// <remarks>
/// Every face corner at a bevelled vertex is pulled back on its own: along the edge it keeps when
/// one of its two is bevelled, in from both when both are. Faces either side of an edge that is
/// kept pull back to the same point on it, so nothing tears. What is then missing is one quad for
/// each bevelled edge and, where three or more of the new points meet, a cap.
/// </remarks>
public static class MeshBevel
{
    public static MeshEdit? Bevel(EditMesh mesh, MeshSelection selection, float width)
    {
        ArgumentNullException.ThrowIfNull(mesh, nameof(mesh));
        ArgumentNullException.ThrowIfNull(selection, nameof(selection));

        var topology = mesh.Topology;
        var bevelled = selection.Edges.Where(edge => topology.FacesAt(edge).Count == 2 && Opposed(mesh, edge)).ToHashSet();

        if (bevelled.Count == 0 || !(width > 0f))
        {
            return null;
        }

        var vertices = new List<Vector3>(mesh.Vertices);
        var slides = Slides(mesh, bevelled, width, vertices);
        var touched = bevelled.SelectMany(edge => new[] { edge.A, edge.B }).ToHashSet();

        var faces = new List<EditFace>(mesh.Faces.Length + bevelled.Count);

        // For each vertex, the directed edges the new faces leave open round it.
        var gaps = new Dictionary<int, List<(int From, int To)>>();

        // Where each face's outline leaves and arrives at a bevelled edge.
        var starts = new Dictionary<(int Face, EdgeKey Edge), int>();
        var ends = new Dictionary<(int Face, EdgeKey Edge), int>();

        for (var f = 0; f < mesh.Faces.Length; f++)
        {
            var face = mesh.Faces[f];

            if (!Array.Exists(face.Vertices, touched.Contains))
            {
                faces.Add(face);
                continue;
            }

            var corners = new List<int>();
            var uv = face.TexCoords is null ? null : new List<Vector2>();

            for (var i = 0; i < face.Count; i++)
            {
                var vertex = face.Vertices[i];
                var (before, after) = (face.Edge(face.Previous(i)), face.Edge(i));
                var points = CornerPoints(mesh, f, i, bevelled, slides, vertices, width);

                if (points.Length == 2)
                {
                    Gap(vertex, points[0], points[1]);
                }

                ends[(f, before)] = points[0];
                starts[(f, after)] = points[^1];

                foreach (var point in points)
                {
                    corners.Add(point);
                    uv?.Add(FaceCorner.TexCoordAt(mesh, face, i, vertices[point])!.Value);
                }
            }

            faces.Add(face.With([.. corners], uv?.ToArray()));
        }

        var made = new List<int>();

        foreach (var edge in bevelled)
        {
            var sides = topology.FacesAt(edge);
            var (f, g) = (sides[0], sides[1]);
            var corner = Enumerable.Range(0, mesh.Faces[f].Count).First(i => mesh.Faces[f].Edge(i) == edge);
            var (a, b) = (mesh.Faces[f].Vertices[corner], mesh.Faces[f].Vertices[mesh.Faces[f].Next(corner)]);

            var (fa, fb) = (starts[(f, edge)], ends[(f, edge)]);
            var (gb, ga) = (starts[(g, edge)], ends[(g, edge)]);

            Gap(a, fa, ga);
            Gap(b, gb, fb);

            Add([fb, fa, ga, gb], mesh.Faces[f]);
        }

        foreach (var (vertex, open) in gaps)
        {
            var source = mesh.Faces[topology.FacesAt(vertex)[0]];

            foreach (var loop in Close(open))
            {
                Add(loop, source);
            }
        }

        var built = MeshOperators.Compact(mesh, vertices, [.. faces]);

        // Compacting keeps the order of faces, so their numbers carry over.
        return new MeshEdit(built, MeshSelection.OfFaces(built, made).In(built, selection.Mode));

        void Gap(int vertex, int from, int to)
        {
            if (from == to)
            {
                return;
            }

            if (!gaps.TryGetValue(vertex, out var open))
            {
                gaps[vertex] = open = [];
            }

            if (!open.Remove((to, from)))
            {
                open.Add((from, to));
            }
        }

        void Add(int[] outline, EditFace source)
        {
            var corners = outline.Where((v, i) => v != outline[(i + 1) % outline.Length]).ToArray();

            if (corners.Length < 3 || corners.Distinct().Count() != corners.Length)
            {
                return;
            }

            made.Add(faces.Count);
            faces.Add(new EditFace(
                corners,
                source.TexCoords is null ? null : Array.ConvertAll(corners, _ => source.TexCoords[0]),
                source.Color,
                source.Smooth));
        }
    }

    /// <summary>Whether the two faces run opposite ways along the edge, as they must to have an outside between them.</summary>
    private static bool Opposed(EditMesh mesh, EdgeKey edge)
    {
        var sides = mesh.Topology.FacesAt(edge);

        return sides[0] != sides[1] && Forward(sides[0]) != Forward(sides[1]);

        bool Forward(int f)
        {
            var face = mesh.Faces[f];
            return face.Vertices[face.Next(Array.IndexOf(face.Vertices, edge.A))] == edge.B;
        }
    }

    /// <summary>The points pulled back along edges that are kept, by which end they are pulled back from.</summary>
    private static Dictionary<(int Vertex, EdgeKey Edge), int> Slides(
        EditMesh mesh, HashSet<EdgeKey> bevelled, float width, List<Vector3> vertices)
    {
        var slides = new Dictionary<(int, EdgeKey), int>();

        foreach (var face in mesh.Faces)
        {
            for (var i = 0; i < face.Count; i++)
            {
                var (before, after) = (face.Edge(face.Previous(i)), face.Edge(i));

                if (bevelled.Contains(before) == bevelled.Contains(after))
                {
                    continue;
                }

                var (cut, kept) = bevelled.Contains(before) ? (before, after) : (after, before);
                var vertex = face.Vertices[i];

                if (slides.ContainsKey((vertex, kept)))
                {
                    continue;
                }

                var at = mesh.Vertices[vertex];
                var along = mesh.Vertices[kept.Other(vertex)] - at;
                var length = along.Length();
                var direction = FaceCorner.Direction(Vector3.Zero, along);
                var across = FaceCorner.Direction(at, mesh.Vertices[cut.Other(vertex)]);

                // Far enough along the kept edge to be a width from the cut one, and never past
                // the middle, where the other end's cut would cross it.
                var sine = Vector3.Cross(direction, across).Length();
                var distance = MathF.Min(width / MathF.Max(sine, 0.1f), length * 0.49f);

                slides[(vertex, kept)] = vertices.Count;
                vertices.Add(at + (direction * distance));
            }
        }

        return slides;
    }

    private static int[] CornerPoints(
        EditMesh mesh, int f, int i, HashSet<EdgeKey> bevelled,
        Dictionary<(int Vertex, EdgeKey Edge), int> slides, List<Vector3> vertices, float width)
    {
        var face = mesh.Faces[f];
        var vertex = face.Vertices[i];
        var (before, after) = (face.Edge(face.Previous(i)), face.Edge(i));

        switch (bevelled.Contains(before), bevelled.Contains(after))
        {
            case (true, false):
                return [slides[(vertex, after)]];

            case (false, true):
                return [slides[(vertex, before)]];

            case (true, true):
            {
                var at = mesh.Vertices[vertex];
                var normal = mesh.FaceNormal(f);
                var previous = mesh.Vertices[before.Other(vertex)];
                var next = mesh.Vertices[after.Other(vertex)];

                var offset = FaceCorner.Mitre(
                    Vector3.Cross(normal, FaceCorner.Direction(previous, at)),
                    Vector3.Cross(normal, FaceCorner.Direction(at, next)));

                var reach = MathF.Min(Vector3.Distance(at, previous), Vector3.Distance(at, next)) * 0.49f;

                vertices.Add(at + (offset * MathF.Min(width, reach)));
                return [vertices.Count - 1];
            }

            default:
                int[] ends =
                [
                    slides.GetValueOrDefault((vertex, before), vertex),
                    slides.GetValueOrDefault((vertex, after), vertex),
                ];

                return ends[0] == ends[1] ? [ends[0]] : ends;
        }
    }

    /// <summary>Follows the open edges backwards into closed outlines.</summary>
    private static IEnumerable<int[]> Close(List<(int From, int To)> open)
    {
        var next = new Dictionary<int, int>();

        foreach (var (from, to) in open)
        {
            next[to] = from;
        }

        while (next.Count > 0)
        {
            var start = next.Keys.First();
            var loop = new List<int>();
            var at = start;

            while (next.Remove(at, out var step))
            {
                loop.Add(at);
                at = step;
            }

            if (at == start && loop.Count >= 3)
            {
                yield return [.. loop];
            }
        }
    }
}
