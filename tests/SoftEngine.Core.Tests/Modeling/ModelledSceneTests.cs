using SoftEngine.Core.Buffers;
using SoftEngine.Core.Geometry;
using SoftEngine.Core.Geometry.Primitives;
using SoftEngine.Core.Modeling;
using SoftEngine.Core.Modeling.Modifiers;
using SoftEngine.Core.Scenes;
using SoftEngine.Core.Scenes.Cameras;
using SoftEngine.Core.Scenes.Projections;
using SoftEngine.Core.Scenes.Serialization;
using System.Numerics;
using System.Text.Json;

namespace SoftEngine.Core.Tests.Modeling;

public class ModelledSceneTests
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
    public void AScene_KeepsMeshesAddedDeletedAndModelled()
    {
        static Scene Loaded() => SceneOf(new Box(1f, 1f, 1f), new Box(2f, 2f, 2f), new Box(3f, 3f, 3f));

        var scene = Loaded();
        var sources = scene.World.Meshes.ToArray();
        var shaped = (Mesh)sources[2];

        scene.World.Meshes.RemoveAt(0);
        shaped.Position = Vector3.UnitZ;
        shaped.Name = "Shaped";
        shaped.SetModel(new MeshModel(EditMeshConverter.FromMesh(shaped), [new SubdivisionModifier(1), new BevelModifier { Enabled = false }]));

        var added = new Torus { Position = Vector3.UnitX };
        added.Material.Diffuse = new(10, 20, 30);
        scene.World.Meshes.Add(added);

        var json = SceneSerializer.ToJson(SceneSerializer.Capture(scene, sources: sources));
        var back = Loaded();
        SceneSerializer.Apply(SceneSerializer.FromJson(json), back);

        Assert.Equal(3, back.World.Meshes.Count);
        Assert.Equal(MathF.Sqrt(3f), back.World.Meshes[0].BoundingRadius, 4);

        var second = Assert.IsType<Mesh>(back.World.Meshes[1], exactMatch: false);
        Assert.Equal("Shaped", second.Name);
        Assert.Equal(Vector3.UnitZ, second.Position);
        Assert.Equal(shaped.Vertices, second.Vertices);
        Assert.Equal(shaped.Model!.Modifiers, second.Model!.Modifiers);

        Assert.Equal(Vector3.UnitX, back.World.Meshes[2].Position);
        Assert.Equal(added.Material.Diffuse, back.World.Meshes[2].Material!.Diffuse);
        Assert.NotEmpty(back.World.Meshes[2].Triangles);
    }

    [Theory]
    [InlineData("""{ "vertices": [0,0,0], "faces": [3], "corners": [0,1,2] }""")]
    [InlineData("""{ "vertices": [0,0], "faces": [], "corners": [] }""")]
    [InlineData("""{ "vertices": [0,0,0], "faces": [4], "corners": [0,0,0] }""")]
    public void AScene_WithBrokenGeometry_IsRefusedAndTouchesNothing(string geometry)
    {
        var scene = SceneOf(new Box());
        var document = SceneSerializer.FromJson($$"""{ "removed": [0], "meshes": [{ "index": -1, "geometry": {{geometry}} }] }""");

        Assert.Throws<JsonException>(() => SceneSerializer.Apply(document, scene));
        Assert.Single(scene.World.Meshes);
    }
}
