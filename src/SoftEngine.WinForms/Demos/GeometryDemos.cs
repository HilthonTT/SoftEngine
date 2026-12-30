using SoftEngine.Core.Diagnostics;
using SoftEngine.Core.Geometry;
using SoftEngine.Core.Geometry.Primitives;
using SoftEngine.Core.Math;
using SoftEngine.Core.Scenes;
using SoftEngine.Core.Scenes.Lights;
using System.Numerics;

namespace SoftEngine.WinForms.Demos;

internal static class GeometryDemos
{
    private static readonly ColorRGB[] _palette =
    [
        new(214, 92, 74), new(232, 170, 76), new(104, 168, 122), new(74, 136, 190), new(134, 104, 172), new(222, 214, 198),
    ];

    // Travelling away from the eye, which looks down -Z: from over the shoulder.
    private static DirectionalLight Sun() => new() { Direction = new Vector3(-0.5f, -0.8f, -0.6f), Color = new ColorRGB(255, 246, 232) };

    /// <summary>What File ▸ New opens: one plain cube, two units a side, to start modelling from.</summary>
    public static WorldSetup SingleCube(IProgress<float>? progress)
    {
        var world = new SimpleWorld();

        world.Meshes.Add(new Box(2f, 2f, 2f) { Name = "Cube" }.Wear(DemoShapes.Surface(new ColorRGB(204, 204, 204), 0.5f)));
        world.Lights.Add(Sun());

        return WorldSetup.LookingAt(world, Vector3.Zero, distance: 9f, yawDegrees: -35f, pitchDegrees: 25f);
    }

    public static WorldSetup BigCube(IProgress<float>? progress)
    {
        var world = new SimpleWorld();

        world.Meshes.Add(DemoShapes.Block("Cube", Vector3.Zero, new Vector3(100f), DemoShapes.Surface(_palette[3], 0.5f)));
        world.Lights.Add(Sun());

        return WorldSetup.LookingAt(world, Vector3.Zero, distance: 320f, yawDegrees: -35f, pitchDegrees: 25f);
    }

    public static WorldSetup TexturedCubeScene(IProgress<float>? progress)
    {
        var world = new SimpleWorld();

        world.Meshes.Add(new TexturedCube
        {
            Scale = new Vector3(20, 20, 20),
            Rotation = new Rotation3D(25, 35, 0).ToRad(),
        });
        world.Lights.Add(new DirectionalLight { Direction = new Vector3(-0.35f, -0.5f, -1f) });

        return new WorldSetup(world, DemoDefaults.CameraPosition, null);
    }

    public static WorldSetup LittleTown(IProgress<float>? progress) => BuildTown(6, distance: 48f, progress);

    public static WorldSetup Town(IProgress<float>? progress) => BuildTown(24, distance: 110f, progress);

    public static WorldSetup BigTown(IProgress<float>? progress) => BuildTown(100, distance: 260f, progress);

    /// <summary>Streets of houses, two lots deep between them. The bigger ones are there to be a lot to draw.</summary>
    private static WorldSetup BuildTown(int lots, float distance, IProgress<float>? progress)
    {
        const float lot = 4f;
        const float street = 2.6f;

        var world = new SimpleWorld();
        world.Lights.Add(Sun());

        // One of each: every house shares these, and the materials, with the others like it.
        var road = DemoShapes.Surface(new ColorRGB(92, 94, 98), 0.9f);
        var grass = DemoShapes.Surface(new ColorRGB(112, 142, 84), 0.95f);
        var openings = DemoShapes.ToMesh(DemoShapes.HouseOpenings(), DemoShapes.Surface(new ColorRGB(58, 72, 88), 0.15f));
        var trunk = DemoShapes.ToMesh(DemoShapes.TreeTrunk(), DemoShapes.Surface(new ColorRGB(104, 76, 54), 0.9f));

        Mesh[] walls = [.. new ColorRGB[] { new(236, 224, 200), new(222, 196, 160), new(206, 212, 214), new(228, 178, 150) }
            .Select(color => DemoShapes.ToMesh(DemoShapes.HouseWalls(), DemoShapes.Surface(color, 0.85f)))];

        Mesh[] roofs = [.. new ColorRGB[] { new(166, 74, 52), new(134, 62, 50), new(88, 92, 104), new(150, 102, 66) }
            .Select(color => DemoShapes.ToMesh(DemoShapes.HouseRoof(), DemoShapes.Surface(color, 0.8f)))];

        Mesh[] crowns = [.. new ColorRGB[] { new(66, 112, 64), new(88, 130, 66) }
            .Select(color => DemoShapes.ToMesh(DemoShapes.TreeCrown(), DemoShapes.Surface(color, 0.9f)))];

        // The same town every time, so a scene saved from it finds the meshes it left.
        var random = new Random(lots);
        var extent = At(lots - 1) + lot;

        world.Meshes.Add(DemoShapes.Block("Streets", new Vector3(0f, -0.3f, 0f), new Vector3(extent + 4f, 0.4f, extent + 4f), road));

        for (var x = 0; x < lots; x += 2)
        {
            for (var z = 0; z < lots; z += 2)
            {
                var center = new Vector3(At(x) + lot - extent / 2f, -0.05f, At(z) + lot - extent / 2f);
                world.Meshes.Add(DemoShapes.Block("Green", center, new Vector3(2f * lot, 0.1f, 2f * lot), grass));
            }
        }

        for (var x = 0; x < lots; x++)
        {
            for (var z = 0; z < lots; z++)
            {
                var at = new Vector3(At(x) + lot / 2f - extent / 2f, 0f, At(z) + lot / 2f - extent / 2f);

                if (random.Next(7) == 0)
                {
                    // A lot left green.
                    for (var tree = 0; tree < 3; tree++)
                    {
                        Tree(at + new Vector3(random.NextSingle() * 2.4f - 1.2f, 0f, random.NextSingle() * 2.4f - 1.2f));
                    }

                    continue;
                }

                // Doors toward the street: the near row of a block faces +Z and the far one -Z.
                var turn = z % 2 == 1 ? 0f : MathF.PI;
                var height = 0.9f + 0.5f * random.NextSingle();

                Place(walls[random.Next(walls.Length)], "House", at, turn, height);
                Place(roofs[random.Next(roofs.Length)], "Roof", at, turn, height);
                Place(openings, "Windows", at, turn, height);

                if (random.Next(2) == 0)
                {
                    Tree(at + new Vector3(1.65f, 0f, z % 2 == 1 ? 1.5f : -1.5f));
                }
            }

            progress?.Report((x + 1f) / lots);
        }

        return WorldSetup.LookingAt(world, new Vector3(0f, -distance * 0.08f, 0f), distance, yawDegrees: -32f, pitchDegrees: 30f);

        static float At(int index) => index * lot + index / 2 * street;

        void Tree(Vector3 at)
        {
            var height = 0.8f + 0.5f * random.NextSingle();
            Place(trunk, "Trunk", at, 0f, height);
            Place(crowns[random.Next(crowns.Length)], "Tree", at, 0f, height);
        }

        void Place(Mesh pattern, string name, Vector3 at, float turn, float height)
        {
            var mesh = pattern.Duplicate();
            mesh.Name = name;
            mesh.Position = at;
            mesh.Rotation = new Rotation3D(0f, turn, 0f);
            mesh.Scale = new Vector3(1f, height, 1f);
            world.Meshes.Add(mesh);
        }
    }

    public static WorldSetup Spheres(IProgress<float>? progress)
    {
        var world = new SimpleWorld();
        world.Lights.Add(Sun());

        int d = 5;
        int s = 2;

        for (int x = -d; x <= d; x += s)
        {
            for (int y = -d; y <= d; y += s)
            {
                for (int z = -d; z <= d; z += s)
                {
                    // Where it stands is its colour: across is red, up is green, toward you is blue.
                    static byte Shade(int at) => (byte)(70 + 165 * (at + 5) / 10);

                    world.Meshes.Add(new IcoSphere(3, 0.8f) { Name = "Sphere", Position = new Vector3(x, y, z) }
                        .Wear(DemoShapes.Surface(new ColorRGB(Shade(x), Shade(y), Shade(z)), 0.4f)));
                }
            }
            progress?.Report((x + d) / (2f * d));
        }

        return WorldSetup.LookingAt(world, Vector3.Zero, distance: 28f, yawDegrees: -30f, pitchDegrees: 22f);
    }

    public static WorldSetup Cubes(IProgress<float>? progress)
    {
        var world = new SimpleWorld();
        world.Lights.Add(Sun());

        var d = 20;
        var s = 2;

        // Seeded: a scene saved from this has to find the cubes as it left them.
        var r = new Random(1);

        Mesh[] patterns = [.. _palette.Select(color => new Box().Wear(DemoShapes.Surface(color, 0.5f)))];

        for (int x = -d; x <= d; x += s)
        {
            for (int y = -d; y <= d; y += s)
            {
                for (int z = -d; z <= d; z += s)
                {
                    var cube = patterns[r.Next(patterns.Length)].Duplicate();
                    cube.Name = "Cube";
                    cube.Position = new Vector3(x, y, z);
                    cube.Rotation = new Rotation3D(
                        r.Next(-90, 90),
                        r.Next(-90, 90),
                        r.Next(-90, 90)).ToRad();

                    world.Meshes.Add(cube);
                }
            }
            progress?.Report((x + d) / (2f * d));
        }

        return WorldSetup.LookingAt(world, new Vector3(0f, -4f, 0f), distance: 98f, yawDegrees: -30f, pitchDegrees: 22f);
    }
}
