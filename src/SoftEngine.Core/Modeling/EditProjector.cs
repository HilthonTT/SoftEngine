using SoftEngine.Core.Buffers;
using SoftEngine.Core.Scenes;
using System.Numerics;

namespace SoftEngine.Core.Modeling;

/// <summary>Where an edited mesh's vertices fall on the screen, a hair in front of its own surface.</summary>
internal readonly struct EditProjector
{
    private const float Lift = 0.003f;

    private readonly Matrix4x4 _toClip;
    private readonly bool _orthographic;
    private readonly FrameBuffer _surface;

    public EditProjector(Scene scene, EditSession session)
    {
        _surface = scene.Surface;
        _orthographic = scene.Projection.IsOrthographic;
        _toClip = session.WorldMatrix * scene.Camera.ViewMatrix *
            scene.Projection.ProjectionMatrix(_surface.Width, _surface.Height);
    }

    public Vector4 Clip(Vector3 local) => Vector4.Transform(local, _toClip);

    /// <summary>The screen position with depth; false behind the near plane or past the far one.</summary>
    public bool TryScreen(Vector4 clip, out Vector3 screen)
    {
        screen = default;

        if (clip.W <= 0f || clip.Z < 0f || clip.Z > clip.W)
        {
            return false;
        }

        // Scaling a clip position keeps its place on screen and draws it toward the eye. Parallel
        // rays have no eye to be drawn to, so there the depth itself is moved.
        var lifted = _orthographic ? clip with { Z = clip.Z - (Lift * 0.1f * clip.W) } : clip * (1f - Lift);

        screen = _surface.ToScreen3(lifted);
        return true;
    }

    public bool TryScreen(Vector3 local, out Vector3 screen) => TryScreen(Clip(local), out screen);

    /// <summary>Whether the surface drawn last leaves a point visible, give or take a pixel at an outline.</summary>
    public bool IsVisible(Vector3 screen)
    {
        var (x, y) = ((int)screen.X, (int)screen.Y);
        var depth = FrameBuffer.ClampDepth(screen.Z);

        for (var j = System.Math.Max(0, y - 1); j <= System.Math.Min(_surface.Height - 1, y + 1); j++)
        {
            for (var i = System.Math.Max(0, x - 1); i <= System.Math.Min(_surface.Width - 1, x + 1); i++)
            {
                if (_surface.DepthTest(i, j, depth))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
