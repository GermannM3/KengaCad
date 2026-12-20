using System;
using Xunit;

namespace KengaCAD.Tests;

public class MotionTimelineTests
{
    [Fact]
    public void UniformMotionWithoutAccelSplitsEvenly()
    {
        // Без ускорения путь 400 мм, 100 мм/с → шаги по 100 мм за 1 с каждый.
        var t = MotionTimeline.StepEndTimes(4, 400, 100, 0);
        Assert.Equal(4, t.Length);
        Assert.Equal(1.0, t[0], 9);
        Assert.Equal(2.0, t[1], 9);
        Assert.Equal(3.0, t[2], 9);
        Assert.Equal(4.0, t[3], 9);
    }

    [Fact]
    public void LastStepMatchesTravelTime()
    {
        foreach (var (dist, v, a) in new[] { (400.0, 100.0, 300.0), (50.0, 500.0, 2000.0), (1200.0, 800.0, 1500.0) })
        {
            var t = MotionTimeline.StepEndTimes(10, dist, v, a);
            double expected = MotionProfile.TravelTime(dist, v, a);
            Assert.Equal(expected, t[^1], 9);
        }
    }

    [Fact]
    public void StepsAreMonotonicallyIncreasing()
    {
        var t = MotionTimeline.StepEndTimes(20, 300, 150, 900);
        for (int i = 1; i < t.Length; i++)
            Assert.True(t[i] > t[i - 1], $"шаг {i}: {t[i]} не больше {t[i - 1]}");
    }

    [Fact]
    public void TriangularProfileIsSymmetricAtHalf()
    {
        // Короткий путь: разгона на полную скорость не хватает, профиль треугольный.
        // На середине пути время обязано быть ровно половиной общего.
        double dist = 20, v = 300, a = 3000; // dAcc = 15 мм > d/2 → треугольник
        Assert.True(MotionProfile.IsTriangular(dist, v, a));
        double total = MotionProfile.TravelTime(dist, v, a);
        Assert.Equal(total / 2.0, MotionTimeline.TimeAtDistance(dist / 2.0, dist, v, a), 9);
    }

    [Fact]
    public void TrapezoidSpendsTimeAtCruiseSpeed()
    {
        // На плато скорость постоянна: прирост времени на равный отрезок одинаков.
        double dist = 1000, v = 100, a = 200; // dAcc = 25 мм
        double t1 = MotionTimeline.TimeAtDistance(400, dist, v, a);
        double t2 = MotionTimeline.TimeAtDistance(500, dist, v, a);
        double t3 = MotionTimeline.TimeAtDistance(600, dist, v, a);
        Assert.Equal(1.0, t2 - t1, 9);
        Assert.Equal(1.0, t3 - t2, 9);
    }

    [Fact]
    public void ZeroDistanceOrSpeedGivesZeroTimes()
    {
        var zeroDist = MotionTimeline.StepEndTimes(5, 0, 100, 300);
        Assert.Equal(5, zeroDist.Length);
        Assert.All(zeroDist, x => Assert.Equal(0, x));

        var zeroSpeed = MotionTimeline.StepEndTimes(5, 100, 0, 300);
        Assert.All(zeroSpeed, x => Assert.Equal(0, x));

        Assert.Empty(MotionTimeline.StepEndTimes(0, 100, 100, 300));
    }

    [Fact]
    public void TotalMsMatchesTravelTime()
    {
        double ms = MotionTimeline.TotalMs(8, 200, 250, 500);
        Assert.Equal(MotionProfile.TravelTime(200, 250, 500) * 1000.0, ms, 6);
    }
}
