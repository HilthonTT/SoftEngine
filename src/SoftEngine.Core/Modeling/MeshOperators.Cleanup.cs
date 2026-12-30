using System.Numerics;

namespace SoftEngine.Core.Modeling;

public static partial class MeshOperators
{
    /// <summary>
    /// Deletes what is selected, in the terms it was selected in: vertices take every face that
    /// uses them, edges the faces either side, faces only themselves.
    /// </summary>
    public static MeshEdit? Delete(EditMesh mesh, MeshSelection selection, SelectMode what)
    {
        if (selection.IsEmpty)
        {
            return null;
        }

        Func<EditFace, int, bool> goes = what switch
        {
            SelectMode.Vertex => (face, _) => Array.Exists(face.Vertices, selection.Vertices.Contains),
            SelectMode.Edge => (face, _) => EdgesOf(face).Any(selection.Edges.Contains),
            _ => (_, f) => selection.Faces.Contains(f),
        };

        var faces = mesh.Faces.Where((face, f) => !goes(face, f)).ToArray();

        if (faces.Length == mesh.Faces.Length && what != SelectMode.Vertex)
        {
            return null;
        }

        var built = Compact(mesh, mesh.Vertices, faces, v => what == SelectMode.Vertex && selection.Vertices.Contains(v));

        return new MeshEdit(built, MeshSelection.None(selection.Mode));
    }

    /// <summary>
    /// Drops the vertices that lost their last face, renumbering the rest. One that never had a
    /// face stays, unless it is named as going too.
    /// </summary>
    internal static EditMesh Compact(EditMesh before, IReadOnlyList<Vector3> vertices, EditFace[] faces, Func<int, bool>? goes = null)
    {
        var used = new bool[vertices.Count];

        foreach (var face in faces)
        {
            foreach (var vertex in face.Vertices)
            {
                used[vertex] = true;
            }
        }

        var map = new int[vertices.Count];
        var kept = new List<Vector3>(vertices.Count);

        for (var v = 0; v < map.Length; v++)
        {
            var loose = v < before.Vertices.Length && before.Topology.FacesAt(v).Count == 0;

            if (!used[v] && (!loose || goes?.Invoke(v) == true))
            {
                map[v] = -1;
                continue;
            }

            map[v] = kept.Count;
            kept.Add(vertices[v]);
        }

        return new EditMesh(
            [.. kept],
            Array.ConvertAll(faces, face => face.With(Array.ConvertAll(face.Vertices, v => map[v]), face.TexCoords)));
    }

    /// <summary>Joins the faces either side of each selected edge into one.</summary>
    public static MeshEdit? DissolveEdges(EditMesh mesh, MeshSelection selection)
    {
        var faces = new List<EditFace?>(mesh.Faces);
        var owner = Enumerable.Range(0, mesh.Faces.Length).ToArray();
        var touched = new HashSet<int>();

        int Owner(int face)
        {
            while (owner[face] != face)
            {
                face = owner[face];
            }

            return face;
        }

        foreach (var edge in selection.Edges)
        {
            if (mesh.Topology.FacesAt(edge) is not { Count: 2 } sides)
            {
                continue;
            }

            var (f, g) = (Owner(sides[0]), Owner(sides[1]));

            if (f == g || Join(faces[f]!, faces[g]!) is not { } joined)
            {
                continue;
            }

            faces[f] = joined;
            faces[g] = null;
            owner[g] = f;
            touched.Add(edge.A);
            touched.Add(edge.B);
        }

        if (touched.Count == 0)
        {
            return null;
        }

        var left = faces.OfType<EditFace>().ToList();
        var valence = new Dictionary<int, HashSet<int>>();

        foreach (var face in left)
        {
            for (var i = 0; i < face.Count; i++)
            {
                if (touched.Contains(face.Vertices[i]))
                {
                    if (!valence.TryGetValue(face.Vertices[i], out var ends))
                    {
                        valence[face.Vertices[i]] = ends = [];
                    }

                    ends.Add(face.Vertices[face.Next(i)]);
                    ends.Add(face.Vertices[face.Previous(i)]);
                }
            }
        }

        // A vertex left in the middle of a straight run did its job for the edges now gone. It
        // stays where dropping it would leave some face with fewer than three corners.
        var spare = valence.Where(entry => entry.Value.Count == 2).Select(entry => entry.Key).ToHashSet();

        foreach (var face in left)
        {
            if (face.Vertices.Count(v => !spare.Contains(v)) < 3)
            {
                spare.ExceptWith(face.Vertices);
            }
        }

        var trimmed = left.Select(face =>
        {
            var keep = Enumerable.Range(0, face.Count).Where(i => !spare.Contains(face.Vertices[i])).ToArray();

            return keep.Length == face.Count
                ? face
                : face.With([.. keep.Select(i => face.Vertices[i])], face.TexCoords is { } uv ? [.. keep.Select(i => uv[i])] : null);
        }).ToArray();

        return new MeshEdit(Compact(mesh, mesh.Vertices, trimmed), MeshSelection.None(selection.Mode));
    }

    /// <summary>One outline round two faces, dropping the whole run of edges they share; null if that is not one run.</summary>
    private static EditFace? Join(EditFace a, EditFace b)
    {
        var shared = new HashSet<EdgeKey>(EdgesOf(a));
        shared.IntersectWith(EdgesOf(b));

        // Where a's outline comes off the shared run: this corner's edge is a's own, the last was not.
        var starts = Enumerable.Range(0, a.Count)
            .Where(i => !shared.Contains(a.Edge(i)) && shared.Contains(a.Edge(a.Previous(i)))).ToList();

        if (starts.Count != 1)
        {
            return null;
        }

        var corners = new List<int>();
        var uv = a.TexCoords is not null && b.TexCoords is not null ? new List<Vector2>() : null;

        void Walk(EditFace face, int from)
        {
            for (var i = from; !shared.Contains(face.Edge(i)); i = face.Next(i))
            {
                corners.Add(face.Vertices[i]);
                uv?.Add(face.TexCoords![i]);
            }
        }

        Walk(a, starts[0]);

        var end = b.Vertices.Length;

        for (var i = 0; i < b.Count; i++)
        {
            if (!shared.Contains(b.Edge(i)) && shared.Contains(b.Edge(b.Previous(i))))
            {
                end = i;
            }
        }

        if (end == b.Vertices.Length)
        {
            return null;
        }

        Walk(b, end);

        return corners.Count >= 3 && corners.Distinct().Count() == corners.Count ? a.With([.. corners], uv?.ToArray()) : null;
    }

    /// <summary>Draws the selected vertices together into one at their middle.</summary>
    public static MeshEdit? MergeAtCenter(EditMesh mesh, MeshSelection selection)
    {
        if (selection.Vertices.Count < 2)
        {
            return null;
        }

        var center = Center(mesh, selection);
        var target = selection.Vertices.Min();
        var map = Enumerable.Range(0, mesh.Vertices.Length).Select(v => selection.Vertices.Contains(v) ? target : v).ToArray();

        var vertices = (Vector3[])mesh.Vertices.Clone();
        vertices[target] = center;

        return Collapse(mesh, vertices, map, selection.Mode);
    }

    /// <summary>Joins selected vertices that are within a distance of each other.</summary>
    public static MeshEdit? MergeByDistance(EditMesh mesh, MeshSelection selection, float distance)
    {
        var chosen = selection.Vertices.Order().ToArray();
        var (kept, welded) = EditMeshConverter.Weld(Array.ConvertAll(chosen, v => mesh.Vertices[v]), distance);

        if (kept.Length == chosen.Length)
        {
            return null;
        }

        var map = Enumerable.Range(0, mesh.Vertices.Length).ToArray();
        var first = new int[kept.Length];
        Array.Fill(first, -1);

        for (var i = 0; i < chosen.Length; i++)
        {
            if (first[welded[i]] < 0)
            {
                first[welded[i]] = chosen[i];
            }

            map[chosen[i]] = first[welded[i]];
        }

        return Collapse(mesh, mesh.Vertices, map, selection.Mode);
    }

    private static MeshEdit Collapse(EditMesh mesh, Vector3[] vertices, int[] map, SelectMode mode)
    {
        var faces = new List<EditFace>(mesh.Faces.Length);
        var outlines = new HashSet<string>();

        foreach (var face in mesh.Faces)
        {
            var corners = new List<int>(face.Count);
            var uv = face.TexCoords is null ? null : new List<Vector2>(face.Count);

            for (var i = 0; i < face.Count; i++)
            {
                if (map[face.Vertices[i]] == map[face.Vertices[face.Next(i)]])
                {
                    continue;
                }

                corners.Add(map[face.Vertices[i]]);
                uv?.Add(face.TexCoords![i]);
            }

            // Two faces folded onto the same corners would flicker against each other.
            if (corners.Count < 3 || corners.Distinct().Count() != corners.Count ||
                !outlines.Add(string.Join(',', corners.Order())))
            {
                continue;
            }

            faces.Add(corners.Count == face.Count ? face.With([.. corners], face.TexCoords) : face.With([.. corners], uv?.ToArray()));
        }

        // The merged-away vertices count as used before, so Compact drops them; a loose one that
        // was merged into another goes the same way.
        var built = Compact(mesh, vertices, [.. faces], v => map[v] != v);

        return new MeshEdit(built, MeshSelection.None(mode));
    }

    /// <summary>Fills the selected vertices with one face.</summary>
    public static MeshEdit? MakeFace(EditMesh mesh, MeshSelection selection)
    {
        if (selection.Vertices.Count < 3)
        {
            return null;
        }

        var corners = OutlineOf(selection) ?? AroundCenter(mesh, selection);

        if (corners is null || Array.Exists(mesh.Faces, face => face.Count == corners.Length && face.Vertices.All(corners.Contains)))
        {
            return null;
        }

        // Face the way the neighbours do: across a shared edge, theirs runs the other way.
        var agree = 0;
        EditFace? beside = null;

        for (var i = 0; i < corners.Length; i++)
        {
            var (a, b) = (corners[i], corners[(i + 1) % corners.Length]);

            foreach (var f in mesh.Topology.FacesAt(new EdgeKey(a, b)))
            {
                beside ??= mesh.Faces[f];
                var at = Array.IndexOf(mesh.Faces[f].Vertices, a);
                agree += mesh.Faces[f].Vertices[mesh.Faces[f].Next(at)] == b ? -1 : 1;
            }
        }

        if (agree < 0)
        {
            Array.Reverse(corners);
        }

        var built = new EditMesh(mesh.Vertices, [.. mesh.Faces, new EditFace(corners, null, beside?.Color, beside?.Smooth ?? false)]);

        return new MeshEdit(built, MeshSelection.OfFaces(built, [built.Faces.Length - 1]).In(built, selection.Mode));
    }

    /// <summary>The selected edges as one closed loop, when that is what they are.</summary>
    private static int[]? OutlineOf(MeshSelection selection)
    {
        if (selection.Edges.Count != selection.Vertices.Count)
        {
            return null;
        }

        var next = selection.Vertices.ToDictionary(v => v, _ => new List<int>(2));

        foreach (var edge in selection.Edges)
        {
            next[edge.A].Add(edge.B);
            next[edge.B].Add(edge.A);
        }

        if (next.Values.Any(ends => ends.Count != 2))
        {
            return null;
        }

        var loop = new List<int> { selection.Vertices.Min() };
        var previous = -1;

        while (true)
        {
            var at = loop[^1];
            var step = next[at][0] != previous ? next[at][0] : next[at][1];

            if (step == loop[0])
            {
                break;
            }

            previous = at;
            loop.Add(step);
        }

        return loop.Count == selection.Vertices.Count ? [.. loop] : null;
    }

    private static int[]? AroundCenter(EditMesh mesh, MeshSelection selection)
    {
        var center = Center(mesh, selection);
        var points = selection.Vertices.Order().ToArray();

        var first = points.MaxBy(v => Vector3.DistanceSquared(mesh.Vertices[v], center));
        var u = FaceCorner.Direction(center, mesh.Vertices[first]);

        var normal = points
            .Select(v => Vector3.Cross(u, mesh.Vertices[v] - center))
            .MaxBy(cross => cross.LengthSquared());

        if (normal.LengthSquared() < 1e-20f)
        {
            return null;
        }

        var w = Vector3.Cross(Vector3.Normalize(normal), u);

        return [.. points.OrderBy(v => MathF.Atan2(Vector3.Dot(mesh.Vertices[v] - center, w), Vector3.Dot(mesh.Vertices[v] - center, u)))];
    }

    public static Vector3 Center(EditMesh mesh, MeshSelection selection)
    {
        if (selection.Vertices.Count == 0)
        {
            return Vector3.Zero;
        }

        return selection.Vertices.Aggregate(Vector3.Zero, (sum, v) => sum + mesh.Vertices[v]) / selection.Vertices.Count;
    }

    /// <summary>The direction the selection faces, for extruding along; zero when it has none.</summary>
    public static Vector3 AverageNormal(EditMesh mesh, MeshSelection selection)
    {
        var sum = selection.Faces.Aggregate(Vector3.Zero, (total, f) => total + mesh.FaceAreaVector(f));

        return sum.LengthSquared() > 1e-20f ? Vector3.Normalize(sum) : Vector3.Zero;
    }

    /// <summary>A second copy of the selected faces, in the same place and joined to nothing.</summary>
    public static MeshEdit? Duplicate(EditMesh mesh, MeshSelection selection)
    {
        if (selection.Faces.Count == 0)
        {
            return null;
        }

        var copy = Extract(mesh, selection);
        var first = mesh.Vertices.Length;

        var built = new EditMesh(
            [.. mesh.Vertices, .. copy.Vertices],
            [.. mesh.Faces, .. copy.Faces.Select(face => face.With(Array.ConvertAll(face.Vertices, v => v + first), face.TexCoords))]);

        var added = Enumerable.Range(mesh.Faces.Length, copy.Faces.Length);

        return new MeshEdit(built, MeshSelection.OfFaces(built, added).In(built, selection.Mode));
    }

    /// <summary>The selected faces as a mesh of their own.</summary>
    public static EditMesh Extract(EditMesh mesh, MeshSelection selection)
    {
        var map = new Dictionary<int, int>();
        var vertices = new List<Vector3>();
        var faces = new List<EditFace>();

        foreach (var f in selection.Faces.Order())
        {
            faces.Add(mesh.Faces[f].With(
                Array.ConvertAll(mesh.Faces[f].Vertices, v =>
                {
                    if (!map.TryGetValue(v, out var at))
                    {
                        map[v] = at = vertices.Count;
                        vertices.Add(mesh.Vertices[v]);
                    }

                    return at;
                }),
                mesh.Faces[f].TexCoords));
        }

        return new EditMesh([.. vertices], [.. faces]);
    }

    public static MeshEdit? FlipNormals(EditMesh mesh, MeshSelection selection) =>
        ChangeFaces(mesh, selection, face => face.Flipped());

    public static MeshEdit? SetSmooth(EditMesh mesh, MeshSelection selection, bool smooth) =>
        ChangeFaces(mesh, selection, face => face.Smooth == smooth ? face : face.WithSmooth(smooth));

    private static MeshEdit? ChangeFaces(EditMesh mesh, MeshSelection selection, Func<EditFace, EditFace> change)
    {
        var faces = mesh.Faces.Select((face, f) => selection.Faces.Contains(f) ? change(face) : face).ToArray();

        if (!faces.Where((face, f) => !ReferenceEquals(face, mesh.Faces[f])).Any())
        {
            return null;
        }

        var built = new EditMesh(mesh.Vertices, faces);

        return new MeshEdit(built, selection);
    }

    /// <summary>
    /// Turns faces so that neighbours agree and each connected piece faces outward. Works on whole
    /// pieces that have any face selected, since half a piece cannot be told which way is out.
    /// </summary>
    public static MeshEdit? RecalculateNormals(EditMesh mesh, MeshSelection selection)
    {
        var faces = (EditFace[])mesh.Faces.Clone();
        var visited = new bool[faces.Length];
        var changed = false;

        foreach (var seed in selection.Faces.Order())
        {
            if (visited[seed])
            {
                continue;
            }

            var piece = new List<int>();
            var flipped = new HashSet<int>();
            var pending = new Queue<int>([seed]);
            visited[seed] = true;

            while (pending.TryDequeue(out var f))
            {
                piece.Add(f);
                var face = mesh.Faces[f];

                for (var i = 0; i < face.Count; i++)
                {
                    var sides = mesh.Topology.FacesAt(face.Edge(i));

                    if (sides.Count != 2)
                    {
                        continue;
                    }

                    var g = sides[0] == f ? sides[1] : sides[0];

                    if (visited[g])
                    {
                        continue;
                    }

                    visited[g] = true;
                    pending.Enqueue(g);

                    var at = Array.IndexOf(mesh.Faces[g].Vertices, face.Vertices[i]);
                    var same = mesh.Faces[g].Vertices[mesh.Faces[g].Next(at)] == face.Vertices[face.Next(i)];

                    if (same != flipped.Contains(f))
                    {
                        flipped.Add(g);
                    }
                }
            }

            // Volume about the piece's own middle, so where it stands does not weigh in.
            var middle = piece.Aggregate(Vector3.Zero, (sum, f) => sum + mesh.FaceCenter(f)) / piece.Count;
            var volume = piece.Sum(f =>
                Vector3.Dot(mesh.FaceCenter(f) - middle, mesh.FaceAreaVector(f)) * (flipped.Contains(f) ? -1f : 1f));

            foreach (var f in piece)
            {
                if (flipped.Contains(f) != (volume < 0f))
                {
                    faces[f] = faces[f].Flipped();
                    changed = true;
                }
            }
        }

        return changed ? new MeshEdit(new EditMesh(mesh.Vertices, faces), selection) : null;
    }
}
