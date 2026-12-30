using SoftEngine.Core.Scenes;
using SoftEngine.Core.Scenes.Projections;
using System.Numerics;

namespace SoftEngine.WinForms.Demos;

/// <param name="CameraPosition">Where the turned world is moved to in front of the eye, which looks down -Z.</param>
internal sealed record WorldSetup(SimpleWorld World, Vector3 CameraPosition, PerspectiveProjection? Projection)
{
    public float SkeletonTickSize { get; init; } = 1f;

    public Quaternion CameraRotation { get; init; } = Quaternion.Identity;

    /// <summary>
    /// A world seen from a way off, turned and looked down on. The target belongs near the origin:
    /// that is what the view goes on to turn about.
    /// </summary>
    public static WorldSetup LookingAt(SimpleWorld world, Vector3 target, float distance, float yawDegrees = 0f, float pitchDegrees = 0f)
    {
        var rotation = Quaternion.Concatenate(
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, yawDegrees * MathF.PI / 180f),
            Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitchDegrees * MathF.PI / 180f));

        return new WorldSetup(world, new Vector3(0f, 0f, -distance) - Vector3.Transform(target, rotation), null)
        {
            CameraRotation = rotation,
        };
    }
}
