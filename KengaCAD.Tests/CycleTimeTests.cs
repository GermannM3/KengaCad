using System;
using System.Collections.Generic;

namespace KengaCAD.Tests;

/// <summary>
/// Профиль движения и оценка времени цикла. Ключевой инвариант: время перемещения
/// никогда не может быть меньше «путь / предельная скорость», потому что разгон и
/// торможение требуют времени. Наивная оценка dist/speed этот инвариант нарушала.
/// </summary>
public class MotionProfileTests
{
    [Fact]
    public void TravelTime_ZeroDistance_IsZero()
    {
        Assert.Equal(0.0, MotionProfile.TravelTime(0, 100, 300), 9);
    }

    [Fact]
    public void TravelTime_LongMove_IsTrapezoid()
    {
        // Длинный путь: разгон + постоянная + торможение → t = d/v + v/a.
        double d = 10000, v = 100, a = 300;
        double expected = d / v + v / a;
        Assert.Equal(expected, MotionProfile.TravelTime(d, v, a), 6);
        Assert.False(MotionProfile.IsTriangular(d, v, a));
        Assert.Equal(v, MotionProfile.PeakSpeed(d, v, a), 6);
    }

    [Fact]
    public void TravelTime_ShortMove_IsTriangular()
    {
        // Короткий путь: робот не успевает разогнаться → t = 2·sqrt(d/a).
        double d = 10, v = 1000, a = 100;
        double expected = 2.0 * Math.Sqrt(d / a);
        Assert.True(MotionProfile.IsTriangular(d, v, a));
        Assert.Equal(expected, MotionProfile.TravelTime(d, v, a), 6);
        // Пиковая скорость ниже предельной и равна sqrt(a·d).
        Assert.Equal(Math.Sqrt(a * d), MotionProfile.PeakSpeed(d, v, a), 6);
        Assert.True(MotionProfile.PeakSpeed(d, v, a) < v);
    }

    [Fact]
    public void TravelTime_NeverFasterThanConstantVelocity()
    {
        // Инвариант: t >= d / vMax при любых параметрах.
        foreach (double d in new[] { 0.5, 5, 10, 50, 200, 1500, 40000 })
            foreach (double v in new[] { 10, 100, 500, 2000 })
                foreach (double a in new[] { 50, 300, 1500, 10000 })
                {
                    double t = MotionProfile.TravelTime(d, v, a);
                    Assert.True(t >= d / v - 1e-9,
                        $"t={t:F6} с быстрее равномерного d/v={d / v:F6} (d={d}, v={v}, a={a})");
                }
    }

    [Fact]
    public void TravelTime_MonotonicInDistance()
    {
        double prev = -1;
        foreach (double d in new[] { 0.0, 1, 5, 10, 25, 50, 100, 500, 2000, 10000 })
        {
            double t = MotionProfile.TravelTime(d, 120, 300);
            Assert.True(t >= prev, $"время не монотонно по пути: d={d}, t={t} < {prev}");
            prev = t;
        }
    }

    [Fact]
    public void TravelTime_HigherAccel_IsNeverSlower()
    {
        double prev = double.MaxValue;
        foreach (double a in new[] { 100.0, 300.0, 800.0, 2000.0, 5000.0 })
        {
            double t = MotionProfile.TravelTime(150, 150, a);
            Assert.True(t <= prev + 1e-9, $"рост ускорения замедлил движение: a={a}, t={t}");
            prev = t;
        }
    }

    [Fact]
    public void TravelTime_NoAccel_FallsBackToUniformMotion()
    {
        // Ускорение не задано → равномерное движение d/v (а не деление на ноль).
        Assert.Equal(2.0, MotionProfile.TravelTime(200, 100, 0), 9);
        Assert.Equal(2.0, MotionProfile.TravelTime(200, 100, -5), 9);
    }

    [Fact]
    public void TravelTime_NoSpeed_IsZero()
    {
        Assert.Equal(0.0, MotionProfile.TravelTime(500, 0, 300), 9);
    }

    [Fact]
    public void TravelTime_IsSymmetricInDistanceSign()
    {
        Assert.Equal(MotionProfile.TravelTime(250, 120, 300),
                     MotionProfile.TravelTime(-250, 120, 300), 9);
    }
}

public class CycleTimeTests
{
    private static List<ProgramWaypoint> Line(params double[] xs)
    {
        var wps = new List<ProgramWaypoint>();
        for (int i = 0; i < xs.Length; i++)
            wps.Add(new ProgramWaypoint { Index = i + 1, X = xs[i], Y = 0, Z = 500 });
        return wps;
    }

    private static List<ProgramOperation> Moves(int count, double speed, double accel, string type = "MoveL")
    {
        var ops = new List<ProgramOperation>();
        for (int i = 1; i <= count; i++)
            ops.Add(new ProgramOperation { Index = i, Type = type, WaypointIndex = i, Speed = speed, Accel = accel });
        return ops;
    }

    [Fact]
    public void ShortMoves_AccelDominated_VsNaiveEstimate()
    {
        // Перемещение 10 мм на 100 мм/с: наивно 0.1 с, физически — треугольный профиль.
        var wps = new List<ProgramWaypoint>
        {
            new() { Index = 1, X = 0, Y = 0, Z = 500 },
            new() { Index = 2, X = 10, Y = 0, Z = 500 }
        };
        var ops = new List<ProgramOperation>
        {
            new() { Index = 1, Type = "MoveL", WaypointIndex = 1, Speed = 100, Accel = 300 },
            new() { Index = 2, Type = "MoveL", WaypointIndex = 2, Speed = 100, Accel = 300 }
        };
        double t = ProgramValidator.EstimateCycleTime(wps, ops);
        double naive = 10.0 / 100.0;
        Assert.True(t > 3 * naive, $"ускорение не учтено: t={t:F4} с, наивно={naive:F4} с");
        Assert.Equal(2.0 * Math.Sqrt(10.0 / 300.0), t, 6);
    }

    [Fact]
    public void HigherAccel_ShortensCycle()
    {
        var wps = Line(0, 150);
        double slow = ProgramValidator.EstimateCycleTime(wps, Moves(2, 150, 200));
        double fast = ProgramValidator.EstimateCycleTime(wps, Moves(2, 150, 3000));
        Assert.True(fast < slow, $"ускорение не повлияло на цикл: {slow:F4} → {fast:F4}");
    }

    [Fact]
    public void LongerPath_LengthensCycle()
    {
        double near = ProgramValidator.EstimateCycleTime(Line(0, 100), Moves(2, 120, 300));
        double far = ProgramValidator.EstimateCycleTime(Line(0, 900), Moves(2, 120, 300));
        Assert.True(far > near);
    }

    [Fact]
    public void WaitAndIo_AddFixedTime()
    {
        var wps = Line(0, 0); // нулевое перемещение, чтобы изолировать WAIT/IO
        var ops = Moves(2, 120, 300);
        ops.Add(new ProgramOperation { Index = 3, Type = "Wait", WaypointIndex = 1, WaitMs = 1000 });
        ops.Add(new ProgramOperation { Index = 4, Type = "Io", WaypointIndex = 1 });
        double t = ProgramValidator.EstimateCycleTime(wps, ops);
        Assert.True(t >= 1.0, $"WAIT не учтён: t={t:F4}");
        Assert.True(t >= 1.05, $"IO не учтён: t={t:F4}");
    }

    [Fact]
    public void WaypointSpeedUsedWhenOperationSpeedMissing()
    {
        var wps = new List<ProgramWaypoint>
        {
            new() { Index = 1, X = 0, Y = 0, Z = 500, Speed = 50, Accel = 300 },
            new() { Index = 2, X = 600, Y = 0, Z = 500, Speed = 50, Accel = 300 }
        };
        var ops = new List<ProgramOperation>
        {
            new() { Index = 1, Type = "MoveL", WaypointIndex = 1, Speed = 0, Accel = 0 },
            new() { Index = 2, Type = "MoveL", WaypointIndex = 2, Speed = 0, Accel = 0 }
        };
        double t = ProgramValidator.EstimateCycleTime(wps, ops);
        // Скорость 0 делила бы на ноль/игнорировалась; обязана подставиться скорость точки.
        Assert.True(double.IsFinite(t) && t > 0, $"скорость точки не подставилась: t={t}");
        Assert.Equal(MotionProfile.TravelTime(600, 50, 300), t, 6);
    }

    [Fact]
    public void StartPosition_AlsoCountsHomeToFirstPoint()
    {
        // Со стартовой позицией добавляется переход home → первая точка программы.
        var wps = Line(0, 400);
        var ops = Moves(2, 120, 300);
        double withoutStart = ProgramValidator.EstimateCycleTime(wps, ops);
        double withStart = ProgramValidator.EstimateCycleTime(wps, ops, (-200, 0, 500));
        Assert.True(withStart > withoutStart,
            $"стартовая позиция не учтена: {withoutStart:F4} → {withStart:F4}");
        // Разница — ровно профиль на пути 200 мм.
        Assert.Equal(withoutStart + MotionProfile.TravelTime(200, 120, 300), withStart, 6);
    }

    [Fact]
    public void DemoCell_CycleTimeIsPhysicallyPlausible()
    {
        var scene = WorkcellScene.CreateDefaultDemo();
        double t = ProgramValidator.EstimateCycleTime(scene.Program!.Waypoints, scene.Program.Operations);
        Assert.True(t > 0 && double.IsFinite(t));

        // Нижняя граница физики: не быстрее равномерного движения на полной скорости.
        double lowerBound = 0;
        (double X, double Y, double Z) cur = (0, 0, 0);
        bool first = true;
        foreach (var op in scene.Program.Operations)
        {
            var type = (op.Type ?? "").ToUpperInvariant();
            if (type is "WAIT" or "IO") continue;
            var wp = scene.Program.Waypoints.Find(w => w.Index == op.WaypointIndex);
            if (wp == null) continue;
            if (!first)
            {
                double d = Math.Sqrt(Math.Pow(wp.X - cur.X, 2) + Math.Pow(wp.Y - cur.Y, 2) + Math.Pow(wp.Z - cur.Z, 2));
                lowerBound += d / Math.Max(1.0, op.Speed > 0 ? op.Speed : wp.Speed);
            }
            first = false;
            cur = (wp.X, wp.Y, wp.Z);
        }
        Assert.True(t >= lowerBound - 1e-6,
            $"время цикла {t:F3} с быстрее равномерного движения {lowerBound:F3} с");

        // Измеряемый эффект учёта ускорения: наивная оценка «путь/скорость» занижает цикл.
        TestSink.Log($"Demo cell cycle: профиль={t:F2} с, наивно(dist/v)={lowerBound:F2} с, " +
                     $"занижение было в {t / lowerBound:F2}×");
    }
}
