using System.Numerics;

namespace SoftEngine.Core.Modeling;

/// <summary>Cages to start modelling from: a block, a turned profile, a skin over cross-sections.</summary>
public static class MeshShapes
{
    /// <summary>A closed box of six quads.</summary>
    public static EditMesh Block(Vector3 center, Vector3 size)
    {
        var half = size * 0.5f;

        Vector3[] Ring(float y) =>
        [
            center + new Vector3(half.X, y, -half.Z),
            center + new Vector3(half.X, y, half.Z),
            center + new Vector3(-half.X, y, half.Z),
            center + new Vector3(-half.X, y, -half.Z),
        ];

        return Skin([Ring(-half.Y), Ring(half.Y)]);
    }

    /// <summary>
    /// A profile turned about the Y axis, from the bottom up. Its ends are closed with one polygon
    /// each rather than a fan, which would pinch when subdivided.
    /// </summary>
    public static EditMesh Lathe(IReadOnlyList<(float Radius, float Y)> profile, int segments)
    {
        ArgumentNullException.ThrowIfNull(profile, nameof(profile));
        ArgumentOutOfRangeException.ThrowIfLessThan(segments, 3);

        return Skin([.. profile.Select(point =>
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(point.Radius);

            return Enumerable.Range(0, segments).Select(side =>
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * side / segments);
                return new Vector3(point.Radius * cos, point.Y, point.Radius * sin);
            }).ToArray();
        })]);
    }

    /// <summary>
    /// A closed skin over cross-sections with as many points each. Looking along the way the
    /// sections run, their points go counter-clockwise. Faces come out section by section, then the
    /// first cap and the last.
    /// </summary>
    public static EditMesh Skin(IReadOnlyList<Vector3[]> sections)
    {
        ArgumentNullException.ThrowIfNull(sections, nameof(sections));
        ArgumentOutOfRangeException.ThrowIfLessThan(sections.Count, 2);

        var sides = sections[0].Length;

        if (sections.Any(section => section.Length != sides))
        {
            throw new ArgumentException("Every section needs as many points as the first.", nameof(sections));
        }

        var faces = new List<EditFace>((sections.Count - 1) * sides + 2);

        for (var section = 0; section + 1 < sections.Count; section++)
        {
            for (var side = 0; side < sides; side++)
            {
                var lower = section * sides;
                var upper = lower + sides;
                var next = (side + 1) % sides;

                faces.Add(new EditFace([lower + side, upper + side, upper + next, lower + next]));
            }
        }

        var last = (sections.Count - 1) * sides;

        faces.Add(new EditFace([.. Enumerable.Range(0, sides)]));
        faces.Add(new EditFace([.. Enumerable.Range(0, sides).Select(side => last + sides - 1 - side)]));

        return new EditMesh([.. sections.SelectMany(section => section)], [.. faces]);
    }
}
