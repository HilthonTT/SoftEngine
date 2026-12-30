using SoftEngine.Core.Buffers;
using SoftEngine.Core.Diagnostics;
using SoftEngine.Core.Pipeline.Clipping;
using SoftEngine.Core.Scenes;
using SoftEngine.Core.Shading;
using System.Numerics;

namespace SoftEngine.Core.Modeling;

/// <summary>Draws Edit Mode over the finished surface: the cage, and what is selected of it.</summary>
internal static class EditOverlay
{
    private static readonly ColorRGB Wire = new(20, 20, 20);
    private static readonly ColorRGB Selected = new(255, 140, 20);
    private static readonly ColorRGB Cut = new(255, 230, 40);

    private static readonly LiangBarskyClippingHomogeneous Clipper = new();

    public static void Draw(Scene scene, EditSession session, int pixelSize, bool throughSurface)
    {
        var surface = scene.Surface;
        var projector = new EditProjector(scene, session);
        var cage = session.Cage;
        var selection = session.Selection;

        var clip = Array.ConvertAll(cage.Vertices, projector.Clip);

        foreach (var f in selection.Faces)
        {
            Tint(surface, projector, cage, f, clip);
        }

        // Selected edges go last, over the ends of the ones they meet.
        foreach (var edge in cage.Topology.Edges)
        {
            if (!selection.Edges.Contains(edge))
            {
                Line(edge, Wire);
            }
        }

        foreach (var edge in selection.Edges)
        {
            Line(edge, Selected);
        }

        foreach (var edge in session.Preview)
        {
            Line(edge, Cut);
        }

        if (selection.Mode == SelectMode.Vertex)
        {
            for (var v = 0; v < clip.Length; v++)
            {
                if (!selection.Vertices.Contains(v))
                {
                    Dot(clip[v], Wire, pixelSize);
                }
            }

            foreach (var v in selection.Vertices)
            {
                Dot(clip[v], Selected, pixelSize);
            }
        }
        else if (selection.Mode == SelectMode.Face)
        {
            for (var f = 0; f < cage.Faces.Length; f++)
            {
                Dot(projector.Clip(cage.FaceCenter(f)), selection.Faces.Contains(f) ? Selected : Wire, pixelSize);
            }
        }

        void Line(EdgeKey edge, ColorRGB color)
        {
            var (a, b) = (clip[edge.A], clip[edge.B]);

            if (Clipper.Clip(ref a, ref b) && projector.TryScreen(a, out var from) && projector.TryScreen(b, out var to))
            {
                DrawLine(surface, from, to, color, pixelSize, throughSurface);
            }
        }

        void Dot(Vector4 at, ColorRGB color, int size)
        {
            if (!projector.TryScreen(at, out var screen) || (!throughSurface && !projector.IsVisible(screen)))
            {
                return;
            }

            var reach = size + (size / 2);

            for (var y = -reach; y <= reach; y++)
            {
                for (var x = -reach; x <= reach; x++)
                {
                    surface.PutPixelOnTop((int)screen.X + x, (int)screen.Y + y, color);
                }
            }
        }
    }

    private static void DrawLine(FrameBuffer surface, Vector3 from, Vector3 to, ColorRGB color, int thickness, bool throughSurface)
    {
        var steps = (int)MathF.Ceiling(MathF.Max(MathF.Abs(to.X - from.X), MathF.Abs(to.Y - from.Y)));
        var step = (to - from) / System.Math.Max(steps, 1);

        for (var i = 0; i <= steps; i++)
        {
            var at = from + (step * i);
            var depth = FrameBuffer.ClampDepth(at.Z);

            for (var j = 0; j < thickness * thickness; j++)
            {
                var (x, y) = ((int)at.X + (j % thickness), (int)at.Y + (j / thickness));

                if ((uint)x < (uint)surface.Width && (uint)y < (uint)surface.Height &&
                    (throughSurface || surface.DepthTest(x, y, depth)))
                {
                    surface.PutPixelOnTop(x, y, color);
                }
            }
        }
    }

    private static void Tint(FrameBuffer surface, in EditProjector projector, EditMesh cage, int face, Vector4[] clip)
    {
        var corners = cage.Faces[face].Vertices;
        var cuts = new List<(int A, int B, int C)>();
        PolygonTriangulator.Triangulate(cage, face, cuts);

        LinearColor color = Selected;

        foreach (var (i, j, k) in cuts)
        {
            if (!projector.TryScreen(clip[corners[i]], out var a) ||
                !projector.TryScreen(clip[corners[j]], out var b) ||
                !projector.TryScreen(clip[corners[k]], out var c))
            {
                continue;
            }

            var area = ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));

            if (MathF.Abs(area) < 1e-3f)
            {
                continue;
            }

            var left = System.Math.Max(0, (int)MathF.Min(a.X, MathF.Min(b.X, c.X)));
            var right = System.Math.Min(surface.Width - 1, (int)MathF.Max(a.X, MathF.Max(b.X, c.X)));
            var top = System.Math.Max(0, (int)MathF.Min(a.Y, MathF.Min(b.Y, c.Y)));
            var bottom = System.Math.Min(surface.Height - 1, (int)MathF.Max(a.Y, MathF.Max(b.Y, c.Y)));

            for (var y = top; y <= bottom; y++)
            {
                for (var x = left; x <= right; x++)
                {
                    var u = (((x - a.X) * (c.Y - a.Y)) - ((y - a.Y) * (c.X - a.X))) / area;
                    var v = (((b.X - a.X) * (y - a.Y)) - ((b.Y - a.Y) * (x - a.X))) / area;

                    // One side strict, so the diagonal of a quad is not tinted twice.
                    if (u >= 0f && v > 0f && u + v <= 1f)
                    {
                        surface.PutPixelBlend(x, y, FrameBuffer.ClampDepth(a.Z + ((b.Z - a.Z) * u) + ((c.Z - a.Z) * v)), color, 0.3f);
                    }
                }
            }
        }
    }
}
