using System.Numerics;

namespace SoftEngine.Core.Modeling.Modifiers;

/// <summary>Gives a surface thickness: a second skin behind it, and a rim round any open edge.</summary>
public sealed record SolidifyModifier(float Thickness = 0.1f) : MeshModifier
{
    public override string Name => "Solidify";

    public override EditMesh Apply(EditMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh, nameof(mesh));

        if (Thickness == 0f || mesh.Faces.Length * 3L > MaxFaces)
        {
            return mesh;
        }

        var count = mesh.Vertices.Length;
        var inward = new Vector3[count];

        for (var f = 0; f < mesh.Faces.Length; f++)
        {
            var normal = mesh.FaceNormal(f);

            foreach (var vertex in mesh.Faces[f].Vertices)
            {
                inward[vertex] += normal;
            }
        }

        var vertices = new Vector3[count * 2];

        for (var v = 0; v < count; v++)
        {
            var length = inward[v].Length();

            vertices[v] = mesh.Vertices[v];
            vertices[count + v] = mesh.Vertices[v] - (length > 1e-6f ? inward[v] / length * Thickness : Vector3.Zero);
        }

        var faces = new List<EditFace>(mesh.Faces);

        foreach (var face in mesh.Faces)
        {
            faces.Add(face.With(Array.ConvertAll(face.Vertices, v => v + count), face.TexCoords).Flipped());

            for (var i = 0; i < face.Count; i++)
            {
                if (mesh.Topology.FacesAt(face.Edge(i)).Count != 1)
                {
                    continue;
                }

                var (a, b) = (face.Vertices[i], face.Vertices[face.Next(i)]);
                var uv = face.TexCoords;

                faces.Add(face.With(
                    [b, a, a + count, b + count],
                    uv is null ? null : [uv[face.Next(i)], uv[i], uv[i], uv[face.Next(i)]]).WithSmooth(false));
            }
        }

        var solid = new EditMesh(vertices, [.. faces]);

        // A negative thickness grows outward, which turns the whole shell inside out.
        return Thickness > 0f ? solid : new EditMesh(vertices, Array.ConvertAll(solid.Faces, face => face.Flipped()));
    }
}
