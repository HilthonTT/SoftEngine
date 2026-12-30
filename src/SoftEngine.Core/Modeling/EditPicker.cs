using SoftEngine.Core.Picking;
using SoftEngine.Core.Scenes;
using System.Numerics;

namespace SoftEngine.Core.Modeling;

/// <summary>Finds the vertex, edge or face of an edited mesh under the cursor or inside a box.</summary>
/// <remarks>Only what the last frame left visible can be picked, unless told to see through.</remarks>
public static class EditPicker
{
    public static int? Vertex(Scene scene, EditSession session, Vector2 at, float radius, bool throughSurface = false)
    {
        var projector = new EditProjector(scene, session);
        var nearest = radius * radius;
        int? found = null;

        for (var v = 0; v < session.Cage.Vertices.Length; v++)
        {
            if (!projector.TryScreen(session.Cage.Vertices[v], out var screen))
            {
                continue;
            }

            var distance = Vector2.DistanceSquared(new Vector2(screen.X, screen.Y), at);

            if (distance < nearest && (throughSurface || projector.IsVisible(screen)))
            {
                (nearest, found) = (distance, v);
            }
        }

        return found;
    }

    /// <summary>The edge nearest a point, of the cage as it was before any tool now running.</summary>
    public static EdgeKey? Edge(Scene scene, EditSession session, Vector2 at, float radius, bool throughSurface = false)
    {
        var projector = new EditProjector(scene, session);
        var nearest = radius * radius;
        EdgeKey? found = null;

        foreach (var edge in session.Start.Topology.Edges)
        {
            if (!projector.TryScreen(session.Start.Vertices[edge.A], out var a) ||
                !projector.TryScreen(session.Start.Vertices[edge.B], out var b))
            {
                continue;
            }

            var (from, along) = (new Vector2(a.X, a.Y), new Vector2(b.X - a.X, b.Y - a.Y));
            var t = System.Math.Clamp(Vector2.Dot(at - from, along) / MathF.Max(along.LengthSquared(), 1e-6f), 0f, 1f);
            var distance = Vector2.DistanceSquared(from + (along * t), at);

            // Depth is linear across the screen, so the nearest point's is between the ends'.
            if (distance < nearest && (throughSurface || projector.IsVisible(Vector3.Lerp(a, b, t))))
            {
                (nearest, found) = (distance, edge);
            }
        }

        return found;
    }

    public static int? Face(Scene scene, EditSession session, Vector2 at)
    {
        if (!Matrix4x4.Invert(session.WorldMatrix, out var inverse))
        {
            return null;
        }

        var ray = ScenePicker.RayThrough(scene, at.X, at.Y).Transform(inverse);
        var cage = session.Cage;
        var cuts = new List<(int A, int B, int C)>();
        var nearest = float.PositiveInfinity;
        int? found = null;

        for (var f = 0; f < cage.Faces.Length; f++)
        {
            cuts.Clear();
            PolygonTriangulator.Triangulate(cage, f, cuts);

            var corners = cage.Faces[f].Vertices;

            foreach (var (a, b, c) in cuts)
            {
                if (ScenePicker.IntersectsTriangle(
                        ray, cage.Vertices[corners[a]], cage.Vertices[corners[b]], cage.Vertices[corners[c]], out var distance)
                    && distance < nearest)
                {
                    (nearest, found) = (distance, f);
                }
            }
        }

        return found;
    }

    /// <summary>What lies inside a box: vertices, edges with both ends in it, faces by their middles.</summary>
    public static MeshSelection Box(Scene scene, EditSession session, Vector2 low, Vector2 high, bool throughSurface = false)
    {
        var projector = new EditProjector(scene, session);
        var cage = session.Cage;

        bool Inside(Vector3 local) =>
            projector.TryScreen(local, out var screen) &&
            screen.X >= low.X && screen.X <= high.X && screen.Y >= low.Y && screen.Y <= high.Y &&
            (throughSurface || projector.IsVisible(screen));

        if (session.Selection.Mode == SelectMode.Face)
        {
            return MeshSelection.OfFaces(cage, Enumerable.Range(0, cage.Faces.Length).Where(f => Inside(cage.FaceCenter(f))));
        }

        var inside = MeshSelection.OfVertices(cage, Enumerable.Range(0, cage.Vertices.Length).Where(v => Inside(cage.Vertices[v])));

        return inside.In(cage, session.Selection.Mode);
    }
}
