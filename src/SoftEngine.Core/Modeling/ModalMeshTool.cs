using SoftEngine.Core.Editing;
using SoftEngine.Core.Gizmos;

namespace SoftEngine.Core.Modeling;

/// <summary>
/// An operator with one number to choose — how far to inset, how many loops to cut — shown on the
/// mesh while the cursor or the keyboard chooses it.
/// </summary>
public sealed class ModalMeshTool
{
    private readonly EditSession _session;
    private readonly Func<EditMesh, MeshSelection, float, MeshEdit?> _tool;
    private readonly float _unitsPerPixel;
    private readonly bool _counts;
    private readonly TypedNumber _typed = new();

    private float _dragged;
    private int _count = 1;

    private ModalMeshTool(
        EditSession session, string name, Func<EditMesh, MeshSelection, float, MeshEdit?> tool, float unitsPerPixel, bool counts)
    {
        _session = session;
        _tool = tool;
        _unitsPerPixel = unitsPerPixel;
        _counts = counts;
        Name = name;

        session.Begin();
        Refresh();
    }

    /// <summary>A tool whose number is a distance, dragged out at so many units a pixel.</summary>
    public static ModalMeshTool Distance(
        EditSession session, string name, float unitsPerPixel, Func<EditMesh, MeshSelection, float, MeshEdit?> tool) =>
        new(session, name, tool, unitsPerPixel, counts: false);

    /// <summary>A tool whose number is a count, from one up, turned with the wheel.</summary>
    public static ModalMeshTool Count(EditSession session, string name, Func<EditMesh, MeshSelection, int, MeshEdit?> tool) =>
        new(session, name, (mesh, selection, count) => tool(mesh, selection, (int)count), 0f, counts: true);

    /// <summary>More cuts than this is a slip of the wheel, or a number still being typed.</summary>
    public const int MaxCount = 100;

    public string Name { get; }

    public float Amount => _counts
        ? System.Math.Clamp(_typed.Value is { } typed ? (int)MathF.Min(typed, MaxCount) : _count, 1, MaxCount)
        : MathF.Max(0f, _typed.Value ?? (_dragged * _unitsPerPixel));

    public void Drag(float pixels)
    {
        _dragged = pixels;
        Refresh();
    }

    public void Turn(int notches)
    {
        _count = System.Math.Clamp(_count + notches, 1, MaxCount);
        Refresh();
    }

    public bool Type(char character)
    {
        if (!_typed.Type(character))
        {
            return false;
        }

        Refresh();
        return true;
    }

    public void Backspace()
    {
        _typed.Backspace();
        Refresh();
    }

    /// <summary>Works the result out again, for a tool that also depends on what is under the cursor.</summary>
    public void Refresh() => _session.Show((mesh, selection) => _tool(mesh, selection, Amount));

    public IEditCommand? Confirm() => _session.Confirm(Name);

    public void Cancel() => _session.Cancel();

    public string Describe() => $"{Name}: {Amount:0.####}{(_typed.Text.Length > 0 ? $"   [{_typed.Text}]" : string.Empty)}";
}
