using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD.Tests;

/// <summary>Коллизии уровня Core: AABB, звенья/препятствия, самоколлизии, траектория.</summary>
public class CollisionTests
{
    private static AabbObstacle Box(string name, double x, double y, double z, double sx, double sy, double sz)
        => new(name, x, y, z, sx, sy, sz);

    [Fact]
    public void AabbOverlap_DetectsIntersectionAndGap()
    {
        var a = (MinX: 0.0, MinY: 0.0, MinZ: 0.0, MaxX: 100.0, MaxY: 100.0, MaxZ: 100.0);
        var overlap = (MinX: 50.0, MinY: 50.0, MinZ: 50.0, MaxX: 150.0, MaxY: 150.0, MaxZ: 150.0);
        var far = (MinX: 500.0, MinY: 500.0, MinZ: 500.0, MaxX: 600.0, MaxY: 600.0, MaxZ: 600.0);
        Assert.True(CoreCollision.AabbOverlap(a, overlap));
        Assert.False(CoreCollision.AabbOverlap(a, far));
        // Маргин расширяет: касание на расстоянии 5 с margin=10 считается пересечением.
        var near = (MinX: 105.0, MinY: 0.0, MinZ: 0.0, MaxX: 200.0, MaxY: 100.0, MaxZ: 100.0);
        Assert.False(CoreCollision.AabbOverlap(a, near, margin: 0));
        Assert.True(CoreCollision.AabbOverlap(a, near, margin: 10));
    }

    [Fact]
    public void LinksVsObstacles_FlagsLinkInsideObstacle()
    {
        var links = new List<(double X, double Y, double Z)> { (0, 0, 0), (500, 0, 100) };
        var obs = new List<AabbObstacle> { Box("Стол", 500, 0, 100, 200, 200, 200) };
        var hits = CoreCollision.CheckLinksVsObstacles(links, obs, linkRadius: 30);
        Assert.NotEmpty(hits);
        Assert.Contains(hits, h => h.Message.Contains("Стол"));
    }

    [Fact]
    public void LinksVsObstacles_ClearWhenFar()
    {
        var links = new List<(double X, double Y, double Z)> { (0, 0, 0), (100, 0, 100) };
        var obs = new List<AabbObstacle> { Box("Далеко", 5000, 0, 100, 200, 200, 200) };
        Assert.Empty(CoreCollision.CheckLinksVsObstacles(links, obs, linkRadius: 30));
    }

    [Fact]
    public void TrajectoryVsObstacles_FindsCrossingSegment()
    {
        var traj = new List<(double X, double Y, double Z)>
        {
            (0, 0, 200), (300, 0, 200), (600, 0, 200), (900, 0, 200)
        };
        var obs = new List<AabbObstacle> { Box("Стена", 600, 0, 150, 50, 400, 200) };
        var hits = CoreCollision.CheckTrajectoryVsObstacles(traj, obs, margin: 8);
        Assert.NotEmpty(hits);
    }

    [Fact]
    public void SelfCollision_FlagsAdjacentTooClose()
    {
        var links = new List<(double X, double Y, double Z)>
        {
            (0, 0, 0), (100, 0, 0), (200, 0, 0), (15, 0, 0)
        };
        var hits = CoreCollision.CheckSelfCollision(links, linkRadius: 35, minGap: 15);
        Assert.NotEmpty(hits);
    }

    [Fact]
    public void RobotVsRobot_FlagsOverlap()
    {
        var a = new List<(double X, double Y, double Z)> { (500, 0, 100) };
        var b = new List<(double X, double Y, double Z)> { (520, 0, 100) };
        var hits = CoreCollision.CheckRobotVsRobot(a, (0, 0, 0), "R1", b, (0, 0, 0), "R2", linkRadius: 40);
        Assert.NotEmpty(hits);
    }
}
