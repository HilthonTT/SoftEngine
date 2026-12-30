using SoftEngine.Core.Diagnostics;
using SoftEngine.Core.Gizmos;
using SoftEngine.Core.Modeling;
using SoftEngine.Core.Modeling.Modifiers;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoftEngine.Core.Scenes.Serialization;

/// <summary>A mesh modelled in the editor, kept in the scene itself since no model file holds it.</summary>
public sealed class GeometryState
{
    /// <summary>Three numbers a vertex.</summary>
    [JsonConverter(typeof(CompactArrayConverter<float>))]
    public float[] Vertices { get; set; } = [];

    /// <summary>How many corners each face has.</summary>
    [JsonConverter(typeof(CompactArrayConverter<int>))]
    public int[] Faces { get; set; } = [];

    /// <summary>The vertex at each corner, face after face.</summary>
    [JsonConverter(typeof(CompactArrayConverter<int>))]
    public int[] Corners { get; set; } = [];

    /// <summary>Two numbers a corner, or absent.</summary>
    [JsonConverter(typeof(CompactArrayConverter<float>))]
    public float[]? TexCoords { get; set; }

    /// <summary>Which faces are shaded smooth.</summary>
    [JsonConverter(typeof(CompactArrayConverter<int>))]
    public int[]? Smooth { get; set; }

    /// <summary>Each face's colour as 0xRRGGBB, or one for them all.</summary>
    [JsonConverter(typeof(CompactArrayConverter<int>))]
    public int[]? Colors { get; set; }

    public List<ModifierState>? Modifiers { get; set; }

    public static GeometryState Of(MeshModel model)
    {
        ArgumentNullException.ThrowIfNull(model, nameof(model));

        var faces = model.Cage.Faces;
        var colors = Array.ConvertAll(faces, face => (face.Color.R << 16) | (face.Color.G << 8) | face.Color.B);

        return new GeometryState
        {
            Vertices = [.. model.Cage.Vertices.SelectMany(at => new[] { at.X, at.Y, at.Z })],
            Faces = Array.ConvertAll(faces, face => face.Count),
            Corners = [.. faces.SelectMany(face => face.Vertices)],
            TexCoords = faces.Length > 0 && Array.TrueForAll(faces, face => face.TexCoords is not null)
                ? [.. faces.SelectMany(face => face.TexCoords!).SelectMany(uv => new[] { uv.X, uv.Y })]
                : null,
            Smooth = Array.Exists(faces, face => face.Smooth)
                ? [.. Enumerable.Range(0, faces.Length).Where(f => faces[f].Smooth)]
                : null,
            Colors = colors.Distinct().Count() == 1 ? [colors[0]] : colors,
            Modifiers = model.Modifiers.Count > 0 ? [.. model.Modifiers.Select(ModifierState.Of)] : null,
        };
    }

    /// <summary>Rebuilds the model, refusing numbers that do not describe one.</summary>
    /// <exception cref="JsonException">The lists disagree with each other.</exception>
    public MeshModel ToModel()
    {
        var count = Vertices.Length / 3;

        if (Vertices.Length % 3 != 0 || Array.Exists(Vertices, value => !float.IsFinite(value)))
        {
            throw new JsonException("a mesh's vertices are not three finite numbers each");
        }

        if (Array.Exists(Faces, corners => corners < 3) || Faces.Sum(corners => (long)corners) != Corners.Length)
        {
            throw new JsonException("a mesh's faces do not add up to its corners");
        }

        if (Array.Exists(Corners, vertex => (uint)vertex >= (uint)count))
        {
            throw new JsonException("a mesh's face names a vertex it does not have");
        }

        if (TexCoords is not null && TexCoords.Length != Corners.Length * 2)
        {
            throw new JsonException("a mesh has texture coordinates for some corners and not others");
        }

        var vertices = new Vector3[count];

        for (var v = 0; v < count; v++)
        {
            vertices[v] = new Vector3(Vertices[v * 3], Vertices[(v * 3) + 1], Vertices[(v * 3) + 2]);
        }

        var smooth = new HashSet<int>(Smooth ?? []);
        var faces = new EditFace[Faces.Length];
        var at = 0;

        for (var f = 0; f < faces.Length; f++)
        {
            var first = at;
            at += Faces[f];

            var color = Colors is { Length: > 0 } colors ? colors[f < colors.Length ? f : 0] : 0x808080;

            faces[f] = new EditFace(
                Corners[first..at],
                TexCoords is { } uv
                    ? [.. Enumerable.Range(first, Faces[f]).Select(corner => new Vector2(uv[corner * 2], uv[(corner * 2) + 1]))]
                    : null,
                new ColorRGB((byte)(color >> 16), (byte)(color >> 8), (byte)color),
                smooth.Contains(f));
        }

        return new MeshModel(
            new EditMesh(vertices, faces),
            [.. (Modifiers ?? []).Select(state => state.ToModifier()).OfType<MeshModifier>()]);
    }
}

public sealed class ModifierState
{
    public string Kind { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    /// <summary>Subdivision levels, or an array's count.</summary>
    public int? Count { get; set; }

    /// <summary>A bevel's width, a shell's thickness, or how near a mirror joins.</summary>
    public float? Amount { get; set; }

    public float? Angle { get; set; }

    public string? Axis { get; set; }

    public Vector3? Offset { get; set; }

    public static ModifierState Of(MeshModifier modifier) => modifier switch
    {
        SubdivisionModifier m => new() { Kind = "subdivision", Enabled = m.Enabled, Count = m.Levels },
        MirrorModifier m => new() { Kind = "mirror", Enabled = m.Enabled, Axis = m.Axis.ToString(), Amount = m.MergeDistance },
        ArrayModifier m => new() { Kind = "array", Enabled = m.Enabled, Count = m.Count, Offset = m.Offset },
        SolidifyModifier m => new() { Kind = "solidify", Enabled = m.Enabled, Amount = m.Thickness },
        BevelModifier m => new() { Kind = "bevel", Enabled = m.Enabled, Amount = m.Width, Angle = m.AngleLimit },
        _ => throw new NotSupportedException($"There is no way to save a {modifier.Name} modifier."),
    };

    /// <summary>The modifier described, or null for a kind this version does not know.</summary>
    public MeshModifier? ToModifier()
    {
        MeshModifier? modifier = Kind?.ToLowerInvariant() switch
        {
            "subdivision" => new SubdivisionModifier(Count ?? 1),
            "mirror" => new MirrorModifier(
                Enum.TryParse<GizmoAxis>(Axis, ignoreCase: true, out var axis) ? axis : GizmoAxis.X, Amount ?? 0.001f),
            "array" => new ArrayModifier(Count ?? 2, Offset ?? Vector3.UnitX),
            "solidify" => new SolidifyModifier(Amount ?? 0.1f),
            "bevel" => new BevelModifier(Amount ?? 0.05f, Angle ?? (MathF.PI / 6f)),
            _ => null,
        };

        return modifier is null ? null : modifier with { Enabled = Enabled };
    }
}

/// <summary>The parts of a material that are numbers rather than images.</summary>
public sealed class MaterialState
{
    public int[]? Color { get; set; }

    public float Metallic { get; set; }

    public float Roughness { get; set; } = 0.5f;

    public int[]? Emissive { get; set; }

    public float EmissiveStrength { get; set; } = 1f;

    public float Transmission { get; set; }

    public float IndexOfRefraction { get; set; } = 1.5f;
}
