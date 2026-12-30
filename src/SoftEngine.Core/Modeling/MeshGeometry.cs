using SoftEngine.Core.Diagnostics;
using SoftEngine.Core.Geometry;
using System.Numerics;

namespace SoftEngine.Core.Modeling;

/// <summary>Everything a mesh draws, and what it was built from. Holding one is enough to put a mesh back exactly.</summary>
public sealed record MeshGeometry(
    Vector3[] Vertices,
    Triangle[] Triangles,
    Vector3[] Normals,
    ColorRGB[] TriangleColors,
    Vector2[]? TexCoords,
    Vector4[]? Tangents,
    MeshModel? Model);
