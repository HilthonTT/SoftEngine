using SoftEngine.Core.Buffers;
using SoftEngine.Core.Diagnostics;
using SoftEngine.Core.Geometry;
using SoftEngine.Core.Geometry.Primitives;
using SoftEngine.Core.Pipeline;
using SoftEngine.Core.Rasterization.Painters;
using SoftEngine.Core.Scenes;
using SoftEngine.Core.Scenes.Cameras;
using SoftEngine.Core.Scenes.Projections;
using System.Numerics;

namespace SoftEngine.Core.Tests.Geometry;

/// <summary>Back-face culling where the plain perspective test gives the wrong answer.</summary>
public class TriangleFacingTests
{
    private sealed class FixedCamera(Vector3 position) : ICamera
    {
        public Vector3 Position { get; set; } = position;

        public Matrix4x4 ViewMatrix => Matrix4x4.CreateLookAt(Position, Vector3.Zero, Vector3.UnitY);
    }

    private static readonly IProjection Orthographic = new OrthographicProjection(10f, 0.1f, 50f);
    private static readonly IProjection Perspective = new PerspectiveProjection(1f, 0.1f, 50f);

    private static int DrawnPixels(IMesh mesh, IProjection projection, bool culling)
    {
        var renderer = new Renderer();
        renderer.Settings.BackFaceCulling = culling;

        var scene = new Scene
        {
            Surface = new FrameBuffer(128, 128) { Stats = renderer.Stats },
            Camera = new FixedCamera(new Vector3(0f, 0f, 10f)),
            Projection = projection,
            World = new SimpleWorld { Meshes = [mesh] },
        };

        renderer.Render(scene, new ClassicPainter());

        var covered = 0;

        foreach (var pixel in scene.Surface.Screen)
        {
            if ((pixel & 0xFFFFFF) != 0)
            {
                covered++;
            }
        }

        return covered;
    }

    /// <summary>A panel right of the axis, leaning just enough that only parallel rays see its front.</summary>
    private static Mesh LeaningPanel()
    {
        Vector3[] vertices = [new(3f, -1f, 2f), new(3.4f, -1f, 0f), new(3.4f, 1f, 0f), new(3f, 1f, 2f)];

        // Counter-clockwise seen from the camera at +Z.
        return new Mesh(vertices, [new(0, 1, 2), new(0, 2, 3)], null, [new ColorRGB(255, 0, 0), new ColorRGB(255, 0, 0)]);
    }

    [Fact]
    public void Orthographic_FaceTurnedTowardsTheParallelRays_IsNotCulled()
    {
        var unculled = DrawnPixels(LeaningPanel(), Orthographic, culling: false);

        Assert.True(unculled > 0);
        Assert.Equal(unculled, DrawnPixels(LeaningPanel(), Orthographic, culling: true));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MirroredMesh_KeepsItsNearFaces(bool orthographic)
    {
        var projection = orthographic ? Orthographic : Perspective;

        // Without mirroring the winding test too, the far, inner faces are drawn instead.
        var plain = NearestDepth(new Cube { Scale = new Vector3(2f) }, projection);
        var mirrored = NearestDepth(new Cube { Scale = new Vector3(-2f, 2f, 2f) }, projection);

        Assert.Equal(plain, mirrored);
    }

    private static int NearestDepth(IMesh mesh, IProjection projection)
    {
        var renderer = new Renderer();
        renderer.Settings.BackFaceCulling = true;

        var scene = new Scene
        {
            Surface = new FrameBuffer(128, 128) { Stats = renderer.Stats },
            Camera = new FixedCamera(new Vector3(0f, 0f, 10f)),
            Projection = projection,
            World = new SimpleWorld { Meshes = [mesh] },
        };

        renderer.Render(scene, new ClassicPainter());

        return scene.Surface.GetDepth(64, 64);
    }

    [Fact]
    public void Orthographic_TransparentSurfaces_BlendBackToFront()
    {
        static int Centre(bool nearFirst)
        {
            var near = Panel(2f, new ColorRGB(255, 0, 0));
            var far = Panel(-2f, new ColorRGB(0, 0, 255));

            var renderer = new Renderer();

            var scene = new Scene
            {
                Surface = new FrameBuffer(64, 64) { Stats = renderer.Stats },
                Camera = new FixedCamera(new Vector3(0f, 0f, 10f)),
                Projection = Orthographic,
                World = new SimpleWorld { Meshes = nearFirst ? [near, far] : [far, near] },
            };

            renderer.Render(scene, new ClassicPainter());

            return scene.Surface.Screen[32 + 32 * 64];
        }

        var blended = Centre(nearFirst: false);

        Assert.Equal(blended, Centre(nearFirst: true));
        Assert.True(((blended >> 16) & 0xFF) > (blended & 0xFF), "the near, red panel should dominate");
    }

    private static Mesh Panel(float z, ColorRGB color) =>
        new([new(-3f, -3f, z), new(3f, -3f, z), new(3f, 3f, z), new(-3f, 3f, z)],
            [new(0, 1, 2), new(0, 2, 3)],
            null,
            [color, color])
        {
            Opacity = 0.7f,
        };
}
