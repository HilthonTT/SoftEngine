using SoftEngine.Core.Geometry;
using SoftEngine.Core.Geometry.Primitives;
using SoftEngine.Core.Modeling;
using System.Numerics;

namespace SoftEngine.Core.Tests.Modeling;

public class EditMeshConverterTests
{
    [Fact]
    public void FromMesh_ABox_HasEightVerticesAndSixQuads()
    {
        var box = Shapes.Box();

        Assert.Equal(8, box.Vertices.Length);
        Assert.Equal(6, box.Faces.Length);
        Assert.All(box.Faces, face => Assert.Equal(4, face.Count));
        Shapes.AssertClosed(box);
    }

    [Theory]
    [InlineData(PrimitiveShape.UvSphere)]
    [InlineData(PrimitiveShape.IcoSphere)]
    [InlineData(PrimitiveShape.Cylinder)]
    [InlineData(PrimitiveShape.Cone)]
    public void FromMesh_AClosedPrimitive_IsClosedAndHasItsVolume(PrimitiveShape shape)
    {
        var mesh = PrimitiveFactory.Create(shape);
        var model = EditMeshConverter.FromMesh(mesh);

        var volume = mesh.Triangles.Sum(t =>
            Vector3.Dot(mesh.Vertices[t.I0], Vector3.Cross(mesh.Vertices[t.I1], mesh.Vertices[t.I2]))) / 6f;

        Shapes.AssertClosed(model);
        Assert.True(volume > 0f);
        Assert.Equal(volume, Shapes.Volume(model), volume * 1e-3f);
    }

    [Fact]
    public void ToGeometry_OfACylinder_KeepsItsSideSmoothAndItsEndsFlat()
    {
        var geometry = EditMeshConverter.ToGeometry(EditMeshConverter.FromMesh(new Cylinder(1f, 2f, 32)));

        for (var v = 0; v < geometry.Vertices.Length; v++)
        {
            var normal = geometry.Normals[v];
            var radial = Vector3.Normalize(geometry.Vertices[v] with { Y = 0f });

            Assert.True(MathF.Abs(normal.Y) > 0.999f || Vector3.Dot(normal, radial) > 0.999f, $"{normal} at {geometry.Vertices[v]}");
        }
    }

    [Fact]
    public void ToGeometry_KeepsTextureCoordinates()
    {
        var source = new PlaneMesh(2f, 2f, 2, 2);
        var geometry = EditMeshConverter.ToGeometry(EditMeshConverter.FromMesh(source));

        for (var v = 0; v < geometry.Vertices.Length; v++)
        {
            var was = Array.FindIndex(source.Vertices, at => Vector3.Distance(at, geometry.Vertices[v]) < 1e-4f);
            Assert.Equal(source.TexCoords![was], geometry.TexCoords![v]);
        }
    }

    [Fact]
    public void ToGeometry_AConcaveFace_FillsOnlyItsInside()
    {
        // An L: two units square with a one-unit bite out of a corner.
        Vector3[] outline = [new(0, 0, 0), new(2, 0, 0), new(2, 1, 0), new(1, 1, 0), new(1, 2, 0), new(0, 2, 0)];
        var geometry = EditMeshConverter.ToGeometry(new EditMesh(outline, [new EditFace([0, 1, 2, 3, 4, 5])]));

        var areas = geometry.Triangles.Select(t => Vector3.Cross(
            geometry.Vertices[t.I1] - geometry.Vertices[t.I0], geometry.Vertices[t.I2] - geometry.Vertices[t.I0]).Z / 2f).ToList();

        Assert.All(areas, area => Assert.True(area > 0f));
        Assert.Equal(3f, areas.Sum(), 4);
    }

    [Fact]
    public void SetModel_OnAMesh_LeavesItsDuplicateAlone()
    {
        var mesh = new Box(2f, 2f, 2f);
        var copy = mesh.Duplicate();
        var before = copy.Vertices.ToArray();

        mesh.SetModel(new MeshModel(Shapes.Grid(4)));

        Assert.Equal(before, copy.Vertices);
        Assert.Equal(MathF.Sqrt(8f), mesh.BoundingRadius, 4);
    }
}
