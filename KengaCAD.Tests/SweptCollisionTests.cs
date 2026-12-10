using System;
using System.Collections.Generic;

namespace KengaCAD.Tests;

/// <summary>
/// Коллизии вдоль движения: программа может пройти проверку по путевым точкам и
/// столкнуться в середине сегмента. Sweep обязан это ловить.
/// </summary>
public class SweptCollisionTests
{
    // Стена поперёк пути: X 440..560, Y -200..200, Z 0..500.
    private static AabbObstacle Wall() => new("Стена", 500, 0, 0, 120, 400, 500);

    [Fact]
    public void MoveL_ThroughWall_BetweenClearWaypoints_IsCaught()
    {
        var robot = TestRobots.Gp25();
        // Обе точки снаружи стены по X; прямая между ними проходит сквозь стену.
        var wps = new List<ProgramWaypoint>
        {
            new() { Index = 1, X = 380, Y = 0, Z = 300, Speed = 100 },
            new() { Index = 2, X = 620, Y = 0, Z = 300, Speed = 100 },
        };
        var ops = new List<ProgramOperation>
        {
            new() { Index = 1, Type = "MoveJ", WaypointIndex = 1, Speed = 100 },
            new() { Index = 2, Type = "MoveL", WaypointIndex = 2, Speed = 100 },
        };
        var obstacles = new List<AabbObstacle> { Wall() };

        var report = ProgramValidator.Validate(wps, ops, robot, obstacles);

        Assert.True(report.CollisionCount >= 1,
            "проход сквозь стену между точками не обнаружен (проверка только по точкам)");
        Assert.False(report.Ok);
        Assert.Contains(report.Hits, h => h.Kind == "collision");
    }

    [Fact]
    public void SameProgram_WithWarningMode_DoesNotBlock()
    {
        var robot = TestRobots.Gp25();
        var wps = new List<ProgramWaypoint>
        {
            new() { Index = 1, X = 380, Y = 0, Z = 300, Speed = 100 },
            new() { Index = 2, X = 620, Y = 0, Z = 300, Speed = 100 },
        };
        var ops = new List<ProgramOperation>
        {
            new() { Index = 1, Type = "MoveJ", WaypointIndex = 1, Speed = 100 },
            new() { Index = 2, Type = "MoveL", WaypointIndex = 2, Speed = 100 },
        };
        var report = ProgramValidator.Validate(
            wps, ops, robot, new List<AabbObstacle> { Wall() }, blockOnCollision: false);

        Assert.True(report.CollisionCount >= 1);
        Assert.True(report.Ok, "в режиме предупреждений коллизия не должна блокировать");
        Assert.True(report.HasWarnings);
    }

    [Fact]
    public void ClearPath_NoFalseCollision()
    {
        var robot = TestRobots.Gp25();
        // Путь высоко над столом, препятствий на пути нет.
        var wps = new List<ProgramWaypoint>
        {
            new() { Index = 1, X = 400, Y = 0, Z = 500, Speed = 100 },
            new() { Index = 2, X = 700, Y = 0, Z = 500, Speed = 100 },
        };
        var ops = new List<ProgramOperation>
        {
            new() { Index = 1, Type = "MoveJ", WaypointIndex = 1, Speed = 100 },
            new() { Index = 2, Type = "MoveL", WaypointIndex = 2, Speed = 100 },
        };
        var obstacles = new List<AabbObstacle> { new("Стол", 550, 0, 0, 600, 400, 40) };
        var report = ProgramValidator.Validate(wps, ops, robot, obstacles);
        Assert.Equal(0, report.CollisionCount);
        Assert.True(report.Ok, string.Join("; ", report.Errors));
    }
}
