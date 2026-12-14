using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD.Tests;

/// <summary>
/// Контур чертежа → траектория TCP.
///
/// Регрессия на реальную дыру: плоские сущности отдавались в симуляцию/экспорт без
/// дискретизации — круг становился одной точкой в центре, дуга терялась. Здесь
/// проверяется, что контур превращается в честный путь с ограниченным шагом.
/// </summary>
public class ContourToolpathTests
{
    [Fact]
    public void Line_StepNeverExceedsLimit_AndEndpointsExact()
    {
        var pts = ContourToolpath.LinePoints(0, 0, 100, 0, 7);
        Assert.Equal(0, pts[0].X, 9);
        Assert.Equal(0, pts[0].Y, 9);
        Assert.Equal(100, pts[^1].X, 9);
        Assert.Equal(0, pts[^1].Y, 9);
        Assert.Equal(16, pts.Count); // ceil(100/7)=15 сегментов → 16 точек (включая обе крайние)

        for (int i = 1; i < pts.Count; i++)
        {
            double d = Math.Sqrt(Math.Pow(pts[i].X - pts[i - 1].X, 2) + Math.Pow(pts[i].Y - pts[i - 1].Y, 2));
            Assert.True(d <= 7 + 1e-9, $"шаг {d} превышает 7");
        }
    }

    [Fact]
    public void Line_DiagonalLengthIsPreserved()
    {
        var pts = ContourToolpath.LinePoints(0, 0, 30, 40, 5); // длина 50
        double total = 0;
        for (int i = 1; i < pts.Count; i++)
            total += Math.Sqrt(Math.Pow(pts[i].X - pts[i - 1].X, 2) + Math.Pow(pts[i].Y - pts[i - 1].Y, 2));
        Assert.Equal(50, total, 6);
    }

    [Fact]
    public void Arc_AllPointsLieOnCircle()
    {
        const double cx = 120, cy = -40, r = 75;
        var pts = ContourToolpath.ArcPoints(cx, cy, r, 30, 90, 5);
        Assert.True(pts.Count > 2);
        foreach (var (x, y) in pts)
            Assert.Equal(r, Math.Sqrt(Math.Pow(x - cx, 2) + Math.Pow(y - cy, 2)), 6);
    }

    [Fact]
    public void Arc_EndpointsMatchAngles()
    {
        var pts = ContourToolpath.ArcPoints(0, 0, 100, 0, 90, 10);
        Assert.Equal(100, pts[0].X, 6);
        Assert.Equal(0, pts[0].Y, 6);
        Assert.Equal(0, pts[^1].X, 6);
        Assert.Equal(100, pts[^1].Y, 6);
    }

    [Fact]
    public void Arc_ChordNeverExceedsStep()
    {
        const double r = 50;
        const double step = 4;
        var pts = ContourToolpath.ArcPoints(0, 0, r, 0, 200, step);
        for (int i = 1; i < pts.Count; i++)
        {
            double d = Math.Sqrt(Math.Pow(pts[i].X - pts[i - 1].X, 2) + Math.Pow(pts[i].Y - pts[i - 1].Y, 2));
            Assert.True(d <= step + 1e-9, $"хорда {d} превышает шаг {step}");
        }
    }

    [Fact]
    public void MaxAngularStep_MatchesChordFormula()
    {
        // Хорда для найденного угла должна равняться заданному шагу (в пределах точности).
        double r = 200, step = 3;
        double dTheta = ContourToolpath.MaxAngularStepDeg(r, step);
        double chord = 2 * r * Math.Sin(dTheta * Math.PI / 360.0);
        Assert.Equal(step, chord, 6);
    }

    [Fact]
    public void MaxAngularStep_CapsAtHalfCircleForHugeStep()
    {
        Assert.Equal(180, ContourToolpath.MaxAngularStepDeg(10, 1000), 9);
    }

    [Fact]
    public void Circle_IsClosedAndDoesNotDrift()
    {
        var pts = ContourToolpath.BuildCircle(0, 0, 40, 5);
        Assert.True(pts.Count > 10);
        Assert.Equal(pts[0].X, pts[^1].X, 9);
        Assert.Equal(pts[0].Y, pts[^1].Y, 9);
        // Первая точка окружности — на угле 0.
        Assert.Equal(40, pts[0].X, 6);
        Assert.Equal(0, pts[0].Y, 6);
    }

    [Fact]
    public void Circle_RadiusIsConstant()
    {
        var pts = ContourToolpath.BuildCircle(15, -25, 33, 4);
        foreach (var p in pts)
            Assert.Equal(33, Math.Sqrt(Math.Pow(p.X - 15, 2) + Math.Pow(p.Y + 25, 2)), 6);
    }

    [Fact]
    public void NegativeSweep_WalksClockwise()
    {
        // Дуга -90°: старт (100,0), конец (0,-100) — направление противоположно плюс-90.
        var pts = ContourToolpath.ArcPoints(0, 0, 100, 0, -90, 10);
        Assert.Equal(0, pts[^1].X, 6);
        Assert.Equal(-100, pts[^1].Y, 6);
    }

    [Fact]
    public void Build_JoinsPrimitivesWithoutDuplicatingSeam()
    {
        var contour = new[]
        {
            ContourPrimitive.Line(0, 0, 50, 0),
            ContourPrimitive.Arc(50, 50, 50, -90, 90), // от (50,0) до (100,50)
        };
        var pts = ContourToolpath.Build(contour, 10, z: 25);

        Assert.Equal(0, pts[0].X, 9);
        Assert.Equal(0, pts[0].Y, 9);
        Assert.Equal(100, pts[^1].X, 6);
        Assert.Equal(50, pts[^1].Y, 6);
        Assert.All(pts, p => Assert.Equal(25, p.Z, 9));

        // Стык (50,0) не должен встречаться дважды подряд.
        for (int i = 1; i < pts.Count; i++)
        {
            double d = Math.Sqrt(Math.Pow(pts[i].X - pts[i - 1].X, 2) + Math.Pow(pts[i].Y - pts[i - 1].Y, 2));
            Assert.True(d > 1e-9, $"дубль точки на позиции {i}");
        }
    }

    [Fact]
    public void Build_CloseLoopReturnsToStart()
    {
        var contour = new[]
        {
            ContourPrimitive.Line(0, 0, 100, 0),
            ContourPrimitive.Line(100, 0, 100, 100),
            ContourPrimitive.Line(100, 100, 0, 100),
        };
        var pts = ContourToolpath.Build(contour, 20, closeLoop: true);
        Assert.Equal(pts[0].X, pts[^1].X, 9);
        Assert.Equal(pts[0].Y, pts[^1].Y, 9);
    }

    [Fact]
    public void DegenerateInputs_ReturnEmptyWithoutThrowing()
    {
        Assert.Empty(ContourToolpath.ArcPoints(0, 0, 0, 0, 90, 5));
        Assert.Empty(ContourToolpath.ArcPoints(0, 0, 10, 0, 0, 5));
        Assert.Empty(ContourToolpath.ArcPoints(0, 0, 10, 0, 90, 0));
        Assert.Empty(ContourToolpath.Build(Array.Empty<ContourPrimitive>(), 5));
        Assert.Empty(ContourToolpath.Build(Array.Empty<ContourPrimitive>(), 5, closeLoop: true));

        // Нулевая линия не теряется — это точка.
        var pt = ContourToolpath.LinePoints(5, 5, 5, 5, 10);
        Assert.Single(pt);
    }

    [Fact]
    public void ZeroStep_LineKeepsEndpointsOnly()
    {
        var pts = ContourToolpath.LinePoints(0, 0, 10, 0, 0);
        Assert.Equal(2, pts.Count);
    }

    [Fact]
    public void PrimitiveGaps_EmptyForConnectedContour()
    {
        var contour = new[]
        {
            ContourPrimitive.Line(0, 0, 100, 0),
            ContourPrimitive.Line(100, 0, 100, 100),
            ContourPrimitive.Line(100, 100, 0, 100),
        };
        Assert.Empty(ContourToolpath.PrimitiveGaps(contour, 20));
    }

    [Fact]
    public void PrimitiveGaps_FindsMisalignedTrace()
    {
        // Обводка не сошлась: вторая линия начинается на 4 мм дальше.
        var contour = new[]
        {
            ContourPrimitive.Line(0, 0, 100, 0),
            ContourPrimitive.Line(104, 0, 104, 100),
        };
        var gaps = ContourToolpath.PrimitiveGaps(contour, 20);

        Assert.Single(gaps);
        Assert.Equal(0, gaps[0].From);
        Assert.Equal(1, gaps[0].To);
        Assert.Equal(4, gaps[0].LengthMm, 9);
    }

    [Fact]
    public void PrimitiveGaps_UsesArcEndpointsNotEverySample()
    {
        // Дуга из 90° радиуса 50: конец — (0, 50). Следующая линия начинается там же.
        var contour = new[]
        {
            ContourPrimitive.Arc(0, 0, 50, 0, 90),
            ContourPrimitive.Line(0, 50, 0, 200),
        };
        Assert.Empty(ContourToolpath.PrimitiveGaps(contour, 1));

        var broken = new[]
        {
            ContourPrimitive.Arc(0, 0, 50, 0, 90),
            ContourPrimitive.Line(0, 60, 0, 200),
        };
        var gaps = ContourToolpath.PrimitiveGaps(broken, 1);
        Assert.Single(gaps);
        Assert.Equal(10, gaps[0].LengthMm, 6);
    }

    [Fact]
    public void PrimitiveGaps_SkipsEmptyPrimitivesAndNullInput()
    {
        Assert.Empty(ContourToolpath.PrimitiveGaps(null, 10));

        // Вырожденная дуга (нулевой радиус) точек не даёт и контур не рвёт.
        var contour = new[]
        {
            ContourPrimitive.Line(0, 0, 10, 0),
            ContourPrimitive.Arc(0, 0, 0, 0, 90),
            ContourPrimitive.Line(10, 0, 20, 0),
        };
        Assert.Empty(ContourToolpath.PrimitiveGaps(contour, 10));
    }
}
