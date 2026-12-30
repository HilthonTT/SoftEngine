using SoftEngine.Core.Geometry.Primitives;
using SoftEngine.Core.Modeling;
using System.Numerics;

namespace SoftEngine.Core.Tests.Modeling;

/// <summary>Meshes to model on, and the checks any closed one must go on passing.</summary>
internal static class Shapes
{
    /// <summary>Two units a side, about the origin.</summary>
    public static EditMesh Box() => EditMeshConverter.FromMesh(new Box(2f, 2f, 2f));

    public static EditMesh Grid(int cells) => EditMeshConverter.FromMesh(new PlaneMesh(cells, cells, cells, cells));

    public static int FaceToward(EditMesh mesh, Vector3 direction) =>
        Enumerable.Range(0, mesh.Faces.Length).MaxBy(f => Vector3.Dot(mesh.FaceNormal(f), direction));

    public static MeshSelection Top(EditMesh mesh) => MeshSelection.OfFaces(mesh, [FaceToward(mesh, Vector3.UnitY)]);

    public static float Volume(EditMesh mesh)
    {
        var geometry = EditMeshConverter.ToGeometry(mesh);

        return geometry.Triangles.Sum(t =>
            Vector3.Dot(geometry.Vertices[t.I0], Vector3.Cross(geometry.Vertices[t.I1], geometry.Vertices[t.I2]))) / 6f;
    }

    /// <summary>Every edge has two faces running opposite ways along it, no vertex is unused, and no face is a sliver.</summary>
    public static void AssertClosed(EditMesh mesh)
    {
        var directed = new HashSet<(int, int)>();

        foreach (var face in mesh.Faces)
        {
            Assert.Equal(face.Count, face.Vertices.Distinct().Count());

            for (var i = 0; i < face.Count; i++)
            {
                Assert.True(directed.Add((face.Vertices[i], face.Vertices[face.Next(i)])), "Two faces run the same way along an edge.");
            }
        }

        Assert.All(directed, edge => Assert.Contains((edge.Item2, edge.Item1), directed));
        Assert.All(Enumerable.Range(0, mesh.Vertices.Length), v => Assert.NotEmpty(mesh.Topology.FacesAt(v)));
        Assert.Equal(2, (mesh.Vertices.Length - mesh.Topology.Edges.Count) + mesh.Faces.Length);
    }
}
