using SoftEngine.Core.Modeling.Modifiers;

namespace SoftEngine.Core.Modeling;

/// <summary>The polygons a person edits and the modifiers run over them to get what is drawn.</summary>
public sealed record MeshModel(EditMesh Cage, IReadOnlyList<MeshModifier> Modifiers)
{
    public MeshModel(EditMesh cage)
        : this(cage, [])
    {
    }

    public EditMesh Evaluate()
    {
        var mesh = Cage;

        foreach (var modifier in Modifiers)
        {
            if (modifier.Enabled)
            {
                mesh = modifier.Apply(mesh);
            }
        }

        return mesh;
    }
}
