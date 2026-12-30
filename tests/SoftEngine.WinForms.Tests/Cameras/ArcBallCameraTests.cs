using SoftEngine.WinForms.Cameras;
using System.Numerics;

namespace SoftEngine.WinForms.Tests.Cameras;

public class ArcBallCameraTests
{
    private static ArcBallCamera Camera() =>
        new(new Control { Size = new Size(800, 600) }) { Position = new Vector3(0f, 0f, -10f) };

    private static Vector3 InView(ArcBallCamera camera, Vector3 world) => Vector3.Transform(world, camera.ViewMatrix);

    private static void AssertNear(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-3f, $"Expected {expected}, got {actual}.");

    [Fact]
    public void Orbit_InCircles_NeverLeansTheHorizon()
    {
        var camera = Camera();

        for (var i = 0; i < 2000; i++)
        {
            camera.Orbit(9f * MathF.Cos(i * 0.1f), 7f * MathF.Sin(i * 0.13f));
        }

        var up = Vector3.Transform(Vector3.UnitY, camera.Rotation);
        Assert.Equal(0f, up.X, 1e-3f);
        Assert.True(up.Y >= 0f);
    }

    [Fact]
    public void Orbit_MovesTheNearSideWithTheCursor()
    {
        var camera = Camera();
        var near = Vector3.UnitZ;

        camera.Orbit(20f, 0f);
        Assert.True(InView(camera, near).X > 0f);

        camera = Camera();
        camera.Orbit(0f, 20f);
        Assert.True(InView(camera, near).Y < 0f);
    }

    [Fact]
    public void Orbit_PastThePole_StopsThere_AndComesStraightBack()
    {
        var camera = Camera();

        camera.Orbit(0f, 5000f);
        Assert.Equal(AxisView.Top, camera.CurrentAxisView);

        camera.Orbit(0f, -10f);
        Assert.Null(camera.CurrentAxisView);
        Assert.True(Vector3.Transform(Vector3.UnitY, camera.Rotation).Y > 0f);
    }

    [Fact]
    public void Orbit_KeepsThePivotInPlace_AfterPanningAndZooming()
    {
        var camera = Camera();

        camera.Orbit(130f, 60f);
        camera.Pan(75f, -40f);
        camera.DollyTo(4f, new Point(700, 100));

        var pivot = camera.Pivot;
        AssertNear(new Vector3(0f, 0f, -4f), InView(camera, pivot));

        camera.Orbit(-200f, 35f);

        AssertNear(pivot, camera.Pivot);
        AssertNear(new Vector3(0f, 0f, -4f), InView(camera, pivot));
    }

    [Fact]
    public void DollyTo_StraightIn_KeepsThePivot()
    {
        var camera = Camera();
        camera.Pan(75f, -40f);
        camera.Orbit(130f, 60f);
        var pivot = camera.Pivot;

        camera.DollyTo(3f);
        camera.DollyTo(12f);

        AssertNear(pivot, camera.Pivot);
        Assert.Equal(12f, camera.Distance, 1e-4f);
    }

    [Fact]
    public void DollyTo_TowardAPoint_KeepsItUnderTheCursor()
    {
        var camera = Camera();
        var cursor = new Point(650, 120);
        var pixel = 2f * 10f * MathF.Tan(camera.FieldOfView / 2f) / 600f;
        var under = new Vector3((650 - 400) * pixel, (300 - 120) * pixel, 0f);

        camera.DollyTo(2.5f, cursor);

        var seen = InView(camera, under);
        AssertNear(under / 10f, seen with { Z = 0f } / -seen.Z);
    }

    [Fact]
    public void Fly_Forward_StopsShortOfThePivot()
    {
        var camera = Camera();

        camera.Fly(new Vector3(0f, 0f, 500f));

        Assert.Equal(CameraMotion.MinCameraDistance, camera.Distance, 1e-6f);
        AssertNear(Vector3.Zero, camera.Pivot);
    }

    [Fact]
    public void Frame_CentresTheSphereAndFitsIt()
    {
        var camera = Camera();
        camera.Orbit(100f, 50f);

        camera.Frame(new Vector3(5f, 1f, -3f), 2f);

        AssertNear(new Vector3(5f, 1f, -3f), camera.Pivot);
        Assert.True(MathF.Asin(2f / camera.Distance) < camera.FieldOfView / 2f);
    }
}
