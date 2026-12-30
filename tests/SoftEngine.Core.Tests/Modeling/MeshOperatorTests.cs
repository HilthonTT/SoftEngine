using SoftEngine.Core.Modeling;
using System.Numerics;

namespace SoftEngine.Core.Tests.Modeling;

public class MeshOperatorTests
{
    private static EditMesh Move(MeshEdit edit, Vector3 by)
    {
        var vertices = (Vector3[])edit.Mesh.Vertices.Clone();

        foreach (var v in edit.Selection.Vertices)
        {
            vertices[v] += by;
        }

        return edit.Mesh.WithVertices(vertices);
    }

    [Fact]
    public void Extrude_AFaceOfABox_BuildsATallerBox()
    {
        var box = Shapes.Box();
        var edit = MeshOperators.Extrude(box, Shapes.Top(box))!;
        var tall = Move(edit, Vector3.UnitY);

        Shapes.AssertClosed(tall);
        Assert.Equal(12, tall.Vertices.Length);
        Assert.Equal(10, tall.Faces.Length);
        Assert.Equal(12f, Shapes.Volume(tall), 3);
        Assert.Equal(Vector3.UnitY, tall.FaceNormal(Assert.Single(edit.Selection.Faces)));
    }

    [Fact]
    public void Extrude_TwoNeighbouringFaces_PutsNoWallBetweenThem()
    {
        var box = Shapes.Box();
        var pair = MeshSelection.OfFaces(box, [Shapes.FaceToward(box, Vector3.UnitY), Shapes.FaceToward(box, Vector3.UnitX)]);
        var edit = MeshOperators.Extrude(box, pair)!;

        Assert.Equal(6 + 6, edit.Mesh.Faces.Length);
        Shapes.AssertClosed(Move(edit, new Vector3(1f, 1f, 0f)));
    }

    [Fact]
    public void Extrude_ALonePlane_LeavesAClosedBox()
    {
        var plane = Shapes.Grid(2);
        var box = Move(MeshOperators.Extrude(plane, MeshSelection.All(plane, SelectMode.Face))!, Vector3.UnitY);

        Shapes.AssertClosed(box);
        Assert.Equal(4f, Shapes.Volume(box), 3);
    }

    [Fact]
    public void Extrude_AnOpenEdge_AddsAFaceThatAgreesWithItsNeighbour()
    {
        var plane = Shapes.Grid(1);
        var edge = plane.Topology.Edges.First(e => plane.Vertices[e.A].X > 0f && plane.Vertices[e.B].X > 0f);
        var wide = Move(MeshOperators.Extrude(plane, MeshSelection.OfEdges(plane, [edge]))!, Vector3.UnitX);

        Assert.Equal(2, wide.Faces.Length);
        Assert.Equal(6, wide.Vertices.Length);
        Assert.Equal(plane.FaceNormal(0), wide.FaceNormal(1));
    }

    [Fact]
    public void Inset_AFace_ShrinksItEvenlyWithoutMovingTheRest()
    {
        var box = Shapes.Box();
        var edit = MeshOperators.Inset(box, Shapes.Top(box), 0.25f)!;

        Shapes.AssertClosed(edit.Mesh);
        Assert.Equal(8f, Shapes.Volume(edit.Mesh), 3);
        Assert.All(edit.Selection.Vertices, v => Assert.Equal(0.75f, MathF.Abs(edit.Mesh.Vertices[v].X), 4));
        Assert.All(edit.Selection.Vertices, v => Assert.Equal(0.75f, MathF.Abs(edit.Mesh.Vertices[v].Z), 4));
    }

    [Fact]
    public void Subdivide_OneFace_LeavesNoCrackBesideIt()
    {
        var box = Shapes.Box();
        var edit = MeshOperators.Subdivide(box, Shapes.Top(box))!;

        Shapes.AssertClosed(edit.Mesh);
        Assert.Equal(4, edit.Selection.Faces.Count);
        Assert.Equal(8f, Shapes.Volume(edit.Mesh), 3);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void LoopCut_ABox_GoesAllTheWayRound(int cuts)
    {
        var box = Shapes.Box();
        var edit = MeshOperators.LoopCut(box, box.Topology.Edges[0], cuts)!;

        Shapes.AssertClosed(edit.Mesh);
        Assert.Equal(6 + (4 * cuts), edit.Mesh.Faces.Length);
        Assert.Equal(4 * cuts, edit.Selection.Edges.Count);
        Assert.Equal(8f, Shapes.Volume(edit.Mesh), 3);
    }

    [Fact]
    public void LoopCut_BesideAFaceThatIsNotAQuad_LeavesNoCrack()
    {
        var box = Shapes.Box();
        var odd = MeshOperators.Subdivide(box, Shapes.Top(box))!.Mesh;

        foreach (var edge in odd.Topology.Edges)
        {
            if (MeshOperators.LoopCut(odd, edge, 2) is { } edit)
            {
                Shapes.AssertClosed(edit.Mesh);
            }
        }
    }

    [Fact]
    public void EdgeLoop_InAGrid_RunsStraightAcross()
    {
        var grid = Shapes.Grid(4);
        var inner = grid.Topology.Edges.First(e => grid.Vertices[e.A].X == 0f && grid.Vertices[e.B].X == 0f);

        var loop = MeshOperators.EdgeLoop(grid, inner);

        Assert.Equal(4, loop.Count);
        Assert.All(loop, e => Assert.Equal(0f, grid.Vertices[e.A].X));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(12)]
    public void Bevel_EdgesOfABox_StaysClosedAndOnlyCutsAway(int count)
    {
        var box = Shapes.Box();
        var edit = MeshBevel.Bevel(box, MeshSelection.OfEdges(box, box.Topology.Edges.Take(count)), 0.2f)!;

        Shapes.AssertClosed(edit.Mesh);
        Assert.InRange(Shapes.Volume(edit.Mesh), 7f, 7.99f);
    }

    [Fact]
    public void Bevel_EveryEdgeOfABox_CapsEachCornerWithATriangle()
    {
        var box = Shapes.Box();
        var mesh = MeshBevel.Bevel(box, MeshSelection.All(box, SelectMode.Edge), 0.2f)!.Mesh;

        Assert.Equal(6 + 12 + 8, mesh.Faces.Length);
        Assert.Equal(8, mesh.Faces.Count(face => face.Count == 3));
    }

    [Fact]
    public void Bevel_AnyEdgeWhereFourMeet_StaysClosed()
    {
        var box = Shapes.Box();
        var fine = MeshOperators.Subdivide(box, MeshSelection.All(box, SelectMode.Face))!.Mesh;

        foreach (var edge in fine.Topology.Edges)
        {
            Shapes.AssertClosed(MeshBevel.Bevel(fine, MeshSelection.OfEdges(fine, [edge]), 0.1f)!.Mesh);
        }
    }

    [Fact]
    public void Delete_AFace_LeavesItsVerticesToTheOthers()
    {
        var box = Shapes.Box();
        var open = MeshOperators.Delete(box, Shapes.Top(box), SelectMode.Face)!.Mesh;

        Assert.Equal(5, open.Faces.Length);
        Assert.Equal(8, open.Vertices.Length);
    }

    [Fact]
    public void Delete_AVertex_TakesItsFacesAndNothingElse()
    {
        var box = Shapes.Box();
        var open = MeshOperators.Delete(box, MeshSelection.OfVertices(box, [0]), SelectMode.Vertex)!.Mesh;

        Assert.Equal(3, open.Faces.Length);
        Assert.Equal(7, open.Vertices.Length);
    }

    [Fact]
    public void MakeFace_OverAHole_FacesOutward()
    {
        var box = Shapes.Box();
        var top = Shapes.Top(box);
        var open = MeshOperators.Delete(box, top, SelectMode.Face)!.Mesh;

        var rim = open.Topology.Edges.Where(e => open.Topology.FacesAt(e).Count == 1);
        var closed = MeshOperators.MakeFace(open, MeshSelection.OfEdges(open, rim))!.Mesh;

        Shapes.AssertClosed(closed);
        Assert.Equal(8f, Shapes.Volume(closed), 3);
        Assert.Null(MeshOperators.MakeFace(closed, Shapes.Top(closed)));
    }

    [Fact]
    public void DissolveEdges_UndoesALoopCut()
    {
        var box = Shapes.Box();
        var cut = MeshOperators.LoopCut(box, box.Topology.Edges[0], 1)!;
        var back = MeshOperators.DissolveEdges(cut.Mesh, cut.Selection)!.Mesh;

        Shapes.AssertClosed(back);
        Assert.Equal(6, back.Faces.Length);
        Assert.Equal(8, back.Vertices.Length);
    }

    [Fact]
    public void MergeAtCenter_OfAFace_MakesAPyramid()
    {
        var box = Shapes.Box();
        var pyramid = MeshOperators.MergeAtCenter(box, Shapes.Top(box))!.Mesh;

        Shapes.AssertClosed(pyramid);
        Assert.Equal(5, pyramid.Vertices.Length);
        Assert.Equal(8f / 3f, Shapes.Volume(pyramid), 3);
    }

    [Fact]
    public void RecalculateNormals_TurnsFlippedFacesBackOut()
    {
        var box = Shapes.Box();
        var mixed = MeshOperators.FlipNormals(box, MeshSelection.OfFaces(box, [0, 3, 4, 5]))!.Mesh;
        var mended = MeshOperators.RecalculateNormals(mixed, MeshSelection.All(mixed, SelectMode.Face))!.Mesh;

        Shapes.AssertClosed(mended);
        Assert.Equal(8f, Shapes.Volume(mended), 3);
    }

    [Fact]
    public void Tools_WithNothingSelected_DoNothing()
    {
        var box = Shapes.Box();
        var none = MeshSelection.None(SelectMode.Face);

        Assert.Null(MeshOperators.Extrude(box, none));
        Assert.Null(MeshOperators.Inset(box, none, 0.1f));
        Assert.Null(MeshOperators.Subdivide(box, none));
        Assert.Null(MeshBevel.Bevel(box, none, 0.1f));
        Assert.Null(MeshOperators.Delete(box, none, SelectMode.Vertex));
        Assert.Null(MeshOperators.MergeAtCenter(box, none));
        Assert.Null(MeshOperators.MakeFace(box, none));
        Assert.Null(MeshOperators.Duplicate(box, none));
        Assert.Null(MeshOperators.DissolveEdges(box, none));
    }

    [Fact]
    public void Selection_ChangingMode_KeepsWhatTheNewModeCanHold()
    {
        var box = Shapes.Box();
        var top = Shapes.Top(box);

        Assert.Equal(4, top.In(box, SelectMode.Vertex).Vertices.Count);
        Assert.Equal(top.Faces, top.In(box, SelectMode.Vertex).In(box, SelectMode.Face).Faces);
        Assert.Equal(5, top.Grown(box).Faces.Count);
        Assert.Equal(5, top.Inverted(box).Faces.Count);
        Assert.Equal(6, top.Linked(box).Faces.Count);
    }
}
