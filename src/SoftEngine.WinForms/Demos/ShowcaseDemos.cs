using SoftEngine.Core.Diagnostics;
using SoftEngine.Core.Geometry;
using SoftEngine.Core.Geometry.Primitives;
using SoftEngine.Core.Math;
using SoftEngine.Core.Scenes;
using SoftEngine.Core.Scenes.Lights;
using SoftEngine.Core.Textures;
using System.Numerics;

namespace SoftEngine.WinForms.Demos;

internal static class ShowcaseDemos
{
    private static Quaternion Tilt(float degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitX, degrees * MathF.PI / 180f);

    public static WorldSetup Primitives(IProgress<float>? progress)
    {
        var world = new SimpleWorld();

        world.Lights.Add(new DirectionalLight { Direction = new Vector3(-0.4f, -0.8f, -0.6f) });

        var checker = Texture.Checkerboard(256, 8, new ColorRGB(225, 225, 230), new ColorRGB(98, 88, 158));

        world.Meshes.Add(new PlaneMesh(48f, 48f, 8, 8, uvScale: 12f)
        {
            Name = "Floor",
            Position = new Vector3(0, -3f, 0),
            Texture = checker,
        });

        world.Meshes.Add(new UvSphere(1.6f, 48, 24) { Name = "UV sphere", Position = new Vector3(-8.4f, -1.4f, 0), Texture = checker });
        world.Meshes.Add(new Cylinder(1.3f, 3.2f, 48) { Name = "Cylinder", Position = new Vector3(-4.2f, -1.4f, 0), Texture = checker });
        world.Meshes.Add(new Cone(1.5f, 3.2f, 48) { Name = "Cone", Position = new Vector3(0f, -1.4f, 0), Texture = checker });
        world.Meshes.Add(new Torus(1.5f, 0.5f, 48, 24)
        {
            Name = "Torus",
            Position = new Vector3(4.4f, -1f, 0),
            Rotation = new Rotation3D(70, 0, 0).ToRad(),
            Texture = checker,
        });
        world.Meshes.Add(new Box(2.5f, 2.5f, 2.5f)
        {
            Name = "Cube",
            Position = new Vector3(8.6f, -1.75f, 0),
            Rotation = new Rotation3D(0, -35, 0).ToRad(),
            Texture = checker,
        });

        return new WorldSetup(world, new Vector3(0, 1f, -20f), null) { CameraRotation = Tilt(12f) };
    }

    public static WorldSetup Transparency(IProgress<float>? progress)
    {
        var world = new SimpleWorld();

        world.Lights.Add(new DirectionalLight { Direction = new Vector3(-0.4f, -0.7f, -1f) });

        var floor = DemoShapes.Block("Floor", new Vector3(0, -3.5f, 0), new Vector3(14, 0.5f, 14), DemoShapes.Surface(ColorRGB.Gray));
        world.Meshes.Add(floor);

        var solid = new IcoSphere(4) { Position = new Vector3(0, 0, 2.5f), Scale = new Vector3(1.5f, 1.5f, 1.5f) };
        solid.Wear(DemoShapes.Surface(new ColorRGB(220, 60, 50), 0.35f));
        world.Meshes.Add(solid);

        var glass = new IcoSphere(4) { Position = new Vector3(-1.8f, 0, 0), Scale = new Vector3(2, 2, 2), Opacity = 0.55f };
        glass.Wear(DemoShapes.Surface(new ColorRGB(70, 200, 120), 0.35f));
        world.Meshes.Add(glass);

        var mist = new IcoSphere(4) { Position = new Vector3(1.8f, 0, -1f), Scale = new Vector3(2, 2, 2), Opacity = 0.35f };
        mist.Wear(DemoShapes.Surface(new ColorRGB(80, 140, 255), 0.35f));
        world.Meshes.Add(mist);

        return new WorldSetup(world, new Vector3(0, 0, -12), null);
    }

    public static WorldSetup Shadows(IProgress<float>? progress)
    {
        var world = new SimpleWorld();

        world.Lights.Add(new DirectionalLight { Direction = new Vector3(-0.55f, -1f, -0.3f) });

        var ground = DemoShapes.Block("Ground", new Vector3(0, -4f, 0), new Vector3(26, 0.5f, 26), DemoShapes.Surface(new ColorRGB(190, 188, 182)));
        world.Meshes.Add(ground);

        var pillar = DemoShapes.Block("Pillar", new Vector3(-5.5f, -1.2f, -1f), new Vector3(1.4f, 5f, 1.4f), DemoShapes.Surface(new ColorRGB(150, 120, 90)));
        world.Meshes.Add(pillar);

        var beam = new Box
        {
            Name = "Beam",
            Position = new Vector3(1f, 3f, -1f),
            Scale = new Vector3(9f, 0.5f, 0.6f),
            Rotation = new Rotation3D(0, 0, 10).ToRad(),
        };
        beam.Wear(DemoShapes.Surface(new ColorRGB(150, 120, 90), 0.35f));
        world.Meshes.Add(beam);

        var ball = new IcoSphere(4) { Position = new Vector3(2f, 0.2f, 3f), Scale = new Vector3(1.8f, 1.8f, 1.8f) };
        ball.Wear(DemoShapes.Surface(new ColorRGB(200, 70, 60), 0.35f));
        world.Meshes.Add(ball);

        var small = new IcoSphere(4) { Position = new Vector3(-2f, -0.8f, 1.5f) };
        small.Wear(DemoShapes.Surface(new ColorRGB(70, 150, 210), 0.35f));
        world.Meshes.Add(small);

        return new WorldSetup(world, new Vector3(0, 0, -24), null) { CameraRotation = Tilt(10f) };
    }

    public static WorldSetup CascadedShadows(IProgress<float>? progress)
    {
        var world = new SimpleWorld();

        world.Lights.Add(new DirectionalLight { Direction = new Vector3(-0.35f, -1f, -0.15f) });

        world.Meshes.Add(ColoredBox(
            new Vector3(0, -6f, -150f),
            new Vector3(60f, 1f, 340f),
            new ColorRGB(190, 188, 182)));

        var column = DemoShapes.ToMesh(DemoShapes.Column(), DemoShapes.Surface(new ColorRGB(196, 172, 140)));
        var beam = DemoShapes.ToMesh(DemoShapes.Beam(), DemoShapes.Surface(new ColorRGB(178, 148, 116)));

        for (var i = 0; i < 24; i++)
        {
            var z = -8f - i * 13f;

            Stand(column, "Column", new Vector3(-9f, -1.5f, z), new Vector3(2.4f, 8f, 2.4f));
            Stand(column, "Column", new Vector3(9f, -1.5f, z), new Vector3(2.4f, 8f, 2.4f));
            Stand(beam, "Beam", new Vector3(0f, 3f, z), new Vector3(22f, 1f, 1.6f));
        }

        void Stand(Mesh pattern, string name, Vector3 position, Vector3 size)
        {
            var mesh = pattern.Duplicate();
            mesh.Name = name;
            mesh.Position = position;
            mesh.Scale = size;
            world.Meshes.Add(mesh);
        }

        return new WorldSetup(world, new Vector3(0, -1f, 16f), null);
    }

    public static WorldSetup NormalMapping(IProgress<float>? progress)
    {
        var world = new SimpleWorld();

        world.Lights.Add(new DirectionalLight { Direction = new Vector3(-0.4f, -0.35f, -1f) });

        var albedo = Texture.Checkerboard(256, 8, new ColorRGB(210, 205, 195), new ColorRGB(150, 145, 138));
        var normals = NormalMapBuilder.FromHeight(Texture.Bumps(256, 8), 3f);

        var bumpy = new TexturedCube
        {
            Position = new Vector3(-1.2f, 0, 0),
            Scale = new Vector3(18, 18, 18),
            Rotation = new Rotation3D(20, 30, 0).ToRad(),
        };
        bumpy.Material.DiffuseMap = albedo;
        bumpy.Material.NormalMap = normals;
        bumpy.Material.SpecularStrength = 0.5f;
        world.Meshes.Add(bumpy);

        var flat = new TexturedCube
        {
            Position = new Vector3(24f, 0, 0),
            Scale = new Vector3(18, 18, 18),
            Rotation = new Rotation3D(20, 30, 0).ToRad(),
        };
        flat.Material.DiffuseMap = albedo;
        flat.Material.SpecularStrength = 0.5f;
        world.Meshes.Add(flat);

        return new WorldSetup(world, new Vector3(-11f, 0, -70), null);
    }

    public static WorldSetup PbrSpheres(IProgress<float>? progress)
    {
        const int columns = 6;
        const int rows = 3;
        const float spacing = 2.6f;

        var world = new SimpleWorld();

        var albedo = new ColorRGB(222, 180, 140);

        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                var sphere = new IcoSphere(4)
                {
                    Position = new Vector3(
                        (column - (columns - 1) / 2f) * spacing,
                        (row - (rows - 1) / 2f) * spacing,
                        0f),
                };

                sphere.Name = "Sphere";
                sphere.Wear(DemoShapes.Surface(albedo));
                sphere.Material.Metallic = row / (float)(rows - 1);

                sphere.Material.Roughness = 0.06f + 0.94f * column / (columns - 1f);

                world.Meshes.Add(sphere);
            }
        }

        // Travelling away from the camera, so the sun is over the viewer's shoulder and every
        // sphere shows its highlight: lit from behind, the grid is eighteen dark silhouettes.
        world.Lights.Add(new DirectionalLight
        {
            Direction = new Vector3(-0.4f, -0.5f, -1f),
            Color = new ColorRGB(255, 244, 224),
        });
        world.Lights.Add(new PointLight
        {
            Position = new Vector3(-14f, 6f, -14f),
            Color = new ColorRGB(150, 185, 255),
            Intensity = 0.5f,
        });

        return new WorldSetup(world, new Vector3(0, 0, -24f), null);
    }

    /// <summary>
    /// Three coloured blocks on a polished floor — the scene screen-space reflections are for:
    /// a glossy surface that reflects the local geometry, each block in its own colour, over the
    /// sky the environment reflection already supplies.
    /// </summary>
    public static WorldSetup Reflections(IProgress<float>? progress)
    {
        var world = new SimpleWorld();

        world.Lights.Add(new DirectionalLight
        {
            Direction = new Vector3(-0.45f, -0.8f, -0.5f),
            Color = new ColorRGB(255, 246, 232),
        });

        var floor = ColoredBox(new Vector3(0, -2.5f, 0), new Vector3(30f, 0.5f, 30f), new ColorRGB(70, 82, 104));
        floor.Name = "Floor";
        floor.Material.Diffuse = new ColorRGB(70, 82, 104);
        floor.Material.Roughness = 0.08f;
        floor.Material.Metallic = 0.35f;
        world.Meshes.Add(floor);

        (Vector3 Position, float Size, float Turn, ColorRGB Color)[] blocks =
        [
            (new Vector3(-4.5f, -0.6f, 1.5f), 3.2f, 20f, new ColorRGB(200, 50, 50)),
            (new Vector3(0.5f, -1.0f, 0f), 2.4f, -15f, new ColorRGB(50, 170, 80)),
            (new Vector3(5f, -0.3f, 2.5f), 3.8f, 35f, new ColorRGB(50, 90, 210)),
        ];

        foreach (var (position, size, turn, color) in blocks)
        {
            var block = ColoredBox(position, new Vector3(size), color);
            block.Rotation = new Rotation3D(0, turn, 0).ToRad();
            block.Material.Diffuse = color;
            block.Material.Roughness = 0.45f;
            world.Meshes.Add(block);
        }

        return new WorldSetup(world, new Vector3(0, 0.6f, -20f), null) { CameraRotation = Tilt(9f) };
    }

    private static Mesh ColoredBox(Vector3 position, Vector3 scale, ColorRGB color) =>
        DemoShapes.Block("Block", position, scale, DemoShapes.Surface(color));
}
