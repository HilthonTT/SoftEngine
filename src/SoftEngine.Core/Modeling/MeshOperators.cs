using SoftEngine.Core.Diagnostics;
using System.Numerics;

namespace SoftEngine.Core.Modeling;

/// <summary>
/// The Edit Mode tools, each a function from a mesh and a selection to a new mesh and selection.
/// Null means the selection gives the tool nothing to work on.
/// </summary>
public static partial class MeshOperators
{
    /// <summary>
    /// Pulls the selection out as new geometry joined to the old by walls: the selected faces as
    /// one region, and any selected edges on their own. The new geometry starts where the old was,
    /// ready to be moved.
    /// </summary>
    public static MeshEdit? Extrude(EditMesh mesh, MeshSelection selection)
    {
        var topology = mesh.Topology;
        var region = selection.Faces;

        bool Leaves(EdgeKey edge) => topology.FacesAt(edge).Count(region.Contains) == 1;

        // Edges that no selected face accounts for become fins of their own.
        var fins = selection.Edges.Where(edge => !topology.FacesAt(edge).Any(region.Contains)).ToList();

        if (region.Count == 0 && fins.Count == 0)
        {
            return null;
        }

        var rim = new List<(int A, int B, int Face, int Corner)>();
        var attached = false;

        foreach (var f in region)
        {
            for (var i = 0; i < mesh.Faces[f].Count; i++)
            {
                var edge = mesh.Faces[f].Edge(i);

                if (Leaves(edge))
                {
                    rim.Add((mesh.Faces[f].Vertices[i], mesh.Faces[f].Vertices[mesh.Faces[f].Next(i)], f, i));
                    attached |= topology.FacesAt(edge).Count > 1;
                }
            }
        }

        var vertices = new List<Vector3>(mesh.Vertices);
        var copies = new Dictionary<int, int>();

        int Copy(int vertex)
        {
            if (!copies.TryGetValue(vertex, out var copy))
            {
                copies[vertex] = copy = vertices.Count;
                vertices.Add(mesh.Vertices[vertex]);
            }

            return copy;
        }

        // A sheet on its own keeps its original as the far side, so pulling out a plane gives a box.
        var keepsBack = rim.Count > 0 && !attached;

        foreach (var (a, b, _, _) in rim)
        {
            Copy(a);
            Copy(b);
        }

        if (keepsBack)
        {
            foreach (var vertex in region.SelectMany(f => mesh.Faces[f].Vertices))
            {
                Copy(vertex);
            }
        }

        var faces = new List<EditFace>(mesh.Faces.Length + rim.Count + fins.Count);
        var moved = new List<int>();

        for (var f = 0; f < mesh.Faces.Length; f++)
        {
            var face = mesh.Faces[f];

            if (!region.Contains(f))
            {
                faces.Add(face);
                continue;
            }

            moved.Add(faces.Count);
            faces.Add(face.With(Array.ConvertAll(face.Vertices, v => copies.GetValueOrDefault(v, v)), face.TexCoords));

            if (keepsBack)
            {
                faces.Add(face.Flipped());
            }
        }

        foreach (var (a, b, f, i) in rim)
        {
            faces.Add(Wall(mesh.Faces[f], i, [a, b, copies[b], copies[a]]));
        }

        var finEdges = new List<EdgeKey>();

        foreach (var fin in fins)
        {
            var (a, b) = (fin.A, fin.B);
            var source = topology.FacesAt(fin) is { Count: > 0 } sides ? mesh.Faces[sides[0]] : null;

            // Beside a face, run the other way along the edge so the two agree on which side is out.
            if (source is not null && source.Vertices[source.Next(Array.IndexOf(source.Vertices, a))] == b)
            {
                (a, b) = (b, a);
            }

            int[] corners = [a, b, Copy(b), Copy(a)];
            var corner = source is null ? 0 : Array.IndexOf(source.Vertices, b);

            faces.Add(source is null ? new EditFace(corners) : Wall(source, corner, corners));
            finEdges.Add(new EdgeKey(Copy(a), Copy(b)));
        }

        var built = new EditMesh([.. vertices], [.. faces]);

        var next = region.Count > 0 && fins.Count == 0
            ? MeshSelection.OfFaces(built, moved)
            : MeshSelection.OfEdges(built, finEdges.Concat(moved.SelectMany(f => EdgesOf(built.Faces[f]))));

        return new MeshEdit(built, next.In(built, selection.Mode));
    }

    private static IEnumerable<EdgeKey> EdgesOf(EditFace face) => Enumerable.Range(0, face.Count).Select(face.Edge);

    /// <summary>A new quad off one edge of a face, textured as a strip carried on from that edge.</summary>
    private static EditFace Wall(EditFace source, int corner, int[] vertices)
    {
        if (source.TexCoords is not { } uv)
        {
            return new EditFace(vertices, null, source.Color);
        }

        var (a, b) = (uv[corner], uv[source.Next(corner)]);
        var across = new Vector2(a.Y - b.Y, b.X - a.X);

        return new EditFace(vertices, [a, b, b - across, a - across], source.Color);
    }

    /// <summary>Shrinks the selected region inside itself, leaving a band of faces round it.</summary>
    public static MeshEdit? Inset(EditMesh mesh, MeshSelection selection, float thickness)
    {
        var region = selection.Faces;

        if (region.Count == 0)
        {
            return null;
        }

        var topology = mesh.Topology;
        var inward = new Dictionary<int, List<Vector3>>();
        var rim = new List<(int Face, int Corner)>();

        foreach (var f in region)
        {
            var face = mesh.Faces[f];
            var normal = mesh.FaceNormal(f);

            for (var i = 0; i < face.Count; i++)
            {
                if (topology.FacesAt(face.Edge(i)).Count(region.Contains) != 1)
                {
                    continue;
                }

                rim.Add((f, i));

                var (a, b) = (face.Vertices[i], face.Vertices[face.Next(i)]);
                var side = Vector3.Cross(normal, FaceCorner.Direction(mesh.Vertices[a], mesh.Vertices[b]));

                Note(a, side);
                Note(b, side);
            }
        }

        if (rim.Count == 0)
        {
            return null;
        }

        void Note(int vertex, Vector3 side)
        {
            if (!inward.TryGetValue(vertex, out var sides))
            {
                inward[vertex] = sides = [];
            }

            sides.Add(side);
        }

        var vertices = new List<Vector3>(mesh.Vertices);
        var inner = new Dictionary<int, int>();

        foreach (var (vertex, sides) in inward)
        {
            var offset = sides.Count == 2
                ? FaceCorner.Mitre(sides[0], sides[1])
                : sides.Aggregate(Vector3.Zero, (sum, side) => sum + side) / sides.Count;

            inner[vertex] = vertices.Count;
            vertices.Add(mesh.Vertices[vertex] + (offset * thickness));
        }

        var faces = (EditFace[])mesh.Faces.Clone();
        var texCoords = new Dictionary<(int Face, int Vertex), Vector2>();

        foreach (var f in region)
        {
            var face = mesh.Faces[f];
            var corners = (int[])face.Vertices.Clone();
            var uv = (Vector2[]?)face.TexCoords?.Clone();

            for (var i = 0; i < corners.Length; i++)
            {
                if (!inner.TryGetValue(corners[i], out var moved))
                {
                    continue;
                }

                if (FaceCorner.TexCoordAt(mesh, face, i, vertices[moved]) is { } at)
                {
                    uv![i] = at;
                    texCoords[(f, corners[i])] = at;
                }

                corners[i] = moved;
            }

            faces[f] = face.With(corners, uv);
        }

        var band = new List<EditFace>(rim.Count);

        foreach (var (f, i) in rim)
        {
            var face = mesh.Faces[f];
            var (a, b) = (face.Vertices[i], face.Vertices[face.Next(i)]);

            band.Add(face.With(
                [a, b, inner[b], inner[a]],
                face.TexCoords is { } uv ? [uv[i], uv[face.Next(i)], texCoords[(f, b)], texCoords[(f, a)]] : null));
        }

        var built = new EditMesh([.. vertices], [.. faces, .. band]);

        return new MeshEdit(built, MeshSelection.OfFaces(built, region).In(built, selection.Mode));
    }

    /// <summary>
    /// Splits every selected edge in half and the selected faces with it. A neighbour that only
    /// loses an edge to this gains a corner, so no crack opens beside the selection.
    /// </summary>
    public static MeshEdit? Subdivide(EditMesh mesh, MeshSelection selection)
    {
        var split = selection.Edges.Where(mesh.Topology.Contains).ToHashSet();

        if (split.Count == 0)
        {
            return null;
        }

        var vertices = new List<Vector3>(mesh.Vertices);
        var middle = new Dictionary<EdgeKey, int>(split.Count);

        foreach (var edge in split)
        {
            middle[edge] = vertices.Count;
            vertices.Add((mesh.Vertices[edge.A] + mesh.Vertices[edge.B]) * 0.5f);
        }

        var faces = new List<EditFace>(mesh.Faces.Length * 2);
        var chosen = new List<int>();

        for (var f = 0; f < mesh.Faces.Length; f++)
        {
            var face = mesh.Faces[f];

            if (!selection.Faces.Contains(f))
            {
                faces.Add(WithPoints(face, edge => middle.TryGetValue(edge, out var point) ? [point] : []));
                continue;
            }

            var first = faces.Count;
            var uv = face.TexCoords;

            if (face.Count == 3)
            {
                int[] m = [middle[face.Edge(0)], middle[face.Edge(1)], middle[face.Edge(2)]];
                Vector2[]? half = uv is null ? null : [(uv[0] + uv[1]) / 2f, (uv[1] + uv[2]) / 2f, (uv[2] + uv[0]) / 2f];

                for (var i = 0; i < 3; i++)
                {
                    var previous = face.Previous(i);
                    faces.Add(face.With([face.Vertices[i], m[i], m[previous]], uv is null ? null : [uv[i], half![i], half[previous]]));
                }

                faces.Add(face.With(m, half));
            }
            else
            {
                var center = vertices.Count;
                vertices.Add(mesh.FaceCenter(f));

                var uvCenter = uv is null ? Vector2.Zero : uv.Aggregate(Vector2.Zero, (sum, at) => sum + at) / uv.Length;

                for (var i = 0; i < face.Count; i++)
                {
                    var (next, previous) = (face.Next(i), face.Previous(i));

                    faces.Add(face.With(
                        [face.Vertices[i], middle[face.Edge(i)], center, middle[face.Edge(previous)]],
                        uv is null ? null : [uv[i], (uv[i] + uv[next]) / 2f, uvCenter, (uv[i] + uv[previous]) / 2f]));
                }
            }

            chosen.AddRange(Enumerable.Range(first, faces.Count - first));
        }

        var built = new EditMesh([.. vertices], [.. faces]);

        var halves = split.SelectMany(edge => new[] { new EdgeKey(edge.A, middle[edge]), new EdgeKey(middle[edge], edge.B) });
        var next2 = MeshSelection.OfEdges(built, halves.Concat(chosen.SelectMany(f => EdgesOf(built.Faces[f]))));

        return new MeshEdit(built, next2.In(built, selection.Mode));
    }

    /// <summary>
    /// The same face with points added along its edges. The callback lists an edge's points from
    /// its lower-numbered vertex to its higher; they are assumed evenly spaced for the texture.
    /// </summary>
    private static EditFace WithPoints(EditFace face, Func<EdgeKey, IReadOnlyList<int>> pointsOn)
    {
        var corners = new List<int>(face.Count + 2);
        var uv = face.TexCoords is null ? null : new List<Vector2>(face.Count + 2);

        for (var i = 0; i < face.Count; i++)
        {
            corners.Add(face.Vertices[i]);
            uv?.Add(face.TexCoords![i]);

            var edge = face.Edge(i);
            var points = pointsOn(edge);

            for (var p = 0; p < points.Count; p++)
            {
                corners.Add(face.Vertices[i] == edge.A ? points[p] : points[points.Count - 1 - p]);
                uv?.Add(Vector2.Lerp(face.TexCoords![i], face.TexCoords[face.Next(i)], (p + 1f) / (points.Count + 1f)));
            }
        }

        return corners.Count == face.Count ? face : face.With([.. corners], uv?.ToArray());
    }

    /// <summary>
    /// The ring of edges a loop cut from this one would cross: opposite sides of quads, both ways,
    /// until the ring closes or meets something that is not a quad. Empty for a ring that crosses itself.
    /// </summary>
    public static IReadOnlyList<EdgeKey> EdgeRing(EditMesh mesh, EdgeKey start) => WalkRing(mesh, start)?.Edges ?? [];

    private static (List<EdgeKey> Edges, Dictionary<int, int> Faces)? WalkRing(EditMesh mesh, EdgeKey start)
    {
        var topology = mesh.Topology;

        if (!topology.Contains(start) || topology.FacesAt(start).Count > 2)
        {
            return null;
        }

        var ring = new List<EdgeKey> { start };
        var seen = new HashSet<EdgeKey> { start };

        // Which corner of each crossed quad begins the edge the ring entered by.
        var crossed = new Dictionary<int, int>();

        foreach (var first in topology.FacesAt(start))
        {
            var (edge, f) = (start, first);

            while (mesh.Faces[f].Count == 4 && !crossed.ContainsKey(f))
            {
                var face = mesh.Faces[f];
                var corner = Enumerable.Range(0, 4).First(i => face.Edge(i) == edge);
                var opposite = face.Edge((corner + 2) % 4);

                crossed[f] = corner;

                if (!seen.Add(opposite))
                {
                    break;
                }

                ring.Add(opposite);
                edge = opposite;

                var sides = topology.FacesAt(edge);

                if (sides.Count != 2)
                {
                    break;
                }

                f = sides[0] == f ? sides[1] : sides[0];
            }
        }

        // Every quad on the ring has exactly the two crossed edges in it, or the ring runs back
        // over itself and its cuts would have to meet in the middle of a face.
        foreach (var (f, _) in crossed)
        {
            if (Enumerable.Range(0, 4).Count(i => seen.Contains(mesh.Faces[f].Edge(i))) != 2)
            {
                return null;
            }
        }

        return (ring, crossed);
    }

    /// <summary>Cuts new edge loops across the ring of quads an edge belongs to, evenly spaced.</summary>
    public static MeshEdit? LoopCut(EditMesh mesh, EdgeKey start, int cuts, SelectMode mode = SelectMode.Edge)
    {
        if (cuts < 1 || WalkRing(mesh, start) is not { } ring || ring.Faces.Count == 0)
        {
            return null;
        }

        var vertices = new List<Vector3>(mesh.Vertices);
        var points = new Dictionary<EdgeKey, int[]>();

        foreach (var edge in ring.Edges)
        {
            var along = new int[cuts];

            for (var c = 0; c < cuts; c++)
            {
                along[c] = vertices.Count;
                vertices.Add(Vector3.Lerp(mesh.Vertices[edge.A], mesh.Vertices[edge.B], (c + 1f) / (cuts + 1f)));
            }

            points[edge] = along;
        }

        // An edge's points and both ends, starting from a named end.
        int[] Rail(int from, int to)
        {
            var edge = new EdgeKey(from, to);
            int[] rail = [edge.A, .. points[edge], edge.B];

            if (from != edge.A)
            {
                Array.Reverse(rail);
            }

            return rail;
        }

        var faces = new List<EditFace>(mesh.Faces.Length + (ring.Faces.Count * cuts));
        var loops = new List<EdgeKey>();

        for (var f = 0; f < mesh.Faces.Length; f++)
        {
            var face = mesh.Faces[f];

            if (!ring.Faces.TryGetValue(f, out var k))
            {
                faces.Add(WithPoints(face, edge => points.TryGetValue(edge, out var along) ? along : []));
                continue;
            }

            int[] c = [k, (k + 1) % 4, (k + 2) % 4, (k + 3) % 4];
            var near = Rail(face.Vertices[c[0]], face.Vertices[c[1]]);
            var far = Rail(face.Vertices[c[3]], face.Vertices[c[2]]);

            for (var i = 0; i <= cuts; i++)
            {
                var (t0, t1) = (i / (cuts + 1f), (i + 1f) / (cuts + 1f));

                faces.Add(face.With(
                    [near[i], near[i + 1], far[i + 1], far[i]],
                    face.TexCoords is not { } uv ? null :
                    [
                        Vector2.Lerp(uv[c[0]], uv[c[1]], t0), Vector2.Lerp(uv[c[0]], uv[c[1]], t1),
                        Vector2.Lerp(uv[c[3]], uv[c[2]], t1), Vector2.Lerp(uv[c[3]], uv[c[2]], t0),
                    ]));

                if (i > 0)
                {
                    loops.Add(new EdgeKey(near[i], far[i]));
                }
            }
        }

        var built = new EditMesh([.. vertices], [.. faces]);
        var selected = MeshSelection.OfEdges(built, loops);

        return new MeshEdit(built, mode == SelectMode.Vertex ? selected.In(built, mode) : selected);
    }

    /// <summary>The loop of edges running on from this one, straight across each four-way crossing.</summary>
    public static IReadOnlyList<EdgeKey> EdgeLoop(EditMesh mesh, EdgeKey start)
    {
        var topology = mesh.Topology;

        if (!topology.Contains(start))
        {
            return [];
        }

        var loop = new List<EdgeKey> { start };
        var seen = new HashSet<EdgeKey> { start };
        var open = topology.FacesAt(start).Count == 1;

        foreach (var end in new[] { start.A, start.B })
        {
            var (edge, vertex) = (start, end);

            while (true)
            {
                var beside = topology.FacesAt(edge);

                var onward = open
                    ? topology.EdgesAt(vertex).Where(next => next != edge && topology.FacesAt(next).Count == 1).ToList()
                    : topology.EdgesAt(vertex).Count == 4
                        ? topology.EdgesAt(vertex).Where(next => next != edge && !topology.FacesAt(next).Any(beside.Contains)).ToList()
                        : [];

                if (onward.Count != 1 || !seen.Add(onward[0]))
                {
                    break;
                }

                edge = onward[0];
                vertex = edge.Other(vertex);
                loop.Add(edge);
            }
        }

        return loop;
    }
}
