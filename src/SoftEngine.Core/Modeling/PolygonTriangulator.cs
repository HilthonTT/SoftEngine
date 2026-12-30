using System.Numerics;

namespace SoftEngine.Core.Modeling;

/// <summary>Cuts a polygon into triangles by clipping ears, so a concave face fills only its inside.</summary>
internal static class PolygonTriangulator
{
    /// <summary>Appends triples of corner numbers, wound as the polygon is.</summary>
    public static void Triangulate(EditMesh mesh, int faceIndex, List<(int A, int B, int C)> triangles)
    {
        var corners = mesh.Faces[faceIndex].Vertices;

        if (corners.Length == 3)
        {
            triangles.Add((0, 1, 2));
            return;
        }

        var normal = mesh.FaceNormal(faceIndex);

        Vector3 At(int corner) => mesh.Vertices[corners[corner]];

        float Turn(int a, int b, int c) => Vector3.Dot(Vector3.Cross(At(b) - At(a), At(c) - At(a)), normal);

        if (corners.Length == 4)
        {
            if (Turn(0, 1, 2) >= 0f && Turn(0, 2, 3) >= 0f)
            {
                triangles.Add((0, 1, 2));
                triangles.Add((0, 2, 3));
            }
            else
            {
                triangles.Add((1, 2, 3));
                triangles.Add((1, 3, 0));
            }

            return;
        }

        var left = Enumerable.Range(0, corners.Length).ToList();

        while (left.Count > 3)
        {
            var ear = -1;

            for (var i = 0; i < left.Count && ear < 0; i++)
            {
                var (a, b, c) = (left[(i + left.Count - 1) % left.Count], left[i], left[(i + 1) % left.Count]);

                if (Turn(a, b, c) <= 0f)
                {
                    continue;
                }

                var clear = true;

                foreach (var other in left)
                {
                    if (other != a && other != b && other != c &&
                        Turn(a, b, other) >= 0f && Turn(b, c, other) >= 0f && Turn(c, a, other) >= 0f)
                    {
                        clear = false;
                        break;
                    }
                }

                if (clear)
                {
                    ear = i;
                }
            }

            // A polygon with no ear is degenerate or crosses itself. Any cut finishes it.
            ear = System.Math.Max(ear, 0);

            triangles.Add((left[(ear + left.Count - 1) % left.Count], left[ear], left[(ear + 1) % left.Count]));
            left.RemoveAt(ear);
        }

        triangles.Add((left[0], left[1], left[2]));
    }
}
