using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD.Tests;

/// <summary>
/// Подход и отход к контуру. Без них программа стартует и финиширует точно на плоскости
/// детали: горелка входит в материал вместо воздуха и остывает на детали в конце.
/// </summary>
public class ContourApproachTests
{
    private static List<TrajectoryPoint> Square() => new()
    {
        TrajectoryPoint.FromXyz(0, 0, 0, 180, 0, 0),
        TrajectoryPoint.FromXyz(100, 0, 0, 180, 0, 0),
        TrajectoryPoint.FromXyz(100, 100, 0, 180, 0, 0),
        TrajectoryPoint.FromXyz(0, 0, 0, 180, 0, 0)
    };

    [Fact]
    public void ZeroApproachKeepsProgramUnchanged()
    {
        var src = ContourToProgram.Build(Square());
        var r = ContourToProgram.WithApproach(src, 0);

        Assert.Equal(src.Waypoints.Count, r.Waypoints.Count);
        Assert.Equal(src.PathLengthMm, r.PathLengthMm, 6);
        Assert.Equal(src.Waypoints.Select(w => w.Z), r.Waypoints.Select(w => w.Z));
    }

    [Fact]
    public void NegativeApproachIsTreatedAsNone()
    {
        var src = ContourToProgram.Build(Square());
        var r = ContourToProgram.WithApproach(src, -20);

        Assert.Equal(src.Waypoints.Count, r.Waypoints.Count);
    }

    [Fact]
    public void ApproachAddsLiftOverStartAndEnd()
    {
        var src = ContourToProgram.Build(Square());
        var r = ContourToProgram.WithApproach(src, 10);

        Assert.Equal(src.Waypoints.Count + 2, r.Waypoints.Count);
        // Подход над стартом и отход над финишем — на заданной высоте.
        Assert.Equal(10, r.Waypoints[0].Z, 6);
        Assert.Equal(10, r.Waypoints[^1].Z, 6);
        // Вторая точка — касание контура: именно она идёт по Material.
        Assert.Equal(0, r.Waypoints[1].Z, 6);
        Assert.Equal(src.Waypoints[0].X, r.Waypoints[0].X, 6);
        Assert.Equal(src.Waypoints[0].Y, r.Waypoints[0].Y, 6);
        Assert.Equal(src.Waypoints[^1].X, r.Waypoints[^1].X, 6);
        Assert.Equal(src.Waypoints[^1].Y, r.Waypoints[^1].Y, 6);
    }

    [Fact]
    public void ToolAttitudeIsCarriedToApproachPoints()
    {
        var src = ContourToProgram.Build(Square());
        var r = ContourToProgram.WithApproach(src, 10);

        Assert.Equal(180, r.Waypoints[0].Rx, 6);
        Assert.Equal(0, r.Waypoints[0].Ry, 6);
        Assert.Equal(0, r.Waypoints[0].Rz, 6);
        Assert.Equal(180, r.Waypoints[^1].Rx, 6);
    }

    [Fact]
    public void FirstOpIsApproachMoveJAndTouchDownIsLinear()
    {
        var src = ContourToProgram.Build(Square());
        var r = ContourToProgram.WithApproach(src, 10);

        Assert.Equal("MoveJ", r.Operations[0].Type);
        Assert.Equal("MoveL", r.Operations[1].Type);
        Assert.Equal("MoveL", r.Operations[^1].Type);
    }

    [Fact]
    public void OperationsStayAlignedWithWaypoints()
    {
        var src = ContourToProgram.Build(Square());
        var r = ContourToProgram.WithApproach(src, 10);

        Assert.Equal(r.Waypoints.Count, r.Operations.Count);
        Assert.Equal(Enumerable.Range(1, r.Waypoints.Count), r.Waypoints.Select(w => w.Index));
        Assert.Equal(Enumerable.Range(1, r.Operations.Count), r.Operations.Select(o => o.Index));
        Assert.Equal(r.Waypoints.Select(w => w.Index), r.Operations.Select(o => o.WaypointIndex));
    }

    [Fact]
    public void PathLengthIncludesApproachLegs()
    {
        var src = ContourToProgram.Build(Square());
        var r = ContourToProgram.WithApproach(src, 10);

        // Два подъёма по 10 мм добавляются к длине контура.
        Assert.Equal(src.PathLengthMm + 20, r.PathLengthMm, 6);
    }

    [Fact]
    public void SpeedAndAccelArePropagatedToApproach()
    {
        var src = ContourToProgram.Build(Square());
        var r = ContourToProgram.WithApproach(src, 10, speed: 60, accel: 500);

        Assert.Equal(60, r.Waypoints[0].Speed);
        Assert.Equal(500, r.Waypoints[0].Accel);
        Assert.Equal(60, r.Operations[0].Speed);
    }

    [Fact]
    public void EmptySourceStaysEmpty()
    {
        var r = ContourToProgram.WithApproach(new ContourToProgramResult(), 10);

        Assert.Empty(r.Waypoints);
        Assert.Empty(r.Operations);
        Assert.Equal(0, r.PathLengthMm);
    }

    [Fact]
    public void NullSourceIsSafe()
    {
        var r = ContourToProgram.WithApproach(null!, 10);
        Assert.Empty(r.Waypoints);
    }

    [Fact]
    public void SinglePointContourGetsApproachAndRetract()
    {
        var src = ContourToProgram.Build(new List<TrajectoryPoint>
        {
            TrajectoryPoint.FromXyz(10, 20, 0, 180, 0, 0)
        });
        var r = ContourToProgram.WithApproach(src, 5);

        Assert.Equal(3, r.Waypoints.Count);
        Assert.Equal(3, r.Operations.Count);
        Assert.Equal(5, r.Waypoints[0].Z, 6);
        Assert.Equal(0, r.Waypoints[1].Z, 6);
        Assert.Equal(5, r.Waypoints[2].Z, 6);
    }

    [Fact]
    public void SourceIsNotMutated()
    {
        var src = ContourToProgram.Build(Square());
        int before = src.Waypoints.Count;
        _ = ContourToProgram.WithApproach(src, 10);

        Assert.Equal(before, src.Waypoints.Count);
        Assert.Equal(before, src.Operations.Count);
    }
}
