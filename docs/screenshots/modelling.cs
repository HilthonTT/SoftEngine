#:project ../../src/SoftEngine.Core/SoftEngine.Core.csproj
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true

// Draws the frames of modelling.gif, a cube worked into a cup with the editor's own tools, and
// saves the result as the scene the Edit Mode screenshot opens. Run by capture.ps1.
//
//     dotnet run modelling.cs -- <folder for frames> <scene file to write>

using SoftEngine.Core.Buffers;
using SoftEngine.Core.Geometry;
using SoftEngine.Core.Geometry.Primitives;
using SoftEngine.Core.Imaging;
using SoftEngine.Core.Modeling;
using SoftEngine.Core.Modeling.Modifiers;
using SoftEngine.Core.Pipeline;
using SoftEngine.Core.Pipeline.PostProcess;
using SoftEngine.Core.Rasterization;
using SoftEngine.Core.Rasterization.Painters;
using SoftEngine.Core.Scenes;
using SoftEngine.Core.Scenes.Cameras;
using SoftEngine.Core.Scenes.Lights;
using SoftEngine.Core.Scenes.Projections;
using SoftEngine.Core.Scenes.Serialization;
using System.Numerics;

const int Width = 640, Height = 400, Factor = 2;
const int Background = unchecked((int)0xFF3B3B3B);

var renderer = new Renderer();
renderer.Settings.EditPixelSize = Factor;

var box = new Box(2f, 2f, 2f) { Name = "Cup" };
var world = new SimpleWorld();
world.Meshes.Add(box);
world.Lights.Add(new DirectionalLight { Direction = Vector3.Normalize(new Vector3(-0.5f, -1f, -0.7f)) });

var scene = new Scene
{
    Surface = new FrameBuffer(Width * Factor, Height * Factor) { Stats = renderer.Stats },
    Camera = new Turning(),
    Projection = new PerspectiveProjection(MathF.PI / 4f, 0.1f, 100f),
    World = world,
};

var frame = 0;
var session = new EditSession(box);
renderer.Settings.EditSession = session;

SelectTop();
Hold(8);

Animate("Inset", 12, t => (mesh, selection) => MeshOperators.Inset(mesh, selection, 0.25f * t));
Animate("Extrude", 16, t => (mesh, selection) => Raise(MeshOperators.Extrude(mesh, selection), -1.7f * t));

session.Select(MeshSelection.OfEdges(session.Cage, [Upright()]));
Hold(6);
Animate("Loop Cut", 8, _ => (mesh, _) => MeshOperators.LoopCut(mesh, Upright(), 2));
Animate("Scale", 14, t => (mesh, selection) => Widen(mesh, selection, 1f + 0.3f * t));

session.Select(MeshSelection.None(SelectMode.Edge));
Hold(6);

for (var level = 1; level <= 3; level++)
{
    var smooth = MeshOperators.SetSmooth(session.Cage, MeshSelection.All(session.Cage, SelectMode.Face), true)?.Mesh ?? session.Cage;
    box.SetModel(new MeshModel(smooth, [new SubdivisionModifier(level)]));
    Hold(8);
}

renderer.Settings.EditSession = null;
Hold(36);

box.SetModel(box.Model! with { Modifiers = [new SubdivisionModifier(2)] });
var document = SceneSerializer.Capture(scene, new RendererSettings { ShowXZGrid = true }, new PostProcessStack(), [box]);
document.World = new() { Demo = "cube" };

var tilted = Quaternion.Concatenate(
    Quaternion.CreateFromAxisAngle(Vector3.UnitY, -0.2f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.6f));

document.Camera = new() { Position = new Vector3(0f, 0f, -7f), Orientation = tilted, ReferenceDistance = 7f };
SceneSerializer.Save(args[1], document);

Console.WriteLine($"{frame} frames");

void SelectTop() => session.Select(MeshSelection.OfFaces(session.Cage,
    Enumerable.Range(0, session.Cage.Faces.Length).Where(face => session.Cage.FaceNormal(face).Y > 0.9f)));

// One of the cube's four outer corners, which the loop cut goes round.
EdgeKey Upright() => session.Start.Topology.Edges.First(edge =>
{
    var (a, b) = (session.Start.Vertices[edge.A], session.Start.Vertices[edge.B]);
    return MathF.Abs(a.Y - b.Y) > 1.9f && MathF.Abs(a.X) > 0.99f && MathF.Abs(a.Z) > 0.99f;
});

static MeshEdit? Raise(MeshEdit? edit, float height) => edit is null ? null : Move(edit, at => at + new Vector3(0f, height, 0f));

static MeshEdit Widen(EditMesh mesh, MeshSelection selection, float scale) =>
    Move(new MeshEdit(mesh, selection), at => at * new Vector3(scale, 1f, scale));

static MeshEdit Move(MeshEdit edit, Func<Vector3, Vector3> move)
{
    var vertices = edit.Mesh.Vertices.ToArray();

    foreach (var vertex in edit.Selection.Vertices)
    {
        vertices[vertex] = move(vertices[vertex]);
    }

    return edit with { Mesh = edit.Mesh.WithVertices(vertices) };
}

void Animate(string name, int frames, Func<float, Func<EditMesh, MeshSelection, MeshEdit?>> tool)
{
    session.Begin();

    for (var i = 1; i <= frames; i++)
    {
        session.Show(tool(i / (float)frames));
        Draw();
    }

    session.Confirm(name);
    Hold(6);
}

void Hold(int frames)
{
    for (var i = 0; i < frames; i++)
    {
        Draw();
    }
}

void Draw()
{
    ((Turning)scene.Camera).Angle = 0.5f + frame * 0.012f;
    renderer.Render(scene, new PhongPainter());

    var screen = scene.Surface.Screen;

    for (var i = 0; i < screen.Length; i++)
    {
        screen[i] = (screen[i] & 0xFFFFFF) == 0 ? Background : screen[i];
    }

    var pixels = new int[Width * Height];
    SuperSampler.Resolve(scene.Surface, pixels, Width, Height, Factor);

    for (var i = 0; i < pixels.Length; i++)
    {
        pixels[i] |= unchecked((int)0xFF000000);
    }

    PngCodec.Save(Path.Combine(args[0], $"{frame++:D4}.png"), pixels, Width, Height);
}

internal sealed class Turning : ICamera
{
    public float Angle { get; set; }

    public Vector3 Position
    {
        get => new(MathF.Sin(Angle) * 5.2f, 3.6f, MathF.Cos(Angle) * 5.2f);
        set { }
    }

    public Matrix4x4 ViewMatrix => Matrix4x4.CreateLookAt(Position, Vector3.Zero, Vector3.UnitY);
}
