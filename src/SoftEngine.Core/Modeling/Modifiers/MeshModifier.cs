namespace SoftEngine.Core.Modeling.Modifiers;

/// <summary>One non-destructive step between the mesh being edited and the mesh being drawn.</summary>
public abstract record MeshModifier
{
    /// <summary>
    /// Where a modifier stops adding faces. A few levels and copies multiply into more geometry
    /// than fits in memory, and typing one digit too many should not end the session.
    /// </summary>
    public const int MaxFaces = 400_000;

    public bool Enabled { get; init; } = true;

    public abstract string Name { get; }

    public abstract EditMesh Apply(EditMesh mesh);
}
