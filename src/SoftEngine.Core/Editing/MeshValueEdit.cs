using SoftEngine.Core.Geometry;

namespace SoftEngine.Core.Editing;

/// <summary>One value of a mesh set to another: its visibility, its name, its material's roughness.</summary>
public sealed class MeshValueEdit<T>(Mesh mesh, Action<T> set, T before, T after, string description) : IEditCommand, IMeshEdit
{
    public Mesh Mesh { get; } = mesh;

    public string Description { get; } = description;

    public void Apply() => set(after);

    public void Revert() => set(before);
}
