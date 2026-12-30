using SoftEngine.Core.Diagnostics;
using System.Numerics;

namespace SoftEngine.Core.Modeling;

public static partial class MeshOperators
{
    /// <summary>Puts another mesh in with this one, joined to nothing, and selects it.</summary>
    /// <param name="mesh">The mesh added to.</param>
    /// <param name="other">The mesh added.</param>
    /// <param name="placement">From the other's space into this one's.</param>
    /// <param name="mode">The mode to select it in.</param>
    public static MeshEdit Append(EditMesh mesh, EditMesh other, Matrix4x4 placement, SelectMode mode)
    {
        ArgumentNullException.ThrowIfNull(mesh, nameof(mesh));
        ArgumentNullException.ThrowIfNull(other, nameof(other));

        var first = mesh.Vertices.Length;

        // A mirroring placement turns faces inside out unless they are wound the other way too.
        var mirrored = placement.GetDeterminant() < 0f;

        var added = Array.ConvertAll(other.Faces, face =>
        {
            var moved = face.With(Array.ConvertAll(face.Vertices, v => v + first), face.TexCoords);
            return mirrored ? moved.Flipped() : moved;
        });

        var built = new EditMesh(
            [.. mesh.Vertices, .. other.Vertices.Select(at => Vector3.Transform(at, placement))],
            [.. mesh.Faces, .. added]);

        var selected = MeshSelection.OfFaces(built, Enumerable.Range(mesh.Faces.Length, added.Length));

        return new MeshEdit(built, selected.In(built, mode));
    }

    /// <summary>The same mesh in one colour.</summary>
    public static EditMesh Recolor(EditMesh mesh, ColorRGB color)
    {
        ArgumentNullException.ThrowIfNull(mesh, nameof(mesh));

        return new EditMesh(mesh.Vertices, Array.ConvertAll(mesh.Faces, face => face.WithColor(color)));
    }
}
