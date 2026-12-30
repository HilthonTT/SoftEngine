using SoftEngine.Core.Gizmos;
using System.Numerics;

namespace SoftEngine.Core.Modeling.Modifiers;

/// <summary>Reflects the mesh across a plane through its origin, joining what lies on the plane.</summary>
public sealed record MirrorModifier(GizmoAxis Axis = GizmoAxis.X, float MergeDistance = 0.001f) : MeshModifier
{
    public override string Name => "Mirror";

    public override EditMesh Apply(EditMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh, nameof(mesh));

        if (mesh.Faces.Length * 2L > MaxFaces)
        {
            return mesh;
        }

        var axis = TransformGizmo.Direction(Axis == GizmoAxis.None ? GizmoAxis.X : Axis);
        var vertices = new List<Vector3>(mesh.Vertices);
        var image = new int[mesh.Vertices.Length];

        for (var v = 0; v < image.Length; v++)
        {
            var at = mesh.Vertices[v];
            var distance = Vector3.Dot(at, axis);

            if (MathF.Abs(distance) <= MergeDistance)
            {
                vertices[v] = at - (axis * distance);
                image[v] = v;
                continue;
            }

            image[v] = vertices.Count;
            vertices.Add(at - (axis * (2f * distance)));
        }

        var faces = new List<EditFace>(mesh.Faces);

        foreach (var face in mesh.Faces)
        {
            // A face lying in the plane is its own reflection; a second would fight with it.
            if (Array.TrueForAll(face.Vertices, v => image[v] == v))
            {
                continue;
            }

            faces.Add(face.With(Array.ConvertAll(face.Vertices, v => image[v]), face.TexCoords).Flipped());
        }

        return new EditMesh([.. vertices], [.. faces]);
    }
}
