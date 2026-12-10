using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD.Tests;

/// <summary>Общий конструктор эталонного GP25 для тестов ядра (без зависимости от config).</summary>
internal static class TestRobots
{
    public static RobotDefinition Gp25() => new()
    {
        Id = "yaskawa_gp25",
        Name = "GP25",
        Manufacturer = "Yaskawa",
        DhParams = RobotKinematics.YaskawaGp25,
        JointMin = new double[] { -180, -105, -86, -200, -150, -455 },
        JointMax = new double[] { 180, 155, 160, 200, 150, 455 },
        MaxReachMm = 1730,
        PayloadKg = 25
    };
}

public class ValidatorTests
{
    [Fact]
    public void DemoCell_IsValid_NoErrors()
    {
        // Регрессия эталона MVP: демо-ячейка GP25 обязана проходить валидацию без ошибок.
        var scene = WorkcellScene.CreateDefaultDemo();
        var robot = TestRobots.Gp25();
        var obstacles = scene.Obstacles.Select(AabbObstacle.FromDto).ToList();
        var report = ProgramValidator.Validate(
            scene.Program!.Waypoints, scene.Program.Operations, robot, obstacles);
        Assert.True(report.Ok, "демо-ячейка не прошла валидацию: " + string.Join("; ", report.Errors));
    }

    [Fact]
    public void UnreachableWaypoint_ProducesReachError()
    {
        var robot = TestRobots.Gp25();
        var wps = new List<ProgramWaypoint>
        {
            new() { Index = 1, X = 12000, Y = 0, Z = 0, Speed = 100 }
        };
        var ops = new List<ProgramOperation>
        {
            new() { Index = 1, Type = "MoveL", WaypointIndex = 1, Speed = 100 }
        };
        var report = ProgramValidator.Validate(wps, ops, robot, new List<AabbObstacle>());
        Assert.False(report.Ok);
        Assert.True(report.ReachFailCount >= 1);
    }

    [Fact]
    public void WaypointInsideTable_ProducesCollision()
    {
        var robot = TestRobots.Gp25();
        var wps = new List<ProgramWaypoint>
        {
            new() { Index = 1, X = 600, Y = 0, Z = 20, Speed = 100 } // внутри стола Z=0..40
        };
        var ops = new List<ProgramOperation>
        {
            new() { Index = 1, Type = "MoveL", WaypointIndex = 1, Speed = 100 }
        };
        var obstacles = new List<AabbObstacle>
        {
            new("Стол", 600, 0, 0, 700, 500, 40)
        };
        var report = ProgramValidator.Validate(wps, ops, robot, obstacles);
        Assert.True(report.CollisionCount >= 1);
    }

    [Fact]
    public void CycleTime_IsPositiveAndFinite()
    {
        var scene = WorkcellScene.CreateDefaultDemo();
        var robot = TestRobots.Gp25();
        var obstacles = scene.Obstacles.Select(AabbObstacle.FromDto).ToList();
        var report = ProgramValidator.Validate(
            scene.Program!.Waypoints, scene.Program.Operations, robot, obstacles);
        Assert.True(report.EstimatedCycleTimeSec > 0);
        Assert.False(double.IsNaN(report.EstimatedCycleTimeSec));
        Assert.False(double.IsInfinity(report.EstimatedCycleTimeSec));
    }
}

public class MotionPlannerTests
{
    [Fact]
    public void PlanMoveJ_FreeSpace_ReachesGoal()
    {
        var robot = TestRobots.Gp25();
        var goal = RobotKinematics.FkFull(new[] { 20.0, -50, 60, 0, 20, 0 }, robot.DhParams).TcpPos;
        var res = MotionPlanner.PlanMoveJ(new double[6], goal, robot, new List<AabbObstacle>(), seed: 42);
        Assert.True(res.Ok, res.Message);
        Assert.NotEmpty(res.JointPath);
        var endTcp = RobotKinematics.FkFull(res.JointPath[^1], robot.DhParams).TcpPos;
        double err = Math.Sqrt(Math.Pow(endTcp.X - goal.X, 2) + Math.Pow(endTcp.Y - goal.Y, 2) + Math.Pow(endTcp.Z - goal.Z, 2));
        Assert.True(err < 3.0, $"конечная TCP вне допуска: {err:F2} мм");
    }

    [Fact]
    public void PlanMoveJ_UnreachableGoal_FailsGracefully()
    {
        var robot = TestRobots.Gp25();
        var res = MotionPlanner.PlanMoveJ(new double[6], (9000, 0, 0), robot, new List<AabbObstacle>(), seed: 1);
        Assert.False(res.Ok);
        Assert.False(string.IsNullOrWhiteSpace(res.Message));
    }

    [Fact]
    public void PlanMoveL_DirectWhenClear()
    {
        var robot = TestRobots.Gp25();
        var from = RobotKinematics.FkFull(new[] { 10.0, -50, 60, 0, 20, 0 }, robot.DhParams).TcpPos;
        var to = RobotKinematics.FkFull(new[] { 25.0, -50, 60, 0, 20, 0 }, robot.DhParams).TcpPos;
        var res = MotionPlanner.PlanMoveL(from, to, new double[6], robot, new List<AabbObstacle>());
        Assert.True(res.Ok, res.Message);
        Assert.Contains("прямая OK", res.Message);
    }

    [Fact]
    public void ReplanProgram_DemoCell_Succeeds()
    {
        var scene = WorkcellScene.CreateDefaultDemo();
        var robot = TestRobots.Gp25();
        var obstacles = scene.Obstacles.Select(AabbObstacle.FromDto).ToList();
        var res = MotionPlanner.ReplanProgram(
            scene.Program!.Waypoints, scene.Program.Operations, robot, obstacles);
        Assert.True(res.Ok, res.Message);
        Assert.NotEmpty(res.WaypointsOrEmpty());
    }
}

internal static class PlannerResultExt
{
    public static List<ProgramWaypoint> WaypointsOrEmpty(this MotionPlanner.PlanResult r) => r.ViaWaypoints;
}
