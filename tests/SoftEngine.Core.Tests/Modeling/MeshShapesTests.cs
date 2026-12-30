using SoftEngine.Core.Modeling;
using System.Numerics;

namespace SoftEngine.Core.Tests.Modeling;

public class MeshShapesTests
{
    [Fact]
    public void Block_IsClosedAndFacesOutward()
    {
        var block = MeshShapes.Block(new Vector3(5f, 0f, 0f), new Vector3(2f, 3f, 4f));

        Assert.Equal(6, block.Faces.Length);
        Assert.Equal(24f, Shapes.Volume(block), 2);
        AssertClosed(block);
    }

    [Fact]
    public void Lathe_ClosesItsEndsWithOnePolygonEach()
    {
        var cylinder = MeshShapes.Lathe([(1f, 0f), (1f, 1f), (1f, 2f)], 64);

        Assert.Equal((2 * 64) + 2, cylinder.Faces.Length);
        Assert.InRange(Shapes.Volume(cylinder), 6.2f, MathF.Tau);
        AssertClosed(cylinder);
    }

    [Fact]
    public void Lathe_RefusesAPointOnTheAxis() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => MeshShapes.Lathe([(1f, 0f), (0f, 1f)], 8));

    [Fact]
    public void Skin_RefusesSectionsThatDoNotMatch() =>
        Assert.Throws<ArgumentException>(() => MeshShapes.Skin([new Vector3[4], new Vector3[5]]));

    private static void AssertClosed(EditMesh mesh)
    {
        var uses = new Dictionary<(int, int), int>();

        foreach (var face in mesh.Faces)
        {
            for (var corner = 0; corner < face.Count; corner++)
            {
                var edge = (face.Vertices[corner], face.Vertices[face.Next(corner)]);
                uses[edge] = uses.GetValueOrDefault(edge) + 1;
            }
        }

        Assert.All(uses, use =>
        {
            Assert.Equal(1, use.Value);
            Assert.True(uses.ContainsKey((use.Key.Item2, use.Key.Item1)));
        });
    }
}
