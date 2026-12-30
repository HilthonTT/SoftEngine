using SoftEngine.Core.Diagnostics;
using SoftEngine.Core.Math;
using SoftEngine.Core.Modeling;
using SoftEngine.Core.Scenes.Graph;
using SoftEngine.Core.Textures;
using System.Numerics;

namespace SoftEngine.Core.Geometry;

public class Mesh : IMesh
{
    private float _boundingRadius;

    public Mesh(
        Vector3[] vertices,
        Triangle[] triangleIndices,
        Vector3[]? vertexNormals = null,
        ColorRGB[]? triangleColors = null)
    {
        Vertices = vertices;
        Triangles = triangleIndices;

        NormVertices = vertexNormals is null ? [.. this.CalculateVertexNormals()] : vertexNormals;
        TriangleColors = triangleColors ?? [.. Enumerable.Repeat(ColorRGB.Gray, Triangles.Length)];

        _boundingRadius = RadiusOf(vertices);

        Scale = Vector3.One;

        Rotation = new Rotation3D(0, 0, 0);
    }

    public Rotation3D Rotation { get; set; }

    public Vector3 Position { get; set; }

    public SceneNode? Parent { get; set; }

    public Vector3 Scale { get; set; }

    public ColorRGB[] TriangleColors { get; private set; }

    public Triangle[] Triangles { get; private set; }

    public Vector3[] Vertices { get; private set; }

    public Vector3[] NormVertices { get; private set; }

    public bool Visible { get; set; } = true;

    public float Opacity { get; set; } = 1f;

    public Vector2[]? TexCoords { get; set; }

    public Material Material { get; set; } = new();

    public Texture? Texture
    {
        get => Material.DiffuseMap;
        set => Material.DiffuseMap = value;
    }

    public Vector4[]? Tangents { get; set; }

    public virtual float BoundingRadius => _boundingRadius;

    public virtual void EnsureTangents()
    {
        if (Tangents is not null || TexCoords is null)
        {
            return;
        }

        Tangents = TangentBuilder.Build(Vertices, NormVertices, TexCoords, Triangles);
    }

    /// <summary>What a person called it; null for a name made from what it is.</summary>
    public string? Name { get; set; }

    /// <summary>The polygons and modifiers this was built from, once it has been modelled on.</summary>
    public MeshModel? Model { get; private set; }

    /// <summary>Whether its geometry may be replaced. A skin's is tied to its skeleton vertex by vertex.</summary>
    public virtual bool IsEditable => true;

    /// <summary>Rebuilds what is drawn from a model.</summary>
    public void SetModel(MeshModel model)
    {
        ArgumentNullException.ThrowIfNull(model, nameof(model));

        Geometry = EditMeshConverter.ToGeometry(model.Evaluate()) with { Model = model };
    }

    /// <summary>
    /// Everything drawn, as one value. Setting it swaps the arrays rather than writing into them:
    /// duplicates and the built-in shapes share theirs.
    /// </summary>
    public MeshGeometry Geometry
    {
        get => new(Vertices, Triangles, NormVertices, TriangleColors, TexCoords, Tangents, Model);

        set
        {
            ArgumentNullException.ThrowIfNull(value, nameof(value));

            if (!IsEditable)
            {
                throw new InvalidOperationException("This mesh's geometry is tied to its skeleton.");
            }

            Vertices = value.Vertices;
            Triangles = value.Triangles;
            NormVertices = value.Normals;
            TriangleColors = value.TriangleColors;
            TexCoords = value.TexCoords;
            Tangents = value.Tangents;
            Model = value.Model;

            _boundingRadius = RadiusOf(Vertices);
        }
    }

    private static float RadiusOf(Vector3[] vertices)
    {
        var furthest = 0f;

        foreach (var vertex in vertices)
        {
            furthest = MathF.Max(furthest, vertex.LengthSquared());
        }

        return MathF.Sqrt(furthest);
    }
}
