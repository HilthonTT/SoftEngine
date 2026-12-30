using SoftEngine.Core.Diagnostics;
using SoftEngine.Core.Textures;
using System.Globalization;
using System.Numerics;

namespace SoftEngine.Core.Geometry.Import;

public static class ObjImporter
{
    public static IMesh[] Import(
        string fileName,
        IProgress<float>? progress = null,
        Func<string, Texture?>? textureLoader = null)
    {
        progress?.Report(0f);

        string baseDirectory = Path.GetDirectoryName(Path.GetFullPath(fileName)) ?? ".";

        var positions = new List<Vector3>();
        var texCoords = new List<Vector2>();
        var normals = new List<Vector3>();

        var materials = new Dictionary<string, ObjMaterial>(StringComparer.Ordinal);
        var textureCache = new Dictionary<string, Texture?>(StringComparer.OrdinalIgnoreCase);

        var groups = new Dictionary<string, MeshBuilder>(StringComparer.Ordinal);
        var currentGroup = GetOrAddGroup(groups, string.Empty);

        var lines = File.ReadAllLines(fileName);
        const float readShare = 0.15f;
        progress?.Report(readShare);

        for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            var line = lines[lineIndex];

            // A trailing backslash continues the statement on the next line. Left in place it reads
            // as a corner of its own, at the origin, and the corners on the next line are lost.
            while (line.EndsWith('\\') && !line.StartsWith('#') && lineIndex + 1 < lines.Length)
            {
                line = $"{line[..^1]} {lines[++lineIndex]}";
            }

            var tokens = line.Split(
                (char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (tokens.Length == 0 || tokens[0].StartsWith('#'))
            {
                continue;
            }

            switch (tokens[0])
            {
                case "v":
                    positions.Add(ParseVector3(tokens));
                    break;

                case "vt":

                    texCoords.Add(new Vector2(ParseFloat(tokens, 1), ParseFloat(tokens, 2)));
                    break;

                case "vn":
                    normals.Add(ParseVector3(tokens));
                    break;

                case "f":
                    AddFace(tokens, positions, texCoords, normals, currentGroup);
                    break;

                case "usemtl":
                    currentGroup = GetOrAddGroup(groups, Argument(line));
                    break;

                case "mtllib":

                    var libraryPath = line[(line.IndexOf("mtllib", StringComparison.Ordinal) + "mtllib".Length)..].Trim();
                    LoadMaterialLibrary(Path.Combine(baseDirectory, libraryPath), materials);
                    break;
            }

            if ((lineIndex & 0x3FFF) == 0 && lines.Length > 0)
            {
                progress?.Report(readShare + (1f - readShare) * 0.85f * lineIndex / lines.Length);
            }
        }

        var meshes = new List<IMesh>();
        foreach (var (materialName, builder) in groups)
        {
            if (builder.Indices.Count == 0)
            {
                continue;
            }

            materials.TryGetValue(materialName, out var material);
            meshes.Add(builder.Build(material, baseDirectory, textureLoader, textureCache));
        }

        progress?.Report(1f);
        return meshes.ToArray();
    }

    private static MeshBuilder GetOrAddGroup(Dictionary<string, MeshBuilder> groups, string key)
    {
        if (!groups.TryGetValue(key, out var group))
        {
            group = new MeshBuilder();
            groups[key] = group;
        }
        return group;
    }

    private static void AddFace(
        string[] tokens,
        List<Vector3> positions,
        List<Vector2> texCoords,
        List<Vector3> normals,
        MeshBuilder group)
    {
        var cornerCount = tokens.Length - 1;
        if (cornerCount < 3)
        {
            return;
        }

        var first = group.ResolveCorner(tokens[1], positions, texCoords, normals);
        var previous = group.ResolveCorner(tokens[2], positions, texCoords, normals);

        for (var c = 3; c <= cornerCount; c++)
        {
            var current = group.ResolveCorner(tokens[c], positions, texCoords, normals);
            group.Indices.Add(first);
            group.Indices.Add(previous);
            group.Indices.Add(current);
            previous = current;
        }
    }

    private static void LoadMaterialLibrary(string path, Dictionary<string, ObjMaterial> materials)
    {
        if (!File.Exists(path))
        {
            return;
        }

        ObjMaterial? current = null;
        foreach (var line in File.ReadLines(path))
        {
            var tokens = line.Split(
                (char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (tokens.Length == 0 || tokens[0].StartsWith('#'))
            {
                continue;
            }

            switch (tokens[0])
            {
                case "newmtl":
                    current = new ObjMaterial();
                    materials[Argument(line)] = current;
                    break;

                case "Kd" when current is not null:
                    current.Diffuse = new ColorRGB(
                        ToByte(ParseFloat(tokens, 1)),
                        ToByte(ParseFloat(tokens, 2)),
                        ToByte(ParseFloat(tokens, 3)));
                    break;

                case "Ks" when current is not null:

                    current.SpecularStrength = System.Math.Clamp(
                        0.2126f * ParseFloat(tokens, 1) + 0.7152f * ParseFloat(tokens, 2) + 0.0722f * ParseFloat(tokens, 3),
                        0f, 1f);
                    break;

                case "Ns" when current is not null:
                    current.Shininess = System.Math.Clamp(ParseFloat(tokens, 1), 1f, 1024f);
                    break;

                case "d" when current is not null:
                    current.Opacity = System.Math.Clamp(ParseFloat(tokens, 1), 0f, 1f);
                    break;

                case "Tr" when current is not null:

                    current.Opacity = System.Math.Clamp(1f - ParseFloat(tokens, 1), 0f, 1f);
                    break;

                case "map_Kd" when current is not null:

                    current.DiffuseMap = MapFile(line);
                    break;

                case "map_Ks" when current is not null:
                    current.SpecularMap = MapFile(line);
                    break;

                case "map_Bump" when current is not null:
                case "map_bump" when current is not null:
                case "bump" when current is not null:
                case "norm" when current is not null:
                    current.NormalMap = MapFile(line);
                    break;

                case "Pr" when current is not null:
                    current.Roughness = System.Math.Clamp(ParseFloat(tokens, 1), 0f, 1f);
                    break;

                case "Pm" when current is not null:
                    current.Metallic = System.Math.Clamp(ParseFloat(tokens, 1), 0f, 1f);
                    break;

                case "Ke" when current is not null:
                    current.Emissive = new ColorRGB(
                        ToByte(ParseFloat(tokens, 1)),
                        ToByte(ParseFloat(tokens, 2)),
                        ToByte(ParseFloat(tokens, 3)));
                    break;

                case "map_Pr" when current is not null:
                    current.RoughnessMap = MapFile(line);
                    break;

                case "map_Pm" when current is not null:
                    current.MetallicMap = MapFile(line);
                    break;

                case "map_Ke" when current is not null:
                    current.EmissiveMap = MapFile(line);
                    break;

                default:
                    break;
            }
        }
    }

    /// <summary>Everything after the keyword: material and file names may contain spaces.</summary>
    private static string Argument(string line)
    {
        var trimmed = line.AsSpan().Trim();
        var end = 0;

        while (end < trimmed.Length && !char.IsWhiteSpace(trimmed[end]))
        {
            end++;
        }

        return trimmed[end..].Trim().ToString();
    }

    /// <summary>The file a map statement names, past any options such as <c>-bm 0.5</c> before it.</summary>
    private static string MapFile(string line)
    {
        var rest = Argument(line);

        while (rest.StartsWith('-'))
        {
            var option = rest.Split((char[]?)null, 2)[0];

            // -o, -s and -t take one to three numbers, -mm takes two and the others one value.
            var (values, numeric) = option switch
            {
                "-o" or "-s" or "-t" => (3, true),
                "-mm" => (2, true),
                _ => (1, false),
            };

            rest = Argument(rest);

            for (var i = 0; i < values && rest.Length > 0; i++)
            {
                if (numeric && !float.TryParse(
                    rest.Split((char[]?)null, 2)[0], NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                {
                    break;
                }

                rest = Argument(rest);
            }
        }

        return rest;
    }

    private static Vector3 ParseVector3(string[] tokens) =>
        new(ParseFloat(tokens, 1), ParseFloat(tokens, 2), ParseFloat(tokens, 3));

    private static float ParseFloat(string[] tokens, int index) =>
        index < tokens.Length && float.TryParse(tokens[index], NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : 0f;

    private static byte ToByte(float unit) => (byte)(System.Math.Clamp(unit, 0f, 1f) * 255f);

    private sealed class ObjMaterial
    {
        public ColorRGB Diffuse { get; set; } = ColorRGB.Gray;

        public float SpecularStrength { get; set; } = 0.35f;

        public float Shininess { get; set; } = 32f;

        public float Opacity { get; set; } = 1f;

        public float Roughness { get; set; } = 0.5f;

        public float Metallic { get; set; }

        public ColorRGB Emissive { get; set; } = ColorRGB.Black;

        public string? DiffuseMap { get; set; }

        public string? NormalMap { get; set; }

        public string? SpecularMap { get; set; }

        public string? RoughnessMap { get; set; }

        public string? MetallicMap { get; set; }

        public string? EmissiveMap { get; set; }
    }

    private sealed class MeshBuilder
    {
        private readonly Dictionary<(int Position, int TexCoord, int Normal), int> _lookup = [];

        public List<Vector3> Vertices { get; } = [];

        public List<Vector2> TexCoords { get; } = [];

        public List<Vector3> Normals { get; } = [];

        public List<int> Indices { get; } = [];

        private bool _hasTexCoords;
        private bool _hasNormals;

        public int ResolveCorner(
            string corner,
            List<Vector3> positions,
            List<Vector2> texCoords,
            List<Vector3> normals)
        {
            var parts = corner.Split('/');
            var positionIndex = ResolveIndex(parts, 0, positions.Count);
            var texCoordIndex = ResolveIndex(parts, 1, texCoords.Count);
            var normalIndex = ResolveIndex(parts, 2, normals.Count);

            var key = (positionIndex, texCoordIndex, normalIndex);
            if (_lookup.TryGetValue(key, out var existing))
            {
                return existing;
            }

            var index = Vertices.Count;
            Vertices.Add(positionIndex >= 0 && positionIndex < positions.Count ? positions[positionIndex] : Vector3.Zero);

            if (texCoordIndex >= 0 && texCoordIndex < texCoords.Count)
            {
                TexCoords.Add(texCoords[texCoordIndex]);
                _hasTexCoords = true;
            }
            else
            {
                TexCoords.Add(Vector2.Zero);
            }

            if (normalIndex >= 0 && normalIndex < normals.Count)
            {
                Normals.Add(normals[normalIndex]);
                _hasNormals = true;
            }
            else
            {
                Normals.Add(Vector3.Zero);
            }

            _lookup[key] = index;
            return index;
        }

        private static int ResolveIndex(string[] parts, int part, int count)
        {
            if (part >= parts.Length || parts[part].Length == 0)
            {
                return -1;
            }

            if (!int.TryParse(parts[part], NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
            {
                return -1;
            }

            return index > 0 ? index - 1 : count + index;
        }

        public IMesh Build(
            ObjMaterial? material,
            string baseDirectory,
            Func<string, Texture?>? textureLoader,
            Dictionary<string, Texture?> textureCache)
        {
            var normals = _hasNormals ? Normals.ToArray() : ComputeNormals(Vertices, Indices);

            // A group can mix faces that give normals with faces that do not. The ones that
            // do not would otherwise keep a zero normal and shade black.
            if (_hasNormals && Array.IndexOf(normals, Vector3.Zero) >= 0)
            {
                var computed = ComputeNormals(Vertices, Indices);
                for (var i = 0; i < normals.Length; i++)
                {
                    if (normals[i] == Vector3.Zero)
                    {
                        normals[i] = computed[i];
                    }
                }
            }
            var diffuse = material?.Diffuse ?? ColorRGB.Gray;

            var mesh = new Mesh(
                Vertices.ToArray(),
                Indices.ToArray().BuildTriangleIndices(Vertices.Count),
                normals,
                [.. Enumerable.Repeat(diffuse, Indices.Count / 3)]);

            mesh.Material.Diffuse = diffuse;
            mesh.Opacity = material?.Opacity ?? 1f;

            if (material is not null)
            {
                mesh.Material.SpecularStrength = material.SpecularStrength;
                mesh.Material.Shininess = material.Shininess;
                mesh.Material.Roughness = material.Roughness;
                mesh.Material.Metallic = material.Metallic;
                mesh.Material.Emissive = material.Emissive;
            }

            if (_hasTexCoords)
            {
                mesh.TexCoords = TexCoords.ToArray();

                mesh.Material.DiffuseMap = ResolveTexture(material?.DiffuseMap, baseDirectory, textureLoader, textureCache);
                mesh.Material.NormalMap = ResolveTexture(material?.NormalMap, baseDirectory, textureLoader, textureCache);
                mesh.Material.SpecularMap = ResolveTexture(material?.SpecularMap, baseDirectory, textureLoader, textureCache);
                mesh.Material.RoughnessMap = ResolveTexture(material?.RoughnessMap, baseDirectory, textureLoader, textureCache);
                mesh.Material.MetallicMap = ResolveTexture(material?.MetallicMap, baseDirectory, textureLoader, textureCache);
                mesh.Material.EmissiveMap = ResolveTexture(material?.EmissiveMap, baseDirectory, textureLoader, textureCache);
            }

            return mesh;
        }

        private static Texture? ResolveTexture(
            string? map,
            string baseDirectory,
            Func<string, Texture?>? textureLoader,
            Dictionary<string, Texture?> textureCache)
        {
            if (map is not { Length: > 0 } || textureLoader is null)
            {
                return null;
            }

            var path = Path.GetFullPath(Path.Combine(baseDirectory, map));
            if (!textureCache.TryGetValue(path, out var texture))
            {
                texture = textureLoader(path);
                textureCache[path] = texture;
            }
            return texture;
        }

        private static Vector3[] ComputeNormals(List<Vector3> vertices, List<int> indices)
        {
            var normals = new Vector3[vertices.Count];

            for (var i = 0; i + 2 < indices.Count; i += 3)
            {
                var (a, b, c) = (indices[i], indices[i + 1], indices[i + 2]);
                var faceNormal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                normals[a] += faceNormal;
                normals[b] += faceNormal;
                normals[c] += faceNormal;
            }

            for (var i = 0; i < normals.Length; i++)
            {
                // The length is twice the area of the faces, so the limit has to be far below that of
                // any real triangle: millimetre faces of a model in metres are already 1e-12 squared.
                normals[i] = normals[i].LengthSquared() > 1e-30f
                    ? Vector3.Normalize(normals[i])
                    : Vector3.UnitY;
            }

            return normals;
        }
    }
}
