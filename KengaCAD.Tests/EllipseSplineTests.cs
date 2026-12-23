using System;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// EllipseEntity и SplineEntity: геометрия, границы, HitTest, Sample,
/// команды ELLIPSE/SPLINE через CommandProcessor.
/// </summary>
public class EllipseSplineTests
{
    [Fact]
    public void EllipseBoundsAxisAligned()
    {
        var e = new EllipseEntity(new Point2D(0, 0), 10, 5);
        var b = e.GetBounds();
        Assert.Equal(-10, b.MinX, 6);
        Assert.Equal(10, b.MaxX, 6);
        Assert.Equal(-5, b.MinY, 6);
        Assert.Equal(5, b.MaxY, 6);
    }

    [Fact]
    public void EllipseBoundsRotated45()
    {
        var e = new EllipseEntity(new Point2D(0, 0), 10, 0, Math.PI / 4);
        var b = e.GetBounds();
        // Повёрнутый на 45°: ex = ey (симметрия по X и Y)
        Assert.Equal(b.MinX, b.MinY, 6);
        Assert.Equal(b.MaxX, b.MaxY, 6);
    }

    [Fact]
    public void EllipseHitTestOnCurve()
    {
        var e = new EllipseEntity(new Point2D(0, 0), 10, 5);
        Assert.True(e.HitTest(new Point2D(10, 0), 0.5));
        Assert.True(e.HitTest(new Point2D(0, 5), 0.5));
        Assert.False(e.HitTest(new Point2D(0, 0), 0.5)); // центр — не на кривой
        Assert.False(e.HitTest(new Point2D(20, 20), 0.5));
    }

    [Fact]
    public void EllipseGetPointsClosedLoop()
    {
        var e = new EllipseEntity(new Point2D(0, 0), 10, 5);
        var pts = e.GetPoints(8);
        Assert.Equal(8, pts.Count);
        // Все точки на эллипсе
        foreach (var p in pts)
        {
            double v = (p.X / 10) * (p.X / 10) + (p.Y / 5) * (p.Y / 5);
            Assert.Equal(1, v, 6);
        }
    }

    [Fact]
    public void EllipseCommandCreatesEntity()
    {
        var session = new ScriptSession();
        // Центр — точка, полуоси и поворот — числа (AcceptsNumbers)
        var result = session.Execute("ELLIPSE 0,0 10 5 0.785");
        Assert.Equal(CommandOutcome.Done, result.Outcome);
        var e = Assert.Single(session.Document.Entities.OfType<EllipseEntity>());
        Assert.Equal(10, e.MajorRadius, 6);
        Assert.Equal(5, e.MinorRadius, 6);
        Assert.Equal(0.785, e.RotationRad, 6);
    }

    [Fact]
    public void SplineSamplePassesThroughControlPoints()
    {
        var s = new SplineEntity(new[]
        {
            new Point2D(0, 0), new Point2D(10, 0), new Point2D(20, 0)
        });
        var pts = s.Sample(4);
        // Первая и последняя точки кривой совпадают с контрольными
        Assert.Equal(0, pts[0].X, 6);
        Assert.Equal(20, pts[^1].X, 6);
        // Середина — между p1 и p2 (кривая проходит близко к p1)
        Assert.True(pts.Any(p => Math.Abs(p.X - 10) < 1.0));
    }

    [Fact]
    public void SplineCommandCreatesEntity()
    {
        var session = new ScriptSession();
        session.Execute("SPLINE 0,0 10,5 20,0");
        var s = Assert.Single(session.Document.Entities.OfType<SplineEntity>());
        Assert.Equal(3, s.ControlPoints.Count);
    }

    [Fact]
    public void SplineClosedCommand()
    {
        var session = new ScriptSession();
        session.Execute("SPLINE 0,0 10,0 10,10 0,0");
        var s = Assert.Single(session.Document.Entities.OfType<SplineEntity>());
        Assert.True(s.IsClosed);
    }

    [Fact]
    public void SplineHitTestNearCurve()
    {
        var s = new SplineEntity(new[]
        {
            new Point2D(0, 0), new Point2D(10, 0), new Point2D(20, 0)
        });
        Assert.True(s.HitTest(new Point2D(10, 0), 0.5));
        Assert.False(s.HitTest(new Point2D(10, 10), 0.5));
    }
}