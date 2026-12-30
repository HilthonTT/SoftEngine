using SoftEngine.Core.Diagnostics;
using SoftEngine.Core.Geometry;
using SoftEngine.Core.Modeling;
using SoftEngine.Core.Modeling.Modifiers;
using SoftEngine.Core.Scenes;
using SoftEngine.Core.Scenes.Lights;
using System.Numerics;

namespace SoftEngine.WinForms.Demos;

/// <summary>
/// A chess set made with the editor's own tools. Every piece keeps its cage and a subdivision
/// modifier, so Tab opens it the way it was modelled.
/// </summary>
internal static class ChessDemo
{
    /// <summary>The Italian Game: both sides have a knight and a bishop out.</summary>
    private const string Position = "r1bqk1nr/pppp1ppp/2n5/2b1p3/2B1P3/5N2/PPPP1PPP/RNBQK2R";

    private const int Sides = 12;

    public static WorldSetup Build(IProgress<float>? progress)
    {
        var world = new SimpleWorld();

        world.Lights.Add(new DirectionalLight { Direction = new Vector3(-0.55f, -0.8f, -0.45f), Color = new ColorRGB(255, 242, 222) });
        world.Lights.Add(new DirectionalLight { Direction = new Vector3(0.8f, -0.4f, -0.3f), Color = new ColorRGB(150, 185, 255), Intensity = 0.35f });

        var white = DemoShapes.Surface(new ColorRGB(232, 214, 180), roughness: 0.32f);
        var black = DemoShapes.Surface(new ColorRGB(70, 44, 34), roughness: 0.28f);

        var made = new Dictionary<char, Mesh>();
        var rank = 8;

        foreach (var row in Position.Split('/'))
        {
            var file = 0;

            foreach (var symbol in row)
            {
                if (char.IsDigit(symbol))
                {
                    file += symbol - '0';
                    continue;
                }

                if (!made.TryGetValue(symbol, out var pattern))
                {
                    var isWhite = char.IsUpper(symbol);
                    pattern = Piece(char.ToLowerInvariant(symbol), isWhite ? white : black);
                    pattern.Name = $"{(isWhite ? "White" : "Black")} {NameOf(symbol)}";
                    made.Add(symbol, pattern);
                }

                // Copies share their geometry and material until one of them is edited.
                var piece = pattern.Duplicate();
                piece.Position = new Vector3(file - 3.5f, 0f, 4.5f - rank);
                piece.Rotation = new Core.Math.Rotation3D(0f, char.IsUpper(symbol) ? MathF.PI / 2f : -MathF.PI / 2f, 0f);
                world.Meshes.Add(piece);

                file++;
            }

            rank--;
            progress?.Report((8 - rank) / 8f);
        }

        AddBoard(world);

        return WorldSetup.LookingAt(world, new Vector3(0f, -0.8f, 0f), distance: 14f, yawDegrees: -28f, pitchDegrees: 27f);
    }

    private static string NameOf(char symbol) => char.ToLowerInvariant(symbol) switch
    {
        'p' => "pawn",
        'r' => "rook",
        'n' => "knight",
        'b' => "bishop",
        'q' => "queen",
        _ => "king",
    };

    private static void AddBoard(SimpleWorld world)
    {
        const float thickness = 0.12f;

        EditMesh Squares(int parity) => DemoShapes.Join(
        [
            .. from x in Enumerable.Range(0, 8)
               from z in Enumerable.Range(0, 8)
               where (x + z) % 2 == parity
               select MeshShapes.Block(new Vector3(x - 3.5f, -thickness / 2f, z - 3.5f), new Vector3(1f, thickness, 1f)),
        ]);

        // The square at the near right corner is a light one.
        var light = DemoShapes.ToMesh(Squares(0), DemoShapes.Surface(new ColorRGB(214, 180, 132), 0.4f));
        light.Name = "Light squares";
        world.Meshes.Add(light);

        var dark = DemoShapes.ToMesh(Squares(1), DemoShapes.Surface(new ColorRGB(112, 68, 42), 0.4f));
        dark.Name = "Dark squares";
        world.Meshes.Add(dark);

        var block = MeshShapes.Block(new Vector3(0f, -0.3f, 0f), new Vector3(9.2f, 0.44f, 9.2f));
        var frame = new Mesh([], [], []);
        frame.SetModel(new MeshModel(MeshOperators.Recolor(block, new ColorRGB(66, 40, 28)), [new BevelModifier(0.08f)]));
        frame.Material = DemoShapes.Surface(new ColorRGB(66, 40, 28), 0.35f);
        frame.Name = "Board";
        world.Meshes.Add(frame);

        world.Meshes.Add(DemoShapes.Block(
            "Table", new Vector3(0f, -0.72f, 0f), new Vector3(26f, 0.4f, 26f), DemoShapes.Surface(new ColorRGB(92, 104, 112), 0.8f)));
    }

    private static Mesh Piece(char kind, Material material)
    {
        var cage = kind switch
        {
            'p' => Pawn(),
            'r' => Rook(),
            'n' => Knight(),
            'b' => Bishop(),
            'q' => Queen(),
            _ => King(),
        };

        cage = MeshOperators.SetSmooth(cage, MeshSelection.All(cage, SelectMode.Face), true)?.Mesh ?? cage;

        var mesh = new Mesh([], [], []) { Material = material };
        mesh.SetModel(new MeshModel(MeshOperators.Recolor(cage, material.Diffuse), [new SubdivisionModifier(1)]));

        return mesh;
    }

    /// <summary>The foot every piece stands on. Two rings close together keep an edge crisp when smoothed.</summary>
    private static (float Radius, float Y)[] Foot(float radius) =>
    [
        (radius * 0.96f, 0f), (radius, 0.03f), (radius, 0.12f), (radius * 0.9f, 0.16f), (radius * 0.86f, 0.22f), (radius * 0.62f, 0.27f),
    ];

    private static EditMesh Pawn() => MeshShapes.Lathe(
    [
        .. Foot(0.32f),
        (0.14f, 0.42f), (0.11f, 0.60f), (0.20f, 0.64f), (0.20f, 0.68f), (0.10f, 0.71f),
        (0.18f, 0.78f), (0.20f, 0.89f), (0.15f, 1.00f), (0.05f, 1.06f),
    ], Sides);

    private static EditMesh Rook()
    {
        var tower = MeshShapes.Lathe(
        [
            .. Foot(0.36f),
            (0.22f, 0.40f), (0.19f, 0.76f), (0.29f, 0.84f), (0.30f, 0.88f), (0.30f, 1.00f), (0.29f, 1.02f), (0.20f, 1.02f), (0.19f, 1.00f), (0.18f, 0.92f),
        ], Sides);

        // The battlements: every other face of the rim, extruded.
        var rim = Enumerable.Range(0, tower.Faces.Length).Where(face =>
            tower.FaceNormal(face).Y > 0.95f && MathF.Abs(tower.FaceCenter(face).Y - 1.02f) < 1e-3f).ToList();

        return Raise(tower, rim.Where((_, i) => i % 2 == 0), new Vector3(0f, 0.15f, 0f));
    }

    private static EditMesh Bishop() => MeshShapes.Lathe(
    [
        .. Foot(0.35f),
        (0.16f, 0.45f), (0.12f, 0.80f), (0.22f, 0.85f), (0.22f, 0.89f), (0.11f, 0.93f),
        (0.19f, 1.03f), (0.20f, 1.14f), (0.13f, 1.30f), (0.05f, 1.38f), (0.05f, 1.40f), (0.08f, 1.44f), (0.07f, 1.50f), (0.02f, 1.53f),
    ], Sides);

    private static EditMesh Queen()
    {
        var body = MeshShapes.Lathe(
        [
            .. Foot(0.39f),
            (0.19f, 0.48f), (0.13f, 1.00f), (0.25f, 1.06f), (0.25f, 1.10f), (0.14f, 1.15f),
            (0.20f, 1.35f), (0.28f, 1.50f), (0.27f, 1.52f), (0.19f, 1.51f), (0.13f, 1.56f), (0.04f, 1.60f),
        ], Sides);

        var rim = Enumerable.Range(0, body.Faces.Length).Where(face =>
            MathF.Abs(body.FaceCenter(face).Y - 1.515f) < 6e-3f).ToList();

        var crown = Raise(body, rim.Where((_, i) => i % 2 == 0), new Vector3(0f, 0.11f, 0f));

        return DemoShapes.Join(crown, Ball(new Vector3(0f, 1.66f, 0f), 0.075f));
    }

    private static EditMesh King()
    {
        var body = MeshShapes.Lathe(
        [
            .. Foot(0.40f),
            (0.20f, 0.50f), (0.14f, 1.08f), (0.26f, 1.14f), (0.26f, 1.18f), (0.15f, 1.23f),
            (0.20f, 1.42f), (0.27f, 1.58f), (0.26f, 1.61f), (0.14f, 1.66f), (0.05f, 1.68f),
        ], Sides);

        // The cross: an upright cut twice, with its middle pulled out to both sides.
        var upright = MeshShapes.Skin([.. new[] { 1.64f, 1.67f, 1.76f, 1.84f, 1.92f, 1.95f }.Select(y => new Vector3[]
        {
            new(0.045f, y, -0.045f), new(0.045f, y, 0.045f), new(-0.045f, y, 0.045f), new(-0.045f, y, -0.045f),
        })]);

        bool IsMiddle(int face) => MathF.Abs(upright.FaceCenter(face).Y - 1.80f) < 1e-3f;

        var arms = Raise(upright, Faces(upright, face => IsMiddle(face) && upright.FaceNormal(face).Z > 0.9f), new Vector3(0f, 0f, 0.1f));
        arms = Raise(arms, Faces(arms, face =>
            MathF.Abs(arms.FaceCenter(face).Y - 1.80f) < 1e-3f && arms.FaceNormal(face).Z < -0.9f), new Vector3(0f, 0f, -0.1f));

        return DemoShapes.Join(body, arms);
    }

    /// <summary>
    /// A foot, and a neck and head skinned over cross-sections that turn from straight up to down
    /// the nose. Looks along +X.
    /// </summary>
    private static EditMesh Knight()
    {
        // Where each section is, which way it is heading, and its reach front to back and sideways.
        (float X, float Y, float Heading, float Reach, float Width)[] sections =
        [
            (0.00f, 0.25f, 90f, 0.25f, 0.22f),
            (0.00f, 0.33f, 90f, 0.24f, 0.20f),
            (-0.05f, 0.62f, 95f, 0.25f, 0.16f),
            (-0.05f, 0.88f, 80f, 0.23f, 0.13f),
            (0.00f, 1.08f, 58f, 0.22f, 0.13f),
            (0.11f, 1.13f, 5f, 0.23f, 0.15f),
            (0.25f, 1.05f, -34f, 0.18f, 0.13f),
            (0.38f, 0.95f, -40f, 0.11f, 0.09f),
            (0.50f, 0.85f, -42f, 0.12f, 0.10f),
            (0.55f, 0.80f, -44f, 0.10f, 0.085f),
        ];

        var head = MeshShapes.Skin([.. sections.Select(section =>
        {
            var (sin, cos) = MathF.SinCos(section.Heading * MathF.PI / 180f);

            return Enumerable.Range(0, 8).Select(corner =>
            {
                var (across, along) = MathF.SinCos(MathF.Tau * (corner + 0.5f) / 8f);
                var reach = section.Reach * along;

                return new Vector3(section.X + sin * reach, section.Y - cos * reach, section.Width * across);
            }).ToArray();
        })]);

        // The mane: what faces backward, inset and pulled out into a ridge.
        var mane = Faces(head, face =>
        {
            var normal = head.FaceNormal(face);
            var center = head.FaceCenter(face);
            return MathF.Abs(normal.Z) < 0.35f && center.Y > 0.4f && center.X < 0.02f && normal.X < -0.3f;
        });

        var inset = MeshOperators.Inset(head, MeshSelection.OfFaces(head, mane), 0.03f);
        var maned = inset is null ? head : Raise(inset.Mesh, inset.Selection.Faces, new Vector3(-0.07f, 0.03f, 0f));

        EditMesh Ear(float z) => MeshShapes.Skin(
        [
            [new(0.10f, 1.20f, z - 0.045f), new(0.10f, 1.20f, z + 0.045f), new(-0.03f, 1.20f, z + 0.045f), new(-0.03f, 1.20f, z - 0.045f)],
            [new(0.09f, 1.34f, z - 0.04f), new(0.09f, 1.34f, z + 0.04f), new(-0.02f, 1.34f, z + 0.03f), new(-0.02f, 1.34f, z - 0.03f)],
            [new(0.05f, 1.43f, z - 0.01f), new(0.05f, 1.43f, z + 0.01f), new(0.03f, 1.43f, z + 0.01f), new(0.03f, 1.43f, z - 0.01f)],
        ]);

        return DemoShapes.Join(MeshShapes.Lathe([.. Foot(0.36f), (0.2f, 0.30f)], Sides), maned, Ear(0.075f), Ear(-0.075f));
    }

    private static EditMesh Ball(Vector3 center, float radius)
    {
        var ball = MeshShapes.Lathe([(0.4f, -0.92f), (0.9f, -0.45f), (1.05f, 0f), (0.9f, 0.45f), (0.4f, 0.92f)], 8);
        return ball.WithVertices([.. ball.Vertices.Select(at => center + at * radius)]);
    }

    private static List<int> Faces(EditMesh mesh, Func<int, bool> chosen) =>
        [.. Enumerable.Range(0, mesh.Faces.Length).Where(chosen)];

    /// <summary>Extrudes faces and moves what came out, as E and a drag do.</summary>
    private static EditMesh Raise(EditMesh mesh, IEnumerable<int> faces, Vector3 by)
    {
        if (MeshOperators.Extrude(mesh, MeshSelection.OfFaces(mesh, faces)) is not { } edit)
        {
            return mesh;
        }

        var vertices = edit.Mesh.Vertices.ToArray();

        foreach (var vertex in edit.Selection.Vertices)
        {
            vertices[vertex] += by;
        }

        return edit.Mesh.WithVertices(vertices);
    }
}
