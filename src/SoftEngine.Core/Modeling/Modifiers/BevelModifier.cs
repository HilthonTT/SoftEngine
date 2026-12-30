using System.Numerics;

namespace SoftEngine.Core.Modeling.Modifiers;

/// <summary>Chamfers every edge sharper than an angle.</summary>
public sealed record BevelModifier(float Width = 0.05f, float AngleLimit = MathF.PI / 6f) : MeshModifier
{
    public override string Name => "Bevel";

    public override EditMesh Apply(EditMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh, nameof(mesh));

        if (mesh.Faces.Length * 4L > MaxFaces)
        {
            return mesh;
        }

        var limit = MathF.Cos(AngleLimit);

        var sharp = mesh.Topology.Edges.Where(edge =>
            mesh.Topology.FacesAt(edge) is { Count: 2 } sides &&
            Vector3.Dot(mesh.FaceNormal(sides[0]), mesh.FaceNormal(sides[1])) < limit);

        return MeshBevel.Bevel(mesh, MeshSelection.OfEdges(mesh, sharp), Width)?.Mesh ?? mesh;
    }
}
