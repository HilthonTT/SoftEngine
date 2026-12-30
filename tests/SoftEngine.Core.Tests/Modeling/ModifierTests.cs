using SoftEngine.Core.Gizmos;
using SoftEngine.Core.Modeling;
using SoftEngine.Core.Modeling.Modifiers;
using System.Numerics;

namespace SoftEngine.Core.Tests.Modeling;

public class ModifierTests
{
    [Fact]
    public void Subdivision_OfABox_RoundsItAndStaysClosed()
    {
        var round = new SubdivisionModifier(2).Apply(Shapes.Box());

        Shapes.AssertClosed(round);
        Assert.Equal(6 * 4 * 4, round.Faces.Length);

        // Worked by hand from the Catmull-Clark rules: 5/9 after one level, 55/108 after two, 1/2 in the limit.
        var corner = round.Vertices.Max(at => at.X + at.Y + at.Z) / 3f;
        Assert.Equal(55f / 108f, corner, 4);
    }

    [Fact]
    public void Subdivision_OfAPlane_KeepsItFlatAndItsEdgesStraight()
    {
        var plane = new SubdivisionModifier(1).Apply(Shapes.Grid(2));

        Assert.All(plane.Vertices, at => Assert.Equal(0f, at.Y, 5));
        Assert.Equal(1f, plane.Vertices.Where(at => MathF.Abs(at.Z) < 0.4f).Max(at => at.X), 4);
    }

    [Fact]
    public void Mirror_OfHalfABox_MakesAWholeOne()
    {
        var box = Shapes.Box();
        var open = MeshOperators.Delete(box, MeshSelection.OfFaces(box, [Shapes.FaceToward(box, -Vector3.UnitX)]), SelectMode.Face)!.Mesh;
        var half = open.WithVertices(Array.ConvertAll(open.Vertices, at => at with { X = MathF.Max(at.X, 0f) }));

        var whole = new MirrorModifier(GizmoAxis.X).Apply(half);

        Shapes.AssertClosed(whole);
        Assert.Equal(8f, Shapes.Volume(whole), 3);
    }

    [Fact]
    public void Solidify_APlane_MakesAClosedSlab()
    {
        foreach (var thickness in new[] { 0.5f, -0.5f })
        {
            var slab = new SolidifyModifier(thickness).Apply(Shapes.Grid(2));

            Shapes.AssertClosed(slab);
            Assert.Equal(2f, Shapes.Volume(slab), 3);
        }
    }

    [Fact]
    public void Array_SetsCopiesSideBySide()
    {
        var row = new ArrayModifier(3, Vector3.UnitX).Apply(Shapes.Box());

        Assert.Equal(18, row.Faces.Length);
        Assert.Equal(5f, row.Vertices.Max(at => at.X), 4);
    }

    [Fact]
    public void Modifiers_AskedForFarTooMuch_StopRatherThanRunOutOfMemory()
    {
        var model = new MeshModel(Shapes.Box(), [new SubdivisionModifier(100), new ArrayModifier(int.MaxValue, Vector3.UnitX), new MirrorModifier()]);

        Assert.InRange(model.Evaluate().Faces.Length, 6, MeshModifier.MaxFaces * 5);
    }

    [Fact]
    public void Bevel_OfABox_TakesOffEveryEdge()
    {
        var mesh = new BevelModifier(0.1f).Apply(Shapes.Box());

        Shapes.AssertClosed(mesh);
        Assert.Equal(26, mesh.Faces.Length);
    }
}
