using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD.Tests;

/// <summary>
/// Компенсация контура: зазор резака/горелки и припуск. Проверяется направление «наружу»
/// независимо от обхода чертежа, сохранение высоты и ориентации инструмента и ограничение
/// miter-стыка на разворотах, где наивный расчёт уводит вершину на метры.
/// </summary>
public class ContourOffsetTests
{
    private static List<TrajectoryPoint> Sq(double z = 0, double rx = 0) => new()
    {
        TrajectoryPoint.FromXyz(0, 0, z, rx, 0, 0),
        TrajectoryPoint.FromXyz(100, 0, z, rx, 0, 0),
        TrajectoryPoint.FromXyz(100, 100, z, rx, 0, 0),
        TrajectoryPoint.FromXyz(0, 100, z, rx, 0, 0),
        TrajectoryPoint.FromXyz(0, 0, z, rx, 0, 0)
    };

    private static (double MinX, double MaxX, double MinY, double MaxY) BBox(List<TrajectoryPoint> pts)
        => (pts.Min(p => p.X), pts.Max(p => p.X), pts.Min(p => p.Y), pts.Max(p => p.Y));

    private static double Dist(double x, double y) => Math.Sqrt(x * x + y * y);

    [Fact]
    public void NullAndEmptyAreSafe()
    {
        Assert.Empty(ContourOffset.Offset(null, 10, closed: true));
        Assert.Empty(ContourOffset.Apply(new List<TrajectoryPoint>(), 10));
    }

    [Fact]
    public void ZeroDistanceReturnsCopy()
    {
        var src = Sq();
        var r = ContourOffset.Apply(src, 0);

        Assert.Equal(5, r.Count);
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(src[i].X, r[i].X, 9);
            Assert.Equal(src[i].Y, r[i].Y, 9);
        }
        Assert.NotSame(src, r);
    }

    [Fact]
    public void ClosedSquareGrowsOutward()
    {
        var r = ContourOffset.Apply(Sq(), 10);
        var b = BBox(r);

        Assert.Equal(-10, b.MinX, 6);
        Assert.Equal(110, b.MaxX, 6);
        Assert.Equal(-10, b.MinY, 6);
        Assert.Equal(110, b.MaxY, 6);
    }

    [Fact]
    public void NegativeDistanceShrinksInward()
    {
        var r = ContourOffset.Apply(Sq(), -10);
        var b = BBox(r);

        Assert.Equal(10, b.MinX, 6);
        Assert.Equal(90, b.MaxX, 6);
    }

    [Fact]
    public void ClockwiseContourOffsetsOutwardToo()
    {
        // Тот же квадрат, обход по часовой: «наружу» обязано остаться наружу, иначе знак
        // компенсации зависел бы от того, как пользователь обвёл деталь.
        var cw = new List<TrajectoryPoint>
        {
            TrajectoryPoint.FromXyz(0, 0, 0), TrajectoryPoint.FromXyz(0, 100, 0),
            TrajectoryPoint.FromXyz(100, 100, 0), TrajectoryPoint.FromXyz(100, 0, 0),
            TrajectoryPoint.FromXyz(0, 0, 0)
        };
        Assert.True(ContourOffset.SignedAreaMm2(cw) < 0);

        var b = BBox(ContourOffset.Apply(cw, 10));
        Assert.Equal(-10, b.MinX, 6);
        Assert.Equal(110, b.MaxX, 6);
    }

    [Fact]
    public void MiterCornerKeepsRightAngleShape()
    {
        var r = ContourOffset.Apply(Sq(), 10);
        // Для прямого угла miter-стык уходит на (d, d) от вершины.
        Assert.Equal(-10, r[0].X, 6);
        Assert.Equal(-10, r[0].Y, 6);
        Assert.Equal(110, r[1].X, 6);
        Assert.Equal(-10, r[1].Y, 6);
    }

    [Fact]
    public void HeightAndToolAttitudeArePreserved()
    {
        var r = ContourOffset.Apply(Sq(z: 25, rx: 180), 5);

        Assert.All(r, p => Assert.Equal(25, p.Z, 9));
        Assert.All(r, p => Assert.Equal(180, p.Rx, 9));
        Assert.Equal(0, r[0].Ry, 9);
        Assert.Equal(0, r[0].Rz, 9);
    }

    [Fact]
    public void OpenContourKeepsEveryPoint()
    {
        var line = new List<TrajectoryPoint>
        {
            TrajectoryPoint.FromXyz(0, 0, 0), TrajectoryPoint.FromXyz(50, 0, 0),
            TrajectoryPoint.FromXyz(50, 50, 0), TrajectoryPoint.FromXyz(100, 50, 0)
        };
        Assert.Equal(line.Count, ContourOffset.Apply(line, 3).Count);
    }

    [Fact]
    public void ClosedDuplicateTailIsKeptAsTheClosingPoint()
    {
        // Дубль первой точки — не вершина для расчёта нормалей, но в результате он
        // нужен: вместе с ним пропадает замыкающий отрезок и робот не возвращается в старт.
        var r = ContourOffset.Apply(Sq(), 3);
        Assert.Equal(5, r.Count);
        Assert.Equal(-3, r[0].X, 6);
        Assert.Equal(-3, r[0].Y, 6);
        // Замыкающая точка смещена тем же вектором, что и первая.
        Assert.Equal(r[0].X, r[^1].X, 9);
        Assert.Equal(r[0].Y, r[^1].Y, 9);
    }

    [Fact]
    public void OpenLineShiftsPerpendicular()
    {
        var line = new List<TrajectoryPoint>
        {
            TrajectoryPoint.FromXyz(0, 0, 0),
            TrajectoryPoint.FromXyz(100, 0, 0)
        };
        var r = ContourOffset.Apply(line, 5);

        Assert.Equal(0, r[0].X, 6);
        Assert.Equal(-5, r[0].Y, 6);
        Assert.Equal(100, r[1].X, 6);
        Assert.Equal(-5, r[1].Y, 6);
    }

    [Fact]
    public void SharpReversalIsCappedByMiterLimit()
    {
        // Почти разворот: без ограничения miter-стык уехал бы на метры.
        var needle = new List<TrajectoryPoint>
        {
            TrajectoryPoint.FromXyz(0, 0, 0),
            TrajectoryPoint.FromXyz(100, 0, 0),
            TrajectoryPoint.FromXyz(0, 0.1, 0)
        };

        var capped = ContourOffset.Offset(needle, 10, closed: false, miterLimit: 5)[1];
        Assert.Equal(50, Dist(capped.X - 100, capped.Y), 3);

        var free = ContourOffset.Offset(needle, 10, closed: false, miterLimit: 0)[1];
        Assert.True(Dist(free.X - 100, free.Y) > 1000);
    }

    [Fact]
    public void CircleGrowsByOffsetRadius()
    {
        var circle = ContourToolpath.BuildCircle(0, 0, 50, 5.0);
        var r = ContourOffset.Apply(circle, 5);

        // Замыкающий дубль сохранён: количество точек не изменилось.
        Assert.Equal(circle.Count, r.Count);
        // Правильный многоугольник: miter чуть длиннее радиуса (cos(π/63) ≈ 0.999), допуск 0.5 мм.
        foreach (var p in r)
            Assert.True(Math.Abs(Dist(p.X, p.Y) - 55) < 0.5, $"r={Dist(p.X, p.Y)}");
    }

    [Fact]
    public void CircleShrinksInward()
    {
        var r = ContourOffset.Apply(ContourToolpath.BuildCircle(0, 0, 50, 5.0), -5);

        foreach (var p in r)
            Assert.True(Math.Abs(Dist(p.X, p.Y) - 45) < 0.5, $"r={Dist(p.X, p.Y)}");
    }

    [Fact]
    public void IsClosedDetectsMatchingEndpoints()
    {
        Assert.True(ContourOffset.IsClosed(Sq()));
        Assert.False(ContourOffset.IsClosed(new List<TrajectoryPoint>
        {
            TrajectoryPoint.FromXyz(0, 0, 0), TrajectoryPoint.FromXyz(10, 0, 0)
        }));
        Assert.False(ContourOffset.IsClosed(null));
        Assert.False(ContourOffset.IsClosed(new List<TrajectoryPoint>()));
    }

    [Fact]
    public void SignedAreaSignsFollowWinding()
    {
        Assert.Equal(10000, ContourOffset.SignedAreaMm2(Sq()), 6);
        Assert.True(ContourOffset.SignedAreaMm2(new List<TrajectoryPoint>
        {
            TrajectoryPoint.FromXyz(0, 0, 0), TrajectoryPoint.FromXyz(0, 100, 0),
            TrajectoryPoint.FromXyz(100, 100, 0), TrajectoryPoint.FromXyz(100, 0, 0)
        }) < 0);
        Assert.Equal(0, ContourOffset.SignedAreaMm2(new List<TrajectoryPoint>()));
    }

    [Fact]
    public void OffsetThenShrinkReturnsToOriginal()
    {
        var src = Sq();
        var out1 = ContourOffset.Offset(src, 8, closed: true);
        var back = ContourOffset.Offset(out1, -8, closed: true);

        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(src[i].X, back[i].X, 6);
            Assert.Equal(src[i].Y, back[i].Y, 6);
        }
    }

    [Fact]
    public void ApplyOnOpenContourIsDeterministic()
    {
        // незамкнутый контур: Apply дважды подряд обязан давать один и тот же сдвиг
        var line = new List<TrajectoryPoint>
        {
            TrajectoryPoint.FromXyz(0, 0, 0), TrajectoryPoint.FromXyz(100, 0, 0)
        };
        var once = ContourOffset.Apply(line, 5);
        var twice = ContourOffset.Apply(once, 5);

        // Правая нормаль направления +X — это −Y, поэтому сдвиг уходит вниз.
        Assert.Equal(-5, once[0].Y, 6);
        Assert.Equal(-10, twice[0].Y, 6);
    }
}
