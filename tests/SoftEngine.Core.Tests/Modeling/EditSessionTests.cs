using SoftEngine.Core.Buffers;
using SoftEngine.Core.Editing;
using SoftEngine.Core.Geometry;
using SoftEngine.Core.Geometry.Primitives;
using SoftEngine.Core.Gizmos;
using SoftEngine.Core.Modeling;
using SoftEngine.Core.Pipeline;
using SoftEngine.Core.Rasterization.Painters;
using SoftEngine.Core.Scenes;
using SoftEngine.Core.Scenes.Cameras;
using SoftEngine.Core.Scenes.Projections;
using System.Numerics;

namespace SoftEngine.Core.Tests.Modeling;

public class EditSessionTests
{
    private const int Size = 200;

    private sealed class FrontCamera : ICamera
    {
        public Vector3 Position { get; set; } = new(0f, 0f, 8f);

        public Matrix4x4 ViewMatrix => Matrix4x4.CreateLookAt(Position, Vector3.Zero, Vector3.UnitY);
    }

    private static Scene SceneOf(params IMesh[] meshes) => new()
    {
        Surface = new FrameBuffer(Size, Size),
        Camera = new FrontCamera(),
        Projection = new PerspectiveProjection(MathF.PI / 4f, 0.1f, 100f),
        World = new SimpleWorld { Meshes = [.. meshes] },
    };

    [Fact]
    public void OpeningASession_ChangesNothing()
    {
        var mesh = new Box(2f, 2f, 2f);
        var before = mesh.Geometry;

        _ = new EditSession(mesh);

        Assert.Equal(before, mesh.Geometry);
    }

    [Fact]
    public void Undo_PutsTheMeshBackExactly_AndRedoRepeatsIt()
    {
        var mesh = new Box(2f, 2f, 2f);
        var before = mesh.Geometry;
        var session = new EditSession(mesh);
        var history = new EditHistory();

        session.Select(Shapes.Top(session.Cage));
        history.Push(session.Run("Extrude", MeshOperators.Extrude));
        var after = mesh.Geometry;

        history.Undo();
        session.Sync();
        Assert.Equal(before, mesh.Geometry);
        Assert.Equal(6, session.Cage.Faces.Length);
        Assert.Single(session.Selection.Faces);

        history.Redo();
        Assert.Equal(after, mesh.Geometry);
        Assert.Equal(10, session.Cage.Faces.Length);
    }

    [Fact]
    public void Sync_AfterAnEarlierSessionsWorkIsUndone_CatchesUp()
    {
        var mesh = new Box(2f, 2f, 2f);
        var first = new EditSession(mesh);
        var edit = first.Run("Subdivide", MeshOperators.Subdivide)!;

        var second = new EditSession(mesh);
        edit.Revert();
        second.Sync();

        Assert.Equal(6, second.Cage.Faces.Length);
    }

    [Fact]
    public void ACancelledTool_LeavesNoTrace()
    {
        var mesh = new Box(2f, 2f, 2f);
        var before = mesh.Geometry;
        var session = new EditSession(mesh);

        session.Begin();
        session.Show((cage, all) => MeshBevel.Bevel(cage, all, 0.3f));
        Assert.NotEqual(before, mesh.Geometry);
        session.Cancel();

        Assert.Equal(before, mesh.Geometry);
        Assert.Null(session.Confirm("Bevel"));
    }

    [Fact]
    public void Transform_ATypedDistance_MovesTheSelectionThatFarInTheWorld()
    {
        var mesh = new Box(2f, 2f, 2f) { Scale = new Vector3(2f), Position = new Vector3(0f, 1f, 0f) };
        var session = new EditSession(mesh);
        session.Select(Shapes.Top(session.Cage));

        var transform = new ModalTransform();
        Assert.True(transform.Begin(SceneOf(mesh), session, GizmoMode.Translate, 100, 100));
        transform.Constrain(GizmoAxis.Y);
        Assert.True(transform.Type('1'));
        Assert.True(transform.Type('.'));
        Assert.True(transform.Type('5'));
        Assert.False(transform.Type('q'));

        // A unit and a half in the world is three quarters inside a mesh scaled by two.
        Assert.Equal(1.75f, session.Cage.Vertices.Max(at => at.Y), 4);

        transform.Type('-');
        Assert.Equal(0.25f, session.Cage.Vertices.Max(at => at.Y), 4);

        Assert.NotNull(transform.Confirm());
        Assert.Null(transform.Target);
    }

    [Fact]
    public void Transform_SeveralMeshes_TurnAboutTheirMiddleAsOneEdit()
    {
        var left = new Box { Position = -Vector3.UnitX };
        var right = new Box { Position = Vector3.UnitX };

        var transform = new ModalTransform();
        transform.Begin(SceneOf(left, right), [left, right], GizmoMode.Rotate, 150, 100);
        transform.Constrain(GizmoAxis.Z);
        transform.Type('9');
        transform.Type('0');

        Assert.True(Vector3.Distance(right.Position, Vector3.UnitY) < 1e-4f, $"{right.Position}");
        Assert.True(Vector3.Distance(left.Position, -Vector3.UnitY) < 1e-4f, $"{left.Position}");

        var edit = transform.Confirm()!;
        edit.Revert();
        Assert.Equal(Vector3.UnitX, right.Position);
        Assert.Equal(-Vector3.UnitX, left.Position);
    }

    [Fact]
    public void Picking_FindsWhatFacesTheViewer_AndNotWhatIsBehind()
    {
        var mesh = new Box(2f, 2f, 2f);
        var scene = SceneOf(mesh);
        var session = new EditSession(mesh);
        var settings = new RendererSettings { EditSession = session, BackFaceCulling = true };

        new Renderer { Settings = settings }.Render(scene, new FlatPainter());

        var all = (Low: Vector2.Zero, High: new Vector2(Size));

        Assert.Equal(4, EditPicker.Box(scene, session, all.Low, all.High).Vertices.Count);
        Assert.Equal(8, EditPicker.Box(scene, session, all.Low, all.High, throughSurface: true).Vertices.Count);

        var face = EditPicker.Face(scene, session, new Vector2(Size / 2f))!.Value;
        Assert.Equal(Vector3.UnitZ, session.Cage.FaceNormal(face));

        // The near corner: at depth 7 the frustum is 7 tan(22.5 degrees) high either side.
        var corner = (Size - 1) / 2f * (1f + (1f / (7f * MathF.Tan(MathF.PI / 8f))));
        var vertex = EditPicker.Vertex(scene, session, new Vector2(corner, Size - 1 - corner), 5f)!.Value;
        Assert.Equal(Vector3.One, session.Cage.Vertices[vertex]);

        Assert.NotNull(EditPicker.Edge(scene, session, new Vector2(Size / 2f, Size - 1 - corner), 5f));
    }

    [Fact]
    public void ExportedObj_ReadsBackTheSameShape()
    {
        var box = new Box(2f, 2f, 2f) { Position = new Vector3(3f, 0f, 0f), Scale = new Vector3(-1f, 1f, 1f) };
        using var text = new StringWriter();

        ObjExporter.Write(text, [box, new Box()]);

        var lines = text.ToString().Split('\n').Select(line => line.Trim()).ToList();
        Assert.Equal(16, lines.Count(line => line.StartsWith("v ", StringComparison.Ordinal)));
        Assert.Equal(12, lines.Count(line => line.StartsWith("f ", StringComparison.Ordinal)));

        // Mirroring turns faces inside out unless their corners are written the other way round.
        var at = lines.Where(line => line.StartsWith("v ", StringComparison.Ordinal)).Take(8)
            .Select(line => line.Split(' ')[1..].Select(float.Parse).ToArray()).Select(v => new Vector3(v[0] - 3f, v[1], v[2])).ToArray();
        var faces = lines.Where(line => line.StartsWith("f ", StringComparison.Ordinal)).Take(6)
            .Select(line => new EditFace([.. line.Split(' ')[1..].Select(corner => int.Parse(corner.Split('/')[0]) - 1)])).ToArray();

        Assert.Equal(8f, Shapes.Volume(new EditMesh(at, faces)), 3);
    }

    [Fact]
    public void AModalTool_WorksFromWhereItBegan_NotFromItsLastResult()
    {
        var session = new EditSession(new Box(2f, 2f, 2f));
        session.Select(Shapes.Top(session.Cage));

        var tool = ModalMeshTool.Distance(session, "Inset", 0.01f, MeshOperators.Inset);
        tool.Drag(10f);
        tool.Drag(50f);
        Assert.Equal(0.5f, tool.Amount, 5);

        tool.Type(',');
        tool.Type('2');
        tool.Type('5');
        Assert.Equal(0.25f, tool.Amount, 5);
        Assert.Equal(10, session.Cage.Faces.Length);

        tool.Backspace();
        Assert.Equal(0.2f, tool.Amount, 5);
        Assert.NotNull(tool.Confirm());
    }

    [Fact]
    public void AModalCount_StaysWithinReason()
    {
        var session = new EditSession(new Box(2f, 2f, 2f));
        var edge = session.Cage.Topology.Edges[0];
        var tool = ModalMeshTool.Count(session, "Loop Cut", (cage, _, cuts) => MeshOperators.LoopCut(cage, edge, cuts));

        tool.Turn(-5);
        Assert.Equal(1f, tool.Amount);

        foreach (var digit in "99999999999")
        {
            tool.Type(digit);
        }

        Assert.Equal(ModalMeshTool.MaxCount, (int)tool.Amount);
        tool.Cancel();
        Assert.Equal(6, session.Cage.Faces.Length);
    }

    [Fact]
    public void Append_AMirroredMesh_KeepsItsOutside()
    {
        var box = Shapes.Box();
        var edit = MeshOperators.Append(EditMesh.Empty, box, Matrix4x4.CreateScale(-1f, 1f, 1f), SelectMode.Face);

        Assert.Equal(8f, Shapes.Volume(edit.Mesh), 3);
        Assert.Equal(6, edit.Selection.Faces.Count);
    }
}
