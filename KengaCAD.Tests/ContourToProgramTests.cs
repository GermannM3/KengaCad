using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD.Tests;

/// <summary>
/// Контур чертежа → программа движений. Проверяется, что плотная дискретизация не раздувает
/// программу, что ориентация инструмента доживает до точек, и что структура операций
/// (подход MoveJ, обход MoveL) пригодна для экспорта в контроллер.
/// </summary>
public class ContourToProgramTests
{
    private static List<TrajectoryPoint> Line(double stepMm, int count, double rx = 0, double ry = 0, double rz = 0)
    {
        var pts = new List<TrajectoryPoint>();
        for (int i = 0; i < count; i++)
            pts.Add(TrajectoryPoint.FromXyz(i * stepMm, 0, 0, rx, ry, rz));
        return pts;
    }

    [Fact]
    public void EmptyTrajectoryGivesEmptyProgram()
    {
        var r = ContourToProgram.Build(new List<TrajectoryPoint>());
        Assert.Empty(r.Waypoints);
        Assert.Empty(r.Operations);
        Assert.Equal(0, r.PathLengthMm);
        Assert.False(r.Truncated);
    }

    [Fact]
    public void NullTrajectoryIsSafe()
    {
        var r = ContourToProgram.Build(null);
        Assert.Empty(r.Waypoints);
    }

    [Fact]
    public void DenseLineIsMergedIntoFewerPoints()
    {
        // 21 точка с шагом 0.25 мм на отрезке 5 мм, допуск 0.5 мм. Шаг и допуск подобраны
        // кратными 0.25 — они представимы в double точно, поэтому счёт детерминированный:
        // принимаются 0 / 0.75 / 1.5 / 2.25 / 3.0 / 3.75 / 4.5, остальные сливаются.
        var r = ContourToProgram.Build(Line(0.25, 21), mergeTolMm: 0.5);

        Assert.Equal(7, r.Waypoints.Count);
        Assert.Equal(14, r.MergedCount);
        Assert.Equal(0.0, r.Waypoints[0].X, 6);
        Assert.Equal(4.5, r.Waypoints[^1].X, 6);
    }

    [Fact]
    public void SpacedPointsAreKept()
    {
        var r = ContourToProgram.Build(Line(5.0, 4), mergeTolMm: 0.5);
        Assert.Equal(4, r.Waypoints.Count);
        Assert.Equal(0, r.MergedCount);
    }

    [Fact]
    public void OrientationSurvivesConversion()
    {
        var pts = new List<TrajectoryPoint>
        {
            TrajectoryPoint.FromXyz(0, 0, 0, 180, 0, 0),
            TrajectoryPoint.FromXyz(20, 0, 0, 180, 0, 0)
        };
        var r = ContourToProgram.Build(pts);

        Assert.Equal(180, r.Waypoints[0].Rx, 6);
        Assert.Equal(0, r.Waypoints[0].Ry, 6);
        Assert.Equal(0, r.Waypoints[0].Rz, 6);
        Assert.Equal(180, r.Waypoints[^1].Rx, 6);
    }

    [Fact]
    public void FirstOpIsApproachAndRestAreLinear()
    {
        var r = ContourToProgram.Build(Line(10, 5));

        Assert.Equal("MoveJ", r.Operations[0].Type);
        Assert.All(r.Operations.Skip(1), op => Assert.Equal("MoveL", op.Type));
        Assert.Equal(5, r.Operations.Count);
    }

    [Fact]
    public void IndicesAreOneBasedAndAligned()
    {
        var r = ContourToProgram.Build(Line(10, 4));

        Assert.Equal(new[] { 1, 2, 3, 4 }, r.Waypoints.Select(w => w.Index));
        Assert.Equal(new[] { 1, 2, 3, 4 }, r.Operations.Select(o => o.Index));
        Assert.Equal(r.Waypoints.Select(w => w.Index), r.Operations.Select(o => o.WaypointIndex));
    }

    [Fact]
    public void SpeedAndAccelFallBackToDefaults()
    {
        var r = ContourToProgram.Build(Line(10, 2), speed: 0, accel: -5);

        Assert.Equal(ContourToProgram.DefaultSpeedMmS, r.Waypoints[0].Speed);
        Assert.Equal(ContourToProgram.DefaultAccelMmS2, r.Waypoints[0].Accel);
        Assert.Equal(ContourToProgram.DefaultSpeedMmS, r.Operations[0].Speed);
    }

    [Fact]
    public void SpeedAndAccelArePropagated()
    {
        var r = ContourToProgram.Build(Line(10, 2), speed: 45, accel: 800);

        Assert.All(r.Waypoints, w => Assert.Equal(45, w.Speed));
        Assert.All(r.Operations, o => Assert.Equal(800, o.Accel));
    }

    [Fact]
    public void MaxPointsTruncatesAndFlags()
    {
        var r = ContourToProgram.Build(Line(10, 50), maxPoints: 10);

        Assert.Equal(10, r.Waypoints.Count);
        Assert.Equal(10, r.Operations.Count);
        Assert.True(r.Truncated);
    }

    [Fact]
    public void MaxPointsZeroMeansNoLimit()
    {
        var r = ContourToProgram.Build(Line(10, 1000), maxPoints: 0);
        Assert.Equal(1000, r.Waypoints.Count);
        Assert.False(r.Truncated);
    }

    [Fact]
    public void FullTrajectoryUnderLimitIsNotMarkedTruncated()
    {
        var r = ContourToProgram.Build(Line(10, 3), maxPoints: 10);
        Assert.False(r.Truncated);
    }

    [Fact]
    public void ZeroTolerancesDisableMerging()
    {
        var r = ContourToProgram.Build(Line(0.01, 100), mergeTolMm: 0, mergeTolDeg: 0);
        Assert.Equal(100, r.Waypoints.Count);
        Assert.Equal(0, r.MergedCount);
    }

    [Fact]
    public void OrientationChangePreventsMerging()
    {
        // Точки стоят вплотную, но горелка развёрнута: сшивать их нельзя — это два разных прохода.
        var pts = new List<TrajectoryPoint>
        {
            TrajectoryPoint.FromXyz(0, 0, 0, 180, 0, 0),
            TrajectoryPoint.FromXyz(0.01, 0, 0, 90, 0, 0)
        };
        var r = ContourToProgram.Build(pts, mergeTolMm: 0.5, mergeTolDeg: 0.5);

        Assert.Equal(2, r.Waypoints.Count);
        Assert.Equal(0, r.MergedCount);
    }

    [Fact]
    public void ClosedCircleProgramStartsAndEndsAtSamePoint()
    {
        var traj = ContourToolpath.BuildCircle(0, 0, 50, 5.0);
        var r = ContourToProgram.Build(traj, mergeTolMm: 0.5);

        Assert.True(r.Waypoints.Count > 2);
        Assert.Equal(r.Waypoints[0].X, r.Waypoints[^1].X, 6);
        Assert.Equal(r.Waypoints[0].Y, r.Waypoints[^1].Y, 6);
    }

    [Fact]
    public void PathLengthMatchesSumOfSegments()
    {
        var r = ContourToProgram.Build(Line(10, 5));
        Assert.Equal(40.0, r.PathLengthMm, 6);
    }

    [Fact]
    public void PathLengthIgnoresMergedDuplicates()
    {
        // 11 точек с шагом 0.5 мм на отрезке 5 мм, допуск 1.0 мм: принимаются
        // 0 / 1.5 / 3.0 / 4.5. Длина считается по принятым точкам — 4.5 мм, а не 5.
        var r = ContourToProgram.Build(Line(0.5, 11), mergeTolMm: 1.0);
        Assert.Equal(4, r.Waypoints.Count);
        Assert.Equal(7, r.MergedCount);
        Assert.Equal(4.5, r.PathLengthMm, 6);
    }

    [Fact]
    public void AngleDeltaWrapsToShortestWay()
    {
        Assert.Equal(20, ContourToProgram.AngleDeltaDeg(10, 350), 6);
        Assert.Equal(-20, ContourToProgram.AngleDeltaDeg(350, 10), 6);
        Assert.Equal(160, ContourToProgram.AngleDeltaDeg(-190, 10), 6);
        Assert.Equal(0, ContourToProgram.AngleDeltaDeg(0, 360), 6);
    }

    [Fact]
    public void NullPointsInsideTrajectoryAreSkipped()
    {
        var pts = new List<TrajectoryPoint> { null!, TrajectoryPoint.FromXyz(0, 0, 0), TrajectoryPoint.FromXyz(10, 0, 0) };
        var r = ContourToProgram.Build(pts);

        Assert.Equal(2, r.Waypoints.Count);
        Assert.Equal(new[] { 1, 2 }, r.Waypoints.Select(w => w.Index));
    }
}
