using SoftEngine.Core.Acceleration;
using SoftEngine.Core.Geometry;
using SoftEngine.Core.Geometry.Primitives;
using SoftEngine.Core.Picking;
using SoftEngine.Core.Scenes;
using System.Numerics;

namespace SoftEngine.Core.Tests.Acceleration;

public class BvhTests
{
    private static SimpleWorld CubeGrid(int side, float spacing = 3f)
    {
        var world = new SimpleWorld();

        for (var x = 0; x < side; x++)
        {
            for (var y = 0; y < side; y++)
            {
                for (var z = 0; z < side; z++)
                {
                    world.Meshes.Add(new Cube
                    {
                        Position = new Vector3(
                            (x - side * 0.5f) * spacing,
                            (y - side * 0.5f) * spacing,
                            (z - side * 0.5f) * spacing),
                    });
                }
            }
        }

        return world;
    }

    private static IEnumerable<Ray> ProbeRays(int count)
    {
        var state = 12345u;

        uint Next()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state;
        }

        float Unit() => (Next() >> 8) / (float)(1 << 24);

        for (var i = 0; i < count; i++)
        {
            var origin = new Vector3(Unit() * 40f - 20f, Unit() * 40f - 20f, Unit() * 40f - 20f);
            var target = new Vector3(Unit() * 12f - 6f, Unit() * 12f - 6f, Unit() * 12f - 6f);

            var direction = target - origin;

            if (direction.LengthSquared() < 1e-6f)
            {
                continue;
            }

            yield return new Ray(origin, Vector3.Normalize(direction));
        }
    }

    [Fact]
    public void Build_CoversEveryTriangleExactlyOnce()
    {
        var geometry = SceneGeometry.Build(CubeGrid(3));
        var bvh = Bvh.Build(geometry);

        Assert.Equal(3 * 3 * 3 * new Cube().Triangles.Length, geometry.TriangleCount);

        Assert.True(bvh.LeafCount > 1);
        Assert.True(bvh.NodeCount >= 2 * bvh.LeafCount - 1);
    }

    [Fact]
    public void Intersect_AgreesWithTestingEveryTriangle()
    {
        var geometry = SceneGeometry.Build(CubeGrid(3));
        var bvh = Bvh.Build(geometry);

        var tested = 0;

        foreach (var ray in ProbeRays(400))
        {
            var expectedDistance = float.PositiveInfinity;

            for (var t = 0; t < geometry.TriangleCount; t++)
            {
                var (a, b, c) = geometry.Corners(t);

                if (Bvh.IntersectsTriangle(ray, a, b, c, out var distance, out _, out _) &&
                    distance < expectedDistance)
                {
                    expectedDistance = distance;
                }
            }

            var found = bvh.Intersect(ray, out var hit);

            Assert.Equal(!float.IsPositiveInfinity(expectedDistance), found);

            if (found)
            {
                Assert.Equal(expectedDistance, hit.Distance, 4);
                tested++;
            }
        }

        Assert.True(tested > 50, $"only {tested} of the probe rays hit anything");
    }

    [Fact]
    public void Pick_PastAHiddenMesh_ReportsTheIndexInTheWorld()
    {
        var world = new SimpleWorld();
        world.Meshes.Add(new Cube { Visible = false });
        world.Meshes.Add(new Cube());

        var ray = new Ray(new Vector3(0f, 0f, 10f), -Vector3.UnitZ);

        var accelerated = ScenePicker.Pick(Bvh.Build(SceneGeometry.Build(world)), ray);

        Assert.NotNull(accelerated);
        Assert.Equal(1, accelerated!.Value.MeshIndex);
        Assert.Equal(ScenePicker.Pick(world, ray)!.Value.MeshIndex, accelerated.Value.MeshIndex);
    }

    [Fact]
    public void Intersect_AgreesWithThePicker()
    {
        var world = CubeGrid(3, spacing: 2f);
        var bvh = Bvh.Build(SceneGeometry.Build(world));

        var compared = 0;

        foreach (var ray in ProbeRays(400))
        {
            var picked = ScenePicker.Pick(world, ray);
            var traced = bvh.Intersect(ray, out var hit);

            Assert.Equal(picked is not null, traced);

            if (picked is { } pick)
            {
                Assert.Equal(pick.Distance, hit.Distance, 3);
                Assert.Equal(pick.MeshIndex, bvh.Geometry.MeshIndex(hit.Triangle));

                var accelerated = ScenePicker.Pick(bvh, ray);

                Assert.NotNull(accelerated);
                Assert.Same(pick.Mesh, accelerated!.Value.Mesh);
                Assert.Equal(pick.MeshIndex, accelerated.Value.MeshIndex);
                Assert.Equal(pick.TriangleIndex, accelerated.Value.TriangleIndex);
                Assert.True((pick.Point - accelerated.Value.Point).Length() < 1e-3f);

                compared++;
            }
        }

        Assert.True(compared > 20, $"only {compared} rays hit the world");
    }

    [Fact]
    public void Intersect_RespectsTheDistanceLimit()
    {
        var world = new SimpleWorld();
        world.Meshes.Add(new Cube { Position = new Vector3(0, 0, 10f) });

        var bvh = Bvh.Build(SceneGeometry.Build(world));
        var ray = new Ray(Vector3.Zero, Vector3.UnitZ);

        Assert.True(bvh.Intersect(ray, out var hit));
        Assert.True(hit.Distance > 8f && hit.Distance < 10f, $"hit at {hit.Distance}");

        Assert.False(bvh.Intersect(ray, hit.Distance - 0.01f, out _));
        Assert.True(bvh.IsOccluded(ray, hit.Distance + 0.01f));
        Assert.False(bvh.IsOccluded(ray, hit.Distance - 0.01f));
    }

    [Fact]
    public void Intersect_ReportsWhereOnTheTriangleItLanded()
    {
        var world = new SimpleWorld();

        world.Meshes.Add(new Mesh(
            [new Vector3(0, 0, 0), new Vector3(4, 0, 0), new Vector3(0, 4, 0)],
            [new Triangle(0, 1, 2)]));

        var geometry = SceneGeometry.Build(world);
        var bvh = Bvh.Build(geometry);

        foreach (var (target, expectedU, expectedV) in new[]
        {
            (new Vector3(0.4f, 0.4f, 0f), 0.1f, 0.1f),
            (new Vector3(2f, 1f, 0f), 0.5f, 0.25f),
            (new Vector3(1f, 2f, 0f), 0.25f, 0.5f),
        })
        {
            var ray = new Ray(target + new Vector3(0, 0, 5f), -Vector3.UnitZ);

            Assert.True(bvh.Intersect(ray, out var hit));

            Assert.Equal(expectedU, hit.U, 4);
            Assert.Equal(expectedV, hit.V, 4);

            var (a, b, c) = geometry.Corners(hit.Triangle);
            var reconstructed = a * hit.W + b * hit.U + c * hit.V;

            Assert.True((reconstructed - target).Length() < 1e-3f, $"{reconstructed} vs {target}");
        }
    }

    [Fact]
    public void Intersect_FindsGeometryFromInsideIt()
    {
        var world = new SimpleWorld();
        world.Meshes.Add(new Cube { Scale = new Vector3(20f, 20f, 20f) });

        var bvh = Bvh.Build(SceneGeometry.Build(world));

        foreach (var direction in new[] { Vector3.UnitX, -Vector3.UnitY, Vector3.UnitZ })
        {
            Assert.True(bvh.Intersect(new Ray(Vector3.Zero, direction), out _));
        }
    }

    [Fact]
    public void Intersect_AnAxisAlignedRayAlongABoundingPlane_StillFindsTheEdgeItLandsOn()
    {
        // A ray straight down whose x is exactly one of the floor's edges: x has no direction, so
        // the box test multiplies a zero offset by an infinite reciprocal. The picker's centre
        // column under an axis-aligned camera lands here exactly.
        var world = new SimpleWorld();

        world.Meshes.Add(new Mesh(
            [new Vector3(0, 0, -1), new Vector3(2, 0, -1), new Vector3(2, 0, 1), new Vector3(0, 0, 1)],
            [new Triangle(0, 1, 2), new Triangle(0, 2, 3)]));

        var bvh = Bvh.Build(SceneGeometry.Build(world));

        foreach (var x in new[] { 0f, 2f })
        {
            var ray = new Ray(new Vector3(x, 5f, 0.3f), -Vector3.UnitY);

            Assert.NotNull(ScenePicker.Pick(world, ray));

            Assert.True(bvh.Intersect(ray, out var hit), $"missed the edge at x = {x}");
            Assert.Equal(5f, hit.Distance, 4);
            Assert.True(bvh.IsOccluded(ray, 10f));
        }
    }

    [Fact]
    public void Build_HandlesAnEmptyWorld()
    {
        var bvh = Bvh.Build(SceneGeometry.Build(new SimpleWorld()));

        Assert.Equal(0, bvh.Geometry.TriangleCount);
        Assert.False(bvh.Intersect(new Ray(Vector3.Zero, Vector3.UnitZ), out _));
        Assert.False(bvh.IsOccluded(new Ray(Vector3.Zero, Vector3.UnitZ), 1000f));
    }

    [Fact]
    public void Build_HandlesCoincidentGeometry()
    {
        var world = new SimpleWorld();

        for (var i = 0; i < 40; i++)
        {
            world.Meshes.Add(new Mesh(
                [new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0)],
                [new Triangle(0, 1, 2)]));
        }

        var bvh = Bvh.Build(SceneGeometry.Build(world));

        Assert.Equal(40, bvh.Geometry.TriangleCount);
        Assert.True(bvh.Intersect(new Ray(new Vector3(0.2f, 0.2f, 5f), -Vector3.UnitZ), out _));
    }

    [Fact]
    public void SceneGeometry_SkipsWhatTheRendererWouldNotDraw()
    {
        var world = new SimpleWorld();

        world.Meshes.Add(new Cube());
        world.Meshes.Add(new Cube { Visible = false });
        world.Meshes.Add(new Cube { Opacity = 0f });

        world.Meshes.Add(new Cube { Opacity = 0.5f });

        var geometry = SceneGeometry.Build(world);

        Assert.Equal(2 * new Cube().Triangles.Length, geometry.TriangleCount);
    }

    [Fact]
    public void SceneGeometry_PutsTrianglesInWorldSpace()
    {
        var world = new SimpleWorld();
        world.Meshes.Add(new Cube
        {
            Position = new Vector3(10f, 0f, 0f),
            Scale = new Vector3(2f, 2f, 2f),
        });

        var geometry = SceneGeometry.Build(world);

        for (var t = 0; t < geometry.TriangleCount; t++)
        {
            var (a, _, _) = geometry.Corners(t);

            Assert.True(a.X is >= 7.9f and <= 12.1f, $"{a}");
        }
    }

    [Fact]
    public void Stamp_ChangesWhenSomethingMoves()
    {
        var world = new SimpleWorld();
        var mesh = new Cube();
        world.Meshes.Add(mesh);

        var before = SceneGeometry.Stamp(world);

        Assert.Equal(before, SceneGeometry.Stamp(world));

        mesh.Position = new Vector3(1f, 0f, 0f);
        Assert.NotEqual(before, SceneGeometry.Stamp(world));

        mesh.Position = Vector3.Zero;
        Assert.Equal(before, SceneGeometry.Stamp(world));

        mesh.Visible = false;
        Assert.NotEqual(before, SceneGeometry.Stamp(world));
    }

    /// <summary>A pose can move the middle of a skinned mesh and leave its first and last vertex be.</summary>
    [Fact]
    public void Stamp_ChangesWhenAnInnerVertexMoves()
    {
        var mesh = new Mesh(
            [Vector3.Zero, Vector3.UnitX, Vector3.UnitY],
            [new Triangle(0, 1, 2)]);

        var world = new SimpleWorld { Meshes = [mesh] };

        var before = SceneGeometry.Stamp(world);

        mesh.Vertices[1] = new Vector3(3f, 0f, 0f);

        Assert.NotEqual(before, SceneGeometry.Stamp(world));
    }

    /// <summary>The geometry holds on to its meshes, so an equal mesh in one's place is still a change.</summary>
    [Fact]
    public void Stamp_ChangesWhenAMeshIsReplacedByAnEqualOne()
    {
        var world = new SimpleWorld { Meshes = [new Cube()] };

        var before = SceneGeometry.Stamp(world);

        world.Meshes[0] = new Cube();

        Assert.NotEqual(before, SceneGeometry.Stamp(world));
    }
}
