using SoftEngine.Core.Geometry;

namespace SoftEngine.Core.Editing;

/// <summary>An edit to one mesh's own geometry, so an editor can tell whose it was.</summary>
public interface IMeshEdit
{
    Mesh Mesh { get; }
}
