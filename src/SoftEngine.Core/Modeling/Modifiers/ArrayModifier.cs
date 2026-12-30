using System.Numerics;

namespace SoftEngine.Core.Modeling.Modifiers;

/// <summary>Repeats the mesh in a row, each copy offset by a multiple of the mesh's own size.</summary>
public sealed record ArrayModifier(int Count, Vector3 Offset) : MeshModifier
{
    public ArrayModifier()
        : this(2, Vector3.UnitX)
    {
    }

    public override string Name => "Array";

    public override EditMesh Apply(EditMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh, nameof(mesh));

        if (mesh.Vertices.Length == 0)
        {
            return mesh;
        }

        var low = mesh.Vertices[0];
        var high = low;

        foreach (var vertex in mesh.Vertices)
        {
            low = Vector3.Min(low, vertex);
            high = Vector3.Max(high, vertex);
        }

        var step = (high - low) * Offset;
        var count = System.Math.Clamp(Count, 1, System.Math.Max(1, MaxFaces / System.Math.Max(1, mesh.Faces.Length)));

        var vertices = new List<Vector3>(mesh.Vertices.Length * count);
        var faces = new List<EditFace>(mesh.Faces.Length * count);

        for (var copy = 0; copy < count; copy++)
        {
            var first = vertices.Count;

            foreach (var vertex in mesh.Vertices)
            {
                vertices.Add(vertex + (step * copy));
            }

            foreach (var face in mesh.Faces)
            {
                faces.Add(face.With(Array.ConvertAll(face.Vertices, v => v + first), face.TexCoords));
            }
        }

        return new EditMesh([.. vertices], [.. faces]);
    }
}
