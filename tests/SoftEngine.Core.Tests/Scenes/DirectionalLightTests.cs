using SoftEngine.Core.Scenes.Lights;
using System.Numerics;

namespace SoftEngine.Core.Tests.Scenes;

public class DirectionalLightTests
{
    [Fact]
    public void ZeroDirection_FallsBackToStraightDown()
    {
        var light = new DirectionalLight { Direction = Vector3.Zero };

        Assert.Equal(Vector3.UnitY, light.DirectionFrom(Vector3.Zero));
    }
}
