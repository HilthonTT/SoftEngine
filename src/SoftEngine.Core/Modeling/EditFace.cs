using SoftEngine.Core.Diagnostics;
using System.Numerics;

namespace SoftEngine.Core.Modeling;

/// <summary>
/// One polygon of an <see cref="EditMesh"/>: its corners counter-clockwise from outside, and what
/// belongs to a corner or to the face rather than to a vertex.
/// </summary>
public sealed class EditFace
{
    public EditFace(int[] vertices, Vector2[]? texCoords = null, ColorRGB? color = null, bool smooth = false)
    {
        ArgumentNullException.ThrowIfNull(vertices, nameof(vertices));

        if (vertices.Length < 3)
        {
            throw new ArgumentException("A face needs three corners.", nameof(vertices));
        }

        if (texCoords is not null && texCoords.Length != vertices.Length)
        {
            throw new ArgumentException("A face has one texture coordinate per corner or none.", nameof(texCoords));
        }

        Vertices = vertices;
        TexCoords = texCoords;
        Color = color ?? ColorRGB.Gray;
        Smooth = smooth;
    }

    public int[] Vertices { get; }

    public Vector2[]? TexCoords { get; }

    public ColorRGB Color { get; }

    public bool Smooth { get; }

    public int Count => Vertices.Length;

    public int Next(int corner) => corner + 1 == Vertices.Length ? 0 : corner + 1;

    public int Previous(int corner) => corner == 0 ? Vertices.Length - 1 : corner - 1;

    /// <summary>The edge leaving a corner.</summary>
    public EdgeKey Edge(int corner) => new(Vertices[corner], Vertices[Next(corner)]);

    /// <summary>The same surface with other corners.</summary>
    public EditFace With(int[] vertices, Vector2[]? texCoords) => new(vertices, texCoords, Color, Smooth);

    public EditFace WithSmooth(bool smooth) => new(Vertices, TexCoords, Color, smooth);

    public EditFace WithColor(ColorRGB color) => new(Vertices, TexCoords, color, Smooth);

    public EditFace Flipped()
    {
        var vertices = (int[])Vertices.Clone();
        Array.Reverse(vertices);

        var texCoords = (Vector2[]?)TexCoords?.Clone();

        if (texCoords is not null)
        {
            Array.Reverse(texCoords);
        }

        return With(vertices, texCoords);
    }
}
