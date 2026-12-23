using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Тесты проверки коллизий между роботами: AABB, вычисление границ, пересечения.
/// </summary>
public class RobotCollisionCheckerTests
{
    private static RobotInstanceCore CreateTestRobot(string name, double baseX = 0, double baseY = 0, double baseZ = 0)
    {
        return new RobotInstanceCore
        {
            Name = name,
            JointAngles = new double[] { 0, 0, 0, 0, 0, 0 },
            BaseCad = (baseX, baseY, baseZ)
        };
    }

    [Fact]
    public void ComputeAabbWithNullRobotThrows()
    {
        Assert.Throws<ArgumentNullException>(() => RobotCollisionChecker.ComputeAabb(null!));
    }

    [Fact]
    public void ComputeAabbIncludesBaseAndTcp()
    {
        var robot = CreateTestRobot("Robot1", baseX: 100, baseY: 200, baseZ: 300);

        var aabb = RobotCollisionChecker.ComputeAabb(robot);

        // AABB должен охватывать базу и TCP
        Assert.True(aabb.MinX <= 100);
        Assert.True(aabb.MaxX >= 100);
        Assert.True(aabb.MinY <= 200);
        Assert.True(aabb.MaxY >= 200);
        Assert.True(aabb.MinZ <= 300);
        Assert.True(aabb.MaxZ >= 300);
    }

    [Fact]
    public void AabbOverlapWithSamePositionReturnsTrue()
    {
        var aabb1 = new RobotCollisionChecker.RobotAabb { MinX = 0, MinY = 0, MinZ = 0, MaxX = 100, MaxY = 100, MaxZ = 100 };
        var aabb2 = new RobotCollisionChecker.RobotAabb { MinX = 0, MinY = 0, MinZ = 0, MaxX = 100, MaxY = 100, MaxZ = 100 };

        bool overlaps = aabb1.Overlaps(aabb2);

        Assert.True(overlaps);
    }

    [Fact]
    public void AabbOverlapWithDistantBoxesReturnsFalse()
    {
        var aabb1 = new RobotCollisionChecker.RobotAabb { MinX = 0, MinY = 0, MinZ = 0, MaxX = 100, MaxY = 100, MaxZ = 100 };
        var aabb2 = new RobotCollisionChecker.RobotAabb { MinX = 200, MinY = 200, MinZ = 200, MaxX = 300, MaxY = 300, MaxZ = 300 };

        bool overlaps = aabb1.Overlaps(aabb2);

        Assert.False(overlaps);
    }

    [Fact]
    public void AabbOverlapWithMarginIncreasesDetection()
    {
        var aabb1 = new RobotCollisionChecker.RobotAabb { MinX = 0, MinY = 0, MinZ = 0, MaxX = 100, MaxY = 100, MaxZ = 100 };
        var aabb2 = new RobotCollisionChecker.RobotAabb { MinX = 150, MinY = 0, MinZ = 0, MaxX = 250, MaxY = 100, MaxZ = 100 };

        bool overlapsNoMargin = aabb1.Overlaps(aabb2, margin: 0);
        bool overlapsWithMargin = aabb1.Overlaps(aabb2, margin: 60);

        Assert.False(overlapsNoMargin);
        Assert.True(overlapsWithMargin);
    }

    [Fact]
    public void HasCollisionWithDistantRobotsReturnsFalse()
    {
        var robot1 = CreateTestRobot("Robot1", baseX: 0);
        var robot2 = CreateTestRobot("Robot2", baseX: 2000);

        bool collision = RobotCollisionChecker.HasCollision(robot1, robot2);

        Assert.False(collision);
    }

    [Fact]
    public void HasCollisionWithOverlappingRobotsReturnsTrue()
    {
        var robot1 = CreateTestRobot("Robot1", baseX: 0);
        var robot2 = CreateTestRobot("Robot2", baseX: 100);

        bool collision = RobotCollisionChecker.HasCollision(robot1, robot2);

        Assert.True(collision);
    }

    [Fact]
    public void CheckAllCollisionsWithEmptyListReturnsEmpty()
    {
        var robots = new List<RobotInstanceCore>();

        var collisions = RobotCollisionChecker.CheckAllCollisions(robots);

        Assert.Empty(collisions);
    }

    [Fact]
    public void CheckAllCollisionsWithNullListReturnsEmpty()
    {
        var collisions = RobotCollisionChecker.CheckAllCollisions(null!);

        Assert.Empty(collisions);
    }

    [Fact]
    public void CheckAllCollisionsWithSingleRobotReturnsEmpty()
    {
        var robots = new List<RobotInstanceCore> { CreateTestRobot("Robot1") };

        var collisions = RobotCollisionChecker.CheckAllCollisions(robots);

        Assert.Empty(collisions);
    }

    [Fact]
    public void CheckAllCollisionsDetectsAllPairs()
    {
        var robots = new List<RobotInstanceCore>
        {
            CreateTestRobot("Robot1", baseX: 0),
            CreateTestRobot("Robot2", baseX: 100), // Коллизирует с Robot1 и Robot3
            CreateTestRobot("Robot3", baseX: 200)  // Коллизирует с Robot2
        };

        var collisions = RobotCollisionChecker.CheckAllCollisions(robots);

        Assert.True(collisions.Count >= 2, "Должно быть минимум 2 коллизии");
    }

    [Fact]
    public void CheckAllCollisionsWithMarginDetectsMore()
    {
        var robots = new List<RobotInstanceCore>
        {
            CreateTestRobot("Robot1", baseX: 0),
            CreateTestRobot("Robot2", baseX: 400) // На грани, но без margin не коллизирует
        };

        var collisionsNoMargin = RobotCollisionChecker.CheckAllCollisions(robots, margin: 0);
        var collisionsWithMargin = RobotCollisionChecker.CheckAllCollisions(robots, margin: 100);

        Assert.True(collisionsWithMargin.Count >= collisionsNoMargin.Count);
    }
}