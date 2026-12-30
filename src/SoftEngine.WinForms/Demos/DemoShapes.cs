using SoftEngine.Core.Diagnostics;
using SoftEngine.Core.Geometry;
using SoftEngine.Core.Geometry.Primitives;
using SoftEngine.Core.Modeling;
using System.Numerics;

namespace SoftEngine.WinForms.Demos;

/// <summary>The models the bundled scenes are built from, and what they are made of.</summary>
internal static class DemoShapes
{
    public static Material Surface(ColorRGB color, float roughness = 0.7f, float metallic = 0f) =>
        new() { Diffuse = color, Roughness = roughness, Metallic = metallic };

    /// <summary>
    /// Gives a mesh a material and colours its triangles to match: the solid shading modes read the
    /// triangles, the others the material.
    /// </summary>
    public static T Wear<T>(this T mesh, Material material)
        where T : Mesh
    {
        mesh.Material = material;

        var colors = new ColorRGB[mesh.Triangles.Length];
        Array.Fill(colors, material.Diffuse);
        mesh.Geometry = mesh.Geometry with { TriangleColors = colors };

        return mesh;
    }

    public static Mesh Block(string name, Vector3 position, Vector3 size, Material material) =>
        new Box { Name = name, Position = position, Scale = size }.Wear(material);

    public static Mesh ToMesh(EditMesh shape, Material material)
    {
        var geometry = EditMeshConverter.ToGeometry(MeshOperators.Recolor(shape, material.Diffuse));

        return new Mesh(geometry.Vertices, geometry.Triangles, geometry.Normals, geometry.TriangleColors) { Material = material };
    }

    public static EditMesh Join(params EditMesh[] parts) =>
        parts.Aggregate(EditMesh.Empty, (all, part) => MeshOperators.Append(all, part, Matrix4x4.Identity, SelectMode.Face).Mesh);

    /// <summary>A turned column in a unit cube, so that its scale is its size.</summary>
    public static EditMesh Column()
    {
        var shaft = MeshShapes.Lathe(
        [
            (0.46f, -0.44f), (0.46f, -0.41f), (0.38f, -0.39f), (0.36f, -0.36f),
            (0.34f, 0f), (0.30f, 0.37f), (0.36f, 0.38f), (0.36f, 0.40f), (0.46f, 0.45f),
        ], 24);

        var smooth = MeshOperators.SetSmooth(shaft, MeshSelection.OfFaces(shaft, Enumerable.Range(3 * 24, 2 * 24)), true)!.Mesh;

        return Join(
            smooth,
            MeshShapes.Block(new Vector3(0f, -0.47f, 0f), new Vector3(1f, 0.06f, 1f)),
            MeshShapes.Block(new Vector3(0f, 0.475f, 0f), new Vector3(1f, 0.05f, 1f)));
    }

    /// <summary>A beam in a unit cube with its long edges taken off.</summary>
    public static EditMesh Beam()
    {
        static Vector3[] End(float x) =>
        [
            new(x, 0.5f, -0.4f), new(x, 0.5f, 0.4f), new(x, 0.38f, 0.5f), new(x, -0.38f, 0.5f),
            new(x, -0.5f, 0.4f), new(x, -0.5f, -0.4f), new(x, -0.38f, -0.5f), new(x, 0.38f, -0.5f),
        ];

        return MeshShapes.Skin([End(0.5f), End(-0.5f)]);
    }

    #region Town

    private const float HouseWidth = 1.1f;
    private const float HouseDepth = 1.4f;
    private const float Eaves = 1.5f;
    private const float Ridge = 2.4f;

    /// <summary>Gabled walls and a chimney, standing on the ground with the door toward +Z.</summary>
    public static EditMesh HouseWalls()
    {
        static Vector3[] Gable(float z) =>
        [
            new(0f, Ridge, z), new(HouseWidth, Eaves, z), new(HouseWidth, 0f, z), new(-HouseWidth, 0f, z), new(-HouseWidth, Eaves, z),
        ];

        return Join(
            MeshShapes.Skin([Gable(-HouseDepth), Gable(HouseDepth)]),
            MeshShapes.Block(new Vector3(0.55f, 2.3f, -0.6f), new Vector3(0.32f, 1.1f, 0.32f)));
    }

    public static EditMesh HouseRoof()
    {
        const float thickness = 0.12f;
        const float overhang = 0.18f;

        var slope = (Ridge - Eaves) / HouseWidth;
        var edge = HouseWidth + overhang;
        var low = Ridge - slope * edge;

        Vector3[] Right(float z) =>
            [new(0f, Ridge + thickness, z), new(edge, low + thickness, z), new(edge, low, z), new(0f, Ridge, z)];

        Vector3[] Left(float z) =>
            [new(0f, Ridge + thickness, z), new(0f, Ridge, z), new(-edge, low, z), new(-edge, low + thickness, z)];

        var end = HouseDepth + overhang;

        return Join(MeshShapes.Skin([Right(-end), Right(end)]), MeshShapes.Skin([Left(-end), Left(end)]));
    }

    /// <summary>The door and windows, a hair in front of the walls.</summary>
    public static EditMesh HouseOpenings()
    {
        const float proud = 0.02f;

        // On a wall facing (sin turn, 0, cos turn): across it, up it, and how far out it stands.
        static EditMesh Pane(float turn, float across, float bottom, float width, float height, float distance)
        {
            var facing = Matrix4x4.CreateRotationY(turn);

            Vector3 At(float x, float y) => Vector3.Transform(new Vector3(x, y, distance + proud), facing);

            return new EditMesh(
                [At(across - width / 2f, bottom), At(across + width / 2f, bottom), At(across + width / 2f, bottom + height), At(across - width / 2f, bottom + height)],
                [new EditFace([0, 1, 2, 3])]);
        }

        const float quarter = MathF.PI / 2f;

        return Join(
            Pane(0f, 0f, 0f, 0.5f, 0.95f, HouseDepth),
            Pane(0f, -0.68f, 0.5f, 0.4f, 0.5f, HouseDepth),
            Pane(0f, 0.68f, 0.5f, 0.4f, 0.5f, HouseDepth),
            Pane(0f, 0f, 1.45f, 0.4f, 0.45f, HouseDepth),
            Pane(2f * quarter, -0.5f, 0.5f, 0.45f, 0.5f, HouseDepth),
            Pane(2f * quarter, 0.5f, 0.5f, 0.45f, 0.5f, HouseDepth),
            Pane(quarter, -0.65f, 0.5f, 0.5f, 0.55f, HouseWidth),
            Pane(quarter, 0.65f, 0.5f, 0.5f, 0.55f, HouseWidth),
            Pane(-quarter, -0.65f, 0.5f, 0.5f, 0.55f, HouseWidth),
            Pane(-quarter, 0.65f, 0.5f, 0.5f, 0.55f, HouseWidth));
    }

    public static EditMesh TreeTrunk() => MeshShapes.Lathe([(0.13f, 0f), (0.09f, 0.8f)], 6);

    public static EditMesh TreeCrown() =>
        MeshShapes.Lathe([(0.55f, 0.6f), (0.3f, 1.25f), (0.45f, 1.25f), (0.2f, 1.85f), (0.32f, 1.85f), (0.02f, 2.6f)], 8);

    #endregion
}
