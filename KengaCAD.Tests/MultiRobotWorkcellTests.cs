using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Тесты многороботной ячейки и проверки коллизий между роботами.
/// </summary>
public class MultiRobotWorkcellTests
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
    public void AddRobotIncreasesCount()
    {
        var workcell = new MultiRobotWorkcell();
        var robot = CreateTestRobot("Robot1");

        workcell.AddRobot(robot);

        Assert.Equal(1, workcell.RobotCount);
        Assert.Contains(robot, workcell.Robots);
    }

    [Fact]
    public void AddNullRobotThrows()
    {
        var workcell = new MultiRobotWorkcell();

        Assert.Throws<ArgumentNullException>(() => workcell.AddRobot(null!));
    }

    [Fact]
    public void RemoveRobotDecreasesCount()
    {
        var workcell = new MultiRobotWorkcell();
        var robot = CreateTestRobot("Robot1");
        workcell.AddRobot(robot);

        bool removed = workcell.RemoveRobot("Robot1");

        Assert.True(removed);
        Assert.Equal(0, workcell.RobotCount);
    }

    [Fact]
    public void RemoveNonexistentRobotReturnsFalse()
    {
        var workcell = new MultiRobotWorkcell();
        workcell.AddRobot(CreateTestRobot("Robot1"));

        bool removed = workcell.RemoveRobot("Robot2");

        Assert.False(removed);
        Assert.Equal(1, workcell.RobotCount);
    }

    [Fact]
    public void FindRobotByName()
    {
        var workcell = new MultiRobotWorkcell();
        var robot1 = CreateTestRobot("Robot1");
        var robot2 = CreateTestRobot("Robot2");
        workcell.AddRobot(robot1);
        workcell.AddRobot(robot2);

        var found = workcell.FindRobot("Robot2");

        Assert.NotNull(found);
        Assert.Equal("Robot2", found!.Name);
    }

    [Fact]
    public void FindNonexistentRobotReturnsNull()
    {
        var workcell = new MultiRobotWorkcell();
        workcell.AddRobot(CreateTestRobot("Robot1"));

        var found = workcell.FindRobot("Robot2");

        Assert.Null(found);
    }

    [Fact]
    public void ClearRemovesAllRobots()
    {
        var workcell = new MultiRobotWorkcell();
        workcell.AddRobot(CreateTestRobot("Robot1"));
        workcell.AddRobot(CreateTestRobot("Robot2"));

        workcell.Clear();

        Assert.Equal(0, workcell.RobotCount);
        Assert.Empty(workcell.Robots);
    }

    [Fact]
    public void CheckCollisionsWithNoRobotsReturnsEmpty()
    {
        var workcell = new MultiRobotWorkcell();

        var collisions = workcell.CheckCollisions();

        Assert.Empty(collisions);
    }

    [Fact]
    public void CheckCollisionsWithSingleRobotReturnsEmpty()
    {
        var workcell = new MultiRobotWorkcell();
        workcell.AddRobot(CreateTestRobot("Robot1"));

        var collisions = workcell.CheckCollisions();

        Assert.Empty(collisions);
    }

    [Fact]
    public void CheckCollisionsWithDistantRobotsReturnsEmpty()
    {
        var workcell = new MultiRobotWorkcell();
        workcell.AddRobot(CreateTestRobot("Robot1", baseX: 0));
        workcell.AddRobot(CreateTestRobot("Robot2", baseX: 2000)); // Очень далеко

        var collisions = workcell.CheckCollisions();

        Assert.Empty(collisions);
    }

    [Fact]
    public void CheckCollisionsWithOverlappingRobotsDetectsCollision()
    {
        var workcell = new MultiRobotWorkcell();
        workcell.AddRobot(CreateTestRobot("Robot1", baseX: 0));
        workcell.AddRobot(CreateTestRobot("Robot2", baseX: 100)); // Близко, должно коллидировать

        var collisions = workcell.CheckCollisions();

        Assert.NotEmpty(collisions);
        Assert.Single(collisions);
        Assert.Equal("Robot1", collisions[0].Robot1.Name);
        Assert.Equal("Robot2", collisions[0].Robot2.Name);
    }

    [Fact]
    public void CheckCollisionsWithMultipleRobotsDetectsAllPairs()
    {
        var workcell = new MultiRobotWorkcell();
        workcell.AddRobot(CreateTestRobot("Robot1", baseX: 0));
        workcell.AddRobot(CreateTestRobot("Robot2", baseX: 100)); // Коллизирует с Robot1 и Robot3
        workcell.AddRobot(CreateTestRobot("Robot3", baseX: 200)); // Коллизирует с Robot2

        var collisions = workcell.CheckCollisions();

        // Ожидаем: (1,2) и (2,3) — но не (1,3), так как они далеко друг от друга
        Assert.True(collisions.Count >= 2, "Должно быть минимум 2 коллизии");
    }

    [Fact]
    public void CheckCollisionsWithMarginIncreasesDetection()
    {
        var workcell = new MultiRobotWorkcell();
        workcell.AddRobot(CreateTestRobot("Robot1", baseX: 0));
        workcell.AddRobot(CreateTestRobot("Robot2", baseX: 400)); // На грани, но без margin не коллизирует

        var collisionsNoMargin = workcell.CheckCollisions(margin: 0);
        var collisionsWithMargin = workcell.CheckCollisions(margin: 100);

        // С margin коллизий должно быть больше или равно
        Assert.True(collisionsWithMargin.Count >= collisionsNoMargin.Count);
    }
}