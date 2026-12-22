using SoftEngine.Core.Buffers;
using System.Numerics;

namespace SoftEngine.Core.Geometry;

public readonly struct Triangle(int p0, int p1, int p2)
{
    public int I0 { get; } = p0;

    public int I1 { get; } = p1;

    public int I2 { get; } = p2;

    public Vector3 CalculateNormal(Vector3[] vertices)
    {
        return Vector3.Normalize(Vector3.Cross(vertices[I1] - vertices[I0], vertices[I2] - vertices[I0]));
    }

    public bool Contains(Vector3 vertex, Vector3[] vertices)
    {
        return vertices[I0] == vertex || vertices[I1] == vertex || vertices[I2] == vertex;
    }

    public readonly bool IsBehindFarPlane(VertexBuffer vbx)
    {
        return vbx.Vertices[I0].View.Z > 0 && vbx.Vertices[I1].View.Z > 0 && vbx.Vertices[I2].View.Z > 0;
    }

    public readonly bool IsOutsideFrustum(VertexBuffer vertexBuffer)
    {
        Vector4 p0 = vertexBuffer.Vertices[I0].Proj;
        Vector4 p1 = vertexBuffer.Vertices[I1].Proj;
        Vector4 p2 = vertexBuffer.Vertices[I2].Proj;

        if (p0.W < 0 || p1.W < 0 || p2.W < 0)
        {
            return true;
        }

        if (p0.X < -p0.W && p1.X < -p1.W && p2.X < -p2.W)
        {
            return true;
        }

        if (p0.X > p0.W && p1.X > p1.W && p2.X > p2.W)
        {
            return true;
        }

        if (p0.Y < -p0.W && p1.Y < -p1.W && p2.Y < -p2.W)
        {
            return true;
        }

        if (p0.Y > p0.W && p1.Y > p1.W && p2.Y > p2.W)
        {
            return true;
        }

        if (p0.Z > p0.W && p1.Z > p1.W && p2.Z > p2.W)
        {
            return true;
        }

        if (p0.Z < 0 && p1.Z < 0 && p2.Z < 0)
        {
            return true;
        }

        return false;
    }

    public readonly bool IsFacingBack(VertexBuffer vertexBuffer)
    {
        var (v0, v1, v2) = (vertexBuffer.Vertices[I0].View, vertexBuffer.Vertices[I1].View, vertexBuffer.Vertices[I2].View);

        var centroid = v0 + v1 + v2;

        var normal = Vector3.Cross(v1 - v0, v2 - v0);

        return Vector3.Dot(centroid, normal) >= 0;
    }

    /// <summary>Whether the triangle shows its back to the camera.</summary>
    /// <param name="vertexBuffer">The mesh's transformed vertices.</param>
    /// <param name="orthographic">
    /// The view rays are parallel, so the direction to the face is -Z everywhere rather than the
    /// line from the eye to it.
    /// </param>
    /// <param name="mirrored">The world matrix mirrors the mesh, which reverses its winding.</param>
    public readonly bool IsFacingBack(VertexBuffer vertexBuffer, bool orthographic, bool mirrored)
    {
        if (!orthographic && !mirrored)
        {
            return IsFacingBack(vertexBuffer);
        }

        var (v0, v1, v2) = (vertexBuffer.Vertices[I0].View, vertexBuffer.Vertices[I1].View, vertexBuffer.Vertices[I2].View);

        var normal = Vector3.Cross(v1 - v0, v2 - v0);
        var away = orthographic ? -normal.Z : Vector3.Dot(v0 + v1 + v2, normal);

        return mirrored ? away <= 0 : away >= 0;
    }
}
