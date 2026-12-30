using System.Numerics;

namespace SoftEngine.Core.Modeling;

/// <summary>Where new points on a face land, and what the texture says there.</summary>
internal static class FaceCorner
{
    /// <summary>
    /// The texture coordinate of a point in the plane of a corner, carried on from the corner's
    /// two edges; null when the face has none.
    /// </summary>
    public static Vector2? TexCoordAt(EditMesh mesh, EditFace face, int corner, Vector3 point)
    {
        if (face.TexCoords is not { } uv)
        {
            return null;
        }

        var at = mesh.Vertices[face.Vertices[corner]];
        var u = mesh.Vertices[face.Vertices[face.Next(corner)]] - at;
        var v = mesh.Vertices[face.Vertices[face.Previous(corner)]] - at;
        var offset = point - at;

        var (uu, uv2, vv) = (Vector3.Dot(u, u), Vector3.Dot(u, v), Vector3.Dot(v, v));
        var determinant = (uu * vv) - (uv2 * uv2);

        if (determinant <= 1e-12f * uu * vv)
        {
            return uv[corner];
        }

        var (ou, ov) = (Vector3.Dot(offset, u), Vector3.Dot(offset, v));
        var alongU = ((ou * vv) - (ov * uv2)) / determinant;
        var alongV = ((ov * uu) - (ou * uv2)) / determinant;

        return uv[corner]
            + ((uv[face.Next(corner)] - uv[corner]) * alongU)
            + ((uv[face.Previous(corner)] - uv[corner]) * alongV);
    }

    /// <summary>
    /// How far to move a corner so that both edges through it move inward by one unit: their
    /// mitre, held back where the edges nearly double back and it would run off to infinity.
    /// </summary>
    public static Vector3 Mitre(Vector3 firstInward, Vector3 secondInward)
    {
        var along = 1f + Vector3.Dot(firstInward, secondInward);

        return (firstInward + secondInward) / MathF.Max(along, 0.2f);
    }

    public static Vector3 Direction(Vector3 from, Vector3 to)
    {
        var offset = to - from;
        var length = offset.Length();

        return length > 1e-20f ? offset / length : Vector3.Zero;
    }
}
