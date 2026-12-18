using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Непрерывное движение в точках траектории — «зона сглаживания».
///
/// Пока зоны нет, робот встаёт в каждой точке контура: след от реза, рывки,
/// у Yaskawa это отдельные CNT в INFORM. Правило живёт в PathBlending, чтобы
/// «где резать угол, а где обязаны встать» проверялось тестом, а не глазами.
/// </summary>
public class PathBlendingTests
{
    [Fact]
    public void FirstAndLastPointsAreAlwaysExact()
    {
        // Подход и конец реза: срезать угол там нельзя ни при каком проценте.
        var d = PathBlending.ForContour(6, percent: 30);

        Assert.True(d[0].IsExact);
        Assert.True(d[^1].IsExact);
    }

    [Fact]
    public void MiddlePointsGetTheZone()
    {
        var d = PathBlending.ForContour(6, percent: 30);

        for (int i = 1; i < d.Length - 1; i++)
        {
            Assert.False(d[i].IsExact, $"точка {i} обязана иметь зону");
            Assert.Equal(30, d[i].Value);
        }
    }

    [Fact]
    public void ZeroPercentMeansExactEverywhere()
    {
        var d = PathBlending.ForContour(8, percent: 0);

        Assert.All(d, x => Assert.True(x.IsExact));
    }

    [Fact]
    public void ShortPathIsNotBlended()
    {
        // На двух точках сглаживать нечего: контроллеру некуда разгоняться.
        Assert.All(PathBlending.ForContour(2, percent: 50), x => Assert.True(x.IsExact));
        Assert.All(PathBlending.ForContour(1, percent: 50), x => Assert.True(x.IsExact));
    }

    [Fact]
    public void EmptyPathDoesNotThrow()
    {
        var d = PathBlending.ForContour(0, percent: 20);
        Assert.Empty(d);
    }

    [Fact]
    public void PercentIsClampedToHundred()
    {
        Assert.Equal(100, PathBlending.ForContour(5, percent: 500)[2].Value);
        Assert.Equal(0, PathBlending.ForContour(5, percent: -50)[0].Value);
        Assert.Equal(0, BlendDecision.Percent(-10).Value);
    }

    [Fact]
    public void ForcedPointsStayExactTogetherWithTheirNeighbours()
    {
        var d = PathBlending.ForContour(8, percent: 25);
        Assert.False(d[3].IsExact);
        Assert.False(d[4].IsExact);

        // Сварка обязана начаться в точке — и сосед, где дуга заканчивается.
        PathBlending.ForceExact(d, new[] { 3 });

        Assert.True(d[3].IsExact);
        Assert.True(d[4].IsExact);
        // Дистанция до следующей зоны сохраняется: точка 5 не задета.
        Assert.False(d[5].IsExact);
    }

    [Fact]
    public void ForcedExactSurvivesEvenWhenPercentIsHigh()
    {
        var d = PathBlending.ForContour(10, percent: 100);
        PathBlending.ForceExact(d, new[] { 7 });

        Assert.True(d[7].IsExact);
        Assert.Equal(100, d[1].Value);
    }

    [Fact]
    public void ForceExactIgnoresOutOfRangeIndexes()
    {
        var d = PathBlending.ForContour(4, percent: 20);

        // Границы и мусор в списке не должны ронять экспорт — программа уходит на робот.
        PathBlending.ForceExact(d, new[] { -5, 99, 2 });
        Assert.True(d[2].IsExact);
        Assert.True(d[3].IsExact);
    }

    [Fact]
    public void ForceExactHandlesEmptyDecisions()
    {
        PathBlending.ForceExact(Array.Empty<BlendDecision>(), new[] { 0, 1 });
        PathBlending.ForceExact(null!, new[] { 0 });
    }
}
