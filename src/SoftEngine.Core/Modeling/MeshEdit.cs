namespace SoftEngine.Core.Modeling;

/// <summary>What an operator leaves behind: the new mesh, and what is selected of it.</summary>
public sealed record MeshEdit(EditMesh Mesh, MeshSelection Selection);
