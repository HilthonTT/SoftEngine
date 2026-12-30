using SoftEngine.Core.Diagnostics;
using SoftEngine.Core.Geometry;
using System.Numerics;

namespace SoftEngine.Core.Modeling;

/// <summary>Between the triangles the renderer draws and the polygons a person models with.</summary>
public static class EditMeshConverter
{
    private const float CoplanarDot = 0.999f;

    /// <summary>
    /// Welds the vertices a drawn mesh repeats along its seams, and joins pairs of triangles that
    /// make a flat, reasonably square quad, so a cube comes back with eight vertices and six faces.
    /// </summary>
    public static EditMesh FromMesh(IMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh, nameof(mesh));

        var (vertices, map) = Weld(mesh.Vertices);
        var normals = mesh.NormVertices;
        var texCoords = mesh.TexCoords;

        var triangles = new List<EditFace>(mesh.Triangles.Length);

        for (var t = 0; t < mesh.Triangles.Length; t++)
        {
            var source = mesh.Triangles[t];
            int[] corners = [map[source.I0], map[source.I1], map[source.I2]];

            if (corners[0] == corners[1] || corners[1] == corners[2] || corners[2] == corners[0])
            {
                continue;
            }

            Vector2[]? uv = texCoords is not null && texCoords.Length == mesh.Vertices.Length
                ? [texCoords[source.I0], texCoords[source.I1], texCoords[source.I2]]
                : null;

            var flat = Vector3.Cross(
                vertices[corners[1]] - vertices[corners[0]],
                vertices[corners[2]] - vertices[corners[0]]);

            var smooth = flat.LengthSquared() > 0f &&
                (Bends(source.I0) || Bends(source.I1) || Bends(source.I2));

            bool Bends(int vertex) =>
                vertex < normals.Length && Vector3.Dot(normals[vertex], Vector3.Normalize(flat)) < CoplanarDot;

            triangles.Add(new EditFace(
                corners,
                uv,
                t < mesh.TriangleColors.Length ? mesh.TriangleColors[t] : ColorRGB.Gray,
                smooth));
        }

        return JoinTriangles(new EditMesh(vertices, [.. triangles]));
    }

    private static (Vector3[] Vertices, int[] Map) Weld(Vector3[] source)
    {
        var reach = 0f;

        foreach (var vertex in source)
        {
            reach = MathF.Max(reach, vertex.Length());
        }

        return Weld(source, MathF.Max(reach * 1e-5f, 1e-12f));
    }

    /// <summary>Gathers vertices closer than a distance, and says which each one became.</summary>
    internal static (Vector3[] Vertices, int[] Map) Weld(Vector3[] source, float distance)
    {
        var cells = new Dictionary<(long X, long Y, long Z), List<int>>(source.Length);
        var kept = new List<Vector3>(source.Length);
        var map = new int[source.Length];
        var limit = distance * distance;

        for (var i = 0; i < source.Length; i++)
        {
            var point = source[i];
            var cell = (X: Cell(point.X), Y: Cell(point.Y), Z: Cell(point.Z));
            var found = -1;

            for (var n = 0; n < 27 && found < 0; n++)
            {
                if (!cells.TryGetValue((cell.X + (n % 3) - 1, cell.Y + (n / 3 % 3) - 1, cell.Z + (n / 9) - 1), out var near))
                {
                    continue;
                }

                foreach (var candidate in near)
                {
                    if (Vector3.DistanceSquared(kept[candidate], point) <= limit)
                    {
                        found = candidate;
                        break;
                    }
                }
            }

            if (found < 0)
            {
                found = kept.Count;
                kept.Add(point);

                if (!cells.TryGetValue(cell, out var own))
                {
                    cells[cell] = own = [];
                }

                own.Add(found);
            }

            map[i] = found;
        }

        return ([.. kept], map);

        long Cell(float value) => (long)System.Math.Floor(value / (double)distance);
    }

    private static EditMesh JoinTriangles(EditMesh mesh)
    {
        var topology = mesh.Topology;
        var joined = new bool[mesh.Faces.Length];
        var faces = new List<EditFace>(mesh.Faces.Length);

        for (var f = 0; f < mesh.Faces.Length; f++)
        {
            if (joined[f])
            {
                continue;
            }

            joined[f] = true;

            var best = -1;
            var bestQuality = 0f;
            EditFace? quad = null;

            for (var i = 0; i < 3; i++)
            {
                var edge = mesh.Faces[f].Edge(i);
                var sides = topology.FacesAt(edge);

                if (sides.Count != 2)
                {
                    continue;
                }

                var other = sides[0] == f ? sides[1] : sides[0];

                if (joined[other] || TryJoin(mesh, f, i, other, out var quality) is not { } candidate || quality <= bestQuality)
                {
                    continue;
                }

                (best, bestQuality, quad) = (other, quality, candidate);
            }

            if (quad is null)
            {
                faces.Add(mesh.Faces[f]);
                continue;
            }

            joined[best] = true;
            faces.Add(quad);
        }

        return new EditMesh(mesh.Vertices, [.. faces]);
    }

    private static EditFace? TryJoin(EditMesh mesh, int first, int corner, int second, out float quality)
    {
        quality = 0f;

        var a = mesh.Faces[first];
        var b = mesh.Faces[second];

        if (a.Smooth != b.Smooth || !a.Color.Equals(b.Color) || (a.TexCoords is null) != (b.TexCoords is null) ||
            Vector3.Dot(mesh.FaceNormal(first), mesh.FaceNormal(second)) < CoplanarDot)
        {
            return null;
        }

        // The shared edge runs p to q in the first triangle and must run back in the second.
        var (p, q) = (corner, a.Next(corner));
        var bq = Array.IndexOf(b.Vertices, a.Vertices[q]);
        var bp = b.Next(bq);

        if (b.Vertices[bp] != a.Vertices[p])
        {
            return null;
        }

        var far = b.Next(bp);

        if (a.TexCoords is not null &&
            (!Near(a.TexCoords[p], b.TexCoords![bp]) || !Near(a.TexCoords[q], b.TexCoords[bq])))
        {
            return null;
        }

        int[] corners = [a.Vertices[p], b.Vertices[far], a.Vertices[q], a.Vertices[a.Next(q)]];

        // The worst corner's departure from square: 1 for a rectangle, 0 for a sliver.
        quality = 1f;

        for (var i = 0; i < 4; i++)
        {
            var at = mesh.Vertices[corners[i]];
            var forward = Vector3.Normalize(mesh.Vertices[corners[(i + 1) % 4]] - at);
            var back = Vector3.Normalize(mesh.Vertices[corners[(i + 3) % 4]] - at);

            quality = MathF.Min(quality, 1f - MathF.Abs(Vector3.Dot(forward, back)));
        }

        if (!(quality > 0.15f))
        {
            return null;
        }

        return a.With(corners, a.TexCoords is null
            ? null
            : [a.TexCoords[p], b.TexCoords![far], a.TexCoords[q], a.TexCoords[a.Next(q)]]);

        static bool Near(Vector2 x, Vector2 y) => Vector2.DistanceSquared(x, y) < 1e-8f;
    }

    /// <summary>
    /// The mesh as triangles to draw. A vertex is repeated only where faces disagree about its
    /// normal or texture coordinate; a smooth face shares its normals with the smooth faces round it.
    /// </summary>
    public static MeshGeometry ToGeometry(EditMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh, nameof(mesh));

        var smoothed = new Vector3[mesh.Vertices.Length];

        for (var f = 0; f < mesh.Faces.Length; f++)
        {
            if (!mesh.Faces[f].Smooth)
            {
                continue;
            }

            var area = mesh.FaceAreaVector(f);

            foreach (var vertex in mesh.Faces[f].Vertices)
            {
                smoothed[vertex] += area;
            }
        }

        var textured = Array.Exists(mesh.Faces, face => face.TexCoords is not null);

        var vertices = new List<Vector3>(mesh.Vertices.Length);
        var normals = new List<Vector3>(mesh.Vertices.Length);
        var texCoords = new List<Vector2>(textured ? mesh.Vertices.Length : 0);
        var triangles = new List<Triangle>(mesh.Faces.Length * 2);
        var colors = new List<ColorRGB>(mesh.Faces.Length * 2);

        var emitted = new Dictionary<(int Vertex, Vector3 Normal, Vector2 TexCoord), int>(mesh.Vertices.Length);
        var cuts = new List<(int A, int B, int C)>();
        var slots = new List<int>();

        for (var f = 0; f < mesh.Faces.Length; f++)
        {
            var face = mesh.Faces[f];
            var flat = mesh.FaceNormal(f);

            slots.Clear();

            for (var i = 0; i < face.Count; i++)
            {
                var vertex = face.Vertices[i];
                var normal = flat;

                if (face.Smooth && smoothed[vertex].LengthSquared() > 1e-30f)
                {
                    normal = Vector3.Normalize(smoothed[vertex]);
                }

                var key = (vertex, normal, face.TexCoords?[i] ?? Vector2.Zero);

                if (!emitted.TryGetValue(key, out var slot))
                {
                    emitted[key] = slot = vertices.Count;
                    vertices.Add(mesh.Vertices[vertex]);
                    normals.Add(normal);

                    if (textured)
                    {
                        texCoords.Add(key.Item3);
                    }
                }

                slots.Add(slot);
            }

            cuts.Clear();
            PolygonTriangulator.Triangulate(mesh, f, cuts);

            foreach (var (a, b, c) in cuts)
            {
                triangles.Add(new Triangle(slots[a], slots[b], slots[c]));
                colors.Add(face.Color);
            }
        }

        return new MeshGeometry(
            [.. vertices], [.. triangles], [.. normals], [.. colors], textured ? [.. texCoords] : null, Tangents: null, Model: null);
    }
}
