using SoftEngine.Core.Modeling;
using System.Globalization;
using System.Numerics;

namespace SoftEngine.Core.Geometry;

/// <summary>Writes meshes as Wavefront OBJ, in world space, keeping quads and larger faces whole.</summary>
public static class ObjExporter
{
    public static void Save(string path, IEnumerable<IMesh> meshes, Func<IMesh, string>? nameOf = null)
    {
        ArgumentNullException.ThrowIfNull(meshes, nameof(meshes));

        using var writer = new StreamWriter(path);
        Write(writer, meshes, nameOf);
    }

    public static void Write(TextWriter writer, IEnumerable<IMesh> meshes, Func<IMesh, string>? nameOf = null)
    {
        ArgumentNullException.ThrowIfNull(writer, nameof(writer));
        ArgumentNullException.ThrowIfNull(meshes, nameof(meshes));

        // OBJ numbers every list from one, across the whole file.
        var (firstVertex, firstTexCoord, firstNormal) = (1, 1, 1);

        foreach (var mesh in meshes)
        {
            var shape = mesh is Mesh { Model: { } model } ? model.Evaluate() : EditMeshConverter.FromMesh(mesh);
            var world = mesh.WorldMatrix;
            var mirrored = world.GetDeterminant() < 0f;

            var name = nameOf?.Invoke(mesh) ?? (mesh as Mesh)?.Name ?? mesh.GetType().Name;
            writer.WriteLine($"o {string.Join('_', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))}");

            foreach (var vertex in shape.Vertices)
            {
                writer.WriteLine($"v {Text(Vector3.Transform(vertex, world))}");
            }

            foreach (var face in shape.Faces)
            {
                foreach (var uv in face.TexCoords ?? [])
                {
                    writer.WriteLine($"vt {Number(uv.X)} {Number(uv.Y)}");
                }
            }

            // Normals follow the inverse transpose, so an uneven scale does not tilt them.
            var turn = Matrix4x4.Invert(world, out var inverse) ? Matrix4x4.Transpose(inverse) : Matrix4x4.Identity;
            var smoothed = new Vector3[shape.Vertices.Length];

            for (var f = 0; f < shape.Faces.Length; f++)
            {
                foreach (var v in shape.Faces[f].Smooth ? shape.Faces[f].Vertices : [])
                {
                    smoothed[v] += shape.FaceAreaVector(f);
                }
            }

            for (var f = 0; f < shape.Faces.Length; f++)
            {
                var face = shape.Faces[f];

                foreach (var v in face.Vertices)
                {
                    var normal = Vector3.TransformNormal(face.Smooth ? smoothed[v] : shape.FaceNormal(f), turn);
                    writer.WriteLine($"vn {Text(normal.LengthSquared() > 1e-30f ? Vector3.Normalize(normal) : Vector3.UnitY)}");
                }
            }

            foreach (var face in shape.Faces)
            {
                var corners = Enumerable.Range(0, face.Count).Select(i => face.TexCoords is null
                    ? $"{firstVertex + face.Vertices[i]}//{firstNormal + i}"
                    : $"{firstVertex + face.Vertices[i]}/{firstTexCoord + i}/{firstNormal + i}");

                writer.WriteLine($"f {string.Join(' ', mirrored ? corners.Reverse() : corners)}");

                firstNormal += face.Count;
                firstTexCoord += face.TexCoords?.Length ?? 0;
            }

            firstVertex += shape.Vertices.Length;
        }
    }

    private static string Text(Vector3 value) => $"{Number(value.X)} {Number(value.Y)} {Number(value.Z)}";

    private static string Number(float value) => value.ToString("0.######", CultureInfo.InvariantCulture);
}
