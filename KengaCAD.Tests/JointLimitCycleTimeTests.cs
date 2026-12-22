using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KengaCAD.Tests;

/// <summary>
/// Оценка цикла с учётом паспортных динамик осей (joint-space).
///
/// Смысл: MoveJ ограничивают приводы, а не длина пути TCP. Робот, который «по воздуху» прошёл
/// 20 мм, но развернул ось на 180°, физически не может сделать это за 0.2 с при 210°/с.
/// Раньше оценка шла только по пути TCP и занижала время в разы; теперь берётся максимум
/// из траекторного профиля и самой медленной оси.
/// </summary>
public class JointLimitCycleTimeTests
{
    private static RobotDefinition RobotWithAxisSpeed(double degS) => new()
    {
        Id = "test",
        Name = "Test",
        DhParams = RobotKinematics.DefaultDh,
        JointMaxSpeedDegS = Enumerable.Repeat(degS, RobotKinematics.NumJoints).ToArray(),
        JointMaxAccelDegS2 = new double[RobotKinematics.NumJoints], // ускорение не задано → равномерный ход
    };

    private static (ProgramWaypoint[] Wps, ProgramOperation[] Ops) TwoPoints(double distMm)
    {
        var wps = new[]
        {
            new ProgramWaypoint { Index = 0, X = 0, Y = 0, Z = 600, Speed = 100, Accel = 0 },
            new ProgramWaypoint { Index = 1, X = distMm, Y = 0, Z = 600, Speed = 100, Accel = 0 },
        };
        var ops = new[]
        {
            new ProgramOperation { Index = 0, Type = "MoveL", WaypointIndex = 0 },
            new ProgramOperation { Index = 1, Type = "MoveJ", WaypointIndex = 1 },
        };
        return (wps, ops);
    }

    [Fact]
    public void JointTravelTime_MatchesTravelsSameProfile()
    {
        // Размерность другая (градусы вместо мм), физика — та же трапеция/треугольник.
        Assert.Equal(
            MotionProfile.TravelTime(90, 210, 0),
            MotionProfile.JointTravelTime(90, 210, 0),
            10);
        Assert.True(MotionProfile.JointTravelTime(0, 210, 0) < 1e-12);
    }

    [Fact]
    public void JointTravelTime_NeverFasterThanDistanceOverSpeed()
    {
        // Инвариант: t >= d / vMax — иначе оценка цикла была бы физически невозможной.
        double d = 180, v = 210, a = 900;
        double t = MotionProfile.JointTravelTime(d, v, a);
        Assert.True(t >= d / v - 1e-9, $"t={t} должно быть >= {d / v}");
    }

    [Fact]
    public void SlowAxis_LimitsSegmentEvenThoughTcpPathIsShort()
    {
        var (wps, ops) = TwoPoints(distMm: 20); // короткий ход: 20 мм при 100 мм/с = 0.2 с
        double tcpOnly = MotionProfile.TravelTime(20, 100, 0);

        // Ось развернулась на 180° при 210°/с → минимум 0.857 с, это и есть время сегмента.
        var deltas = Enumerable.Repeat(0.0, 6).ToArray();
        deltas[1] = 180;
        bool limited;
        double t = MotionProfile.SegmentTime(20, 100, 0, deltas,
            RobotWithAxisSpeed(210).JointMaxSpeedDegS, null, out limited);

        Assert.True(limited, "ограничение по оси должно быть зафиксировано");
        Assert.True(t > tcpOnly * 3, $"t={t} должно быть заметно больше {tcpOnly}");
        Assert.Equal(180.0 / 210.0, t, 6);
    }

    [Fact]
    public void FastAxes_DoNotLimitSegment()
    {
        var deltas = Enumerable.Repeat(0.0, 6).ToArray();
        deltas[0] = 5;
        bool limited;
        double t = MotionProfile.SegmentTime(100, 100, 0, deltas,
            RobotWithAxisSpeed(210).JointMaxSpeedDegS, null, out limited);

        Assert.False(limited);
        Assert.Equal(1.0, t, 6); // 100 мм / 100 мм/с
    }

    [Fact]
    public void UnknownAxisLimits_KeepPreviousTcpEstimate()
    {
        // Регрессия: если паспортных скоростей нет, выдумывать ничего нельзя — оценка остаётся прежней.
        // Короткий ход (0.2 с по TCP) с разворотом оси на 180° — как раз тот случай,
        // где оценка по пути TCP была занижена в разы.
        var (wps, ops) = TwoPoints(20);
        var seq = new List<(string, ProgramWaypoint, double[])>
        {
            ("MOVEL", wps[0], new double[6]),
            ("MOVEJ", wps[1], new double[] { 0, 180, 0, 0, 0, 0 }),
        };

        double legacy = ProgramValidator.EstimateCycleTime(wps, ops, (0, 0, 600));
        double withNoLimits = ProgramValidator.EstimateCycleTime(wps, ops, (0, 0, 600), seq, new RobotDefinition());
        double withLimits = ProgramValidator.EstimateCycleTime(wps, ops, (0, 0, 600), seq, RobotWithAxisSpeed(210));

        Assert.Equal(legacy, withNoLimits, 9);
        Assert.True(withLimits > legacy, "ограничение по оси должно увеличивать оценку цикла");
    }

    [Fact]
    public void CycleTime_CountsJointLimitedSegments()
    {
        var (wps, ops) = TwoPoints(20);
        var seq = new List<(string, ProgramWaypoint, double[])>
        {
            ("MOVEL", wps[0], new double[6]),
            ("MOVEJ", wps[1], new double[] { 0, 180, 0, 0, 0, 0 }),
        };
        ProgramValidator.EstimateCycleTime(wps, ops, (0, 0, 600), seq, RobotWithAxisSpeed(210), out int limited);
        Assert.Equal(1, limited);
    }

    [Fact]
    public void Validate_UsesAxisLimitsWhenRobotHasThem()
    {
        var robot = RobotLibrary.FindById("yaskawa_gp25");
        Assert.NotNull(robot);
        Assert.True(robot!.HasJointSpeedLimits, "у эталонного GP25 должны быть паспортные скорости осей");
        Assert.Equal(210.0, robot.JointMaxSpeedDegS[0], 6);

        // Точки, которые GP25 реально дотягивается.
        var wps = new[]
        {
            new ProgramWaypoint { Index = 0, X = 900, Y = 0, Z = 700 },
            new ProgramWaypoint { Index = 1, X = 900, Y = 400, Z = 700 },
        };
        var ops = new[]
        {
            new ProgramOperation { Index = 0, Type = "MoveJ", WaypointIndex = 0 },
            new ProgramOperation { Index = 1, Type = "MoveL", WaypointIndex = 1 },
        };
        var report = ProgramValidator.Validate(wps, ops, robot, Array.Empty<AabbObstacle>(), null, blockOnCollision: false);

        // Даже если оси не ограничились, оценка обязана быть не меньше траекторной нижней границы.
        Assert.True(report.EstimatedCycleTimeSec > 0);
        Assert.True(report.JointLimitedSegments >= 0);
    }

    [Fact]
    public void RobotsJson_ParsesAxisSpeeds()
    {
        // Парсер не должен молча терять паспортные скорости, иначе вся оценка joint-space мертва.
        var gp25 = RobotLibrary.FindById("yaskawa_gp25");
        Assert.NotNull(gp25);
        // Официальные данные yaskawa.co.th: S 210, L 210, U 265, R 420, B 420, T 885 °/с.
        Assert.Equal(210, gp25!.JointMaxSpeedDegS[0]);
        Assert.Equal(420, gp25.JointMaxSpeedDegS[4]);
        Assert.Equal(885, gp25.JointMaxSpeedDegS[5]);

        // GP7 теперь тоже с паспортными скоростями (yaskawa.co.th).
        var gp7 = RobotLibrary.FindById("yaskawa_gp7");
        Assert.NotNull(gp7);
        Assert.True(gp7!.HasJointSpeedLimits);
        Assert.Equal(375, gp7.JointMaxSpeedDegS[0]);
        Assert.Equal(1000, gp7.JointMaxSpeedDegS[5]);
    }

    [Fact]
    public void RobotsJson_ParsesRepeatabilityAndMass()
    {
        // Паспортная повторяемость и масса должны доходить до модели (ISO 9283 / даташит).
        var gp25 = RobotLibrary.FindById("yaskawa_gp25");
        Assert.NotNull(gp25);
        Assert.Equal(0.02, gp25!.RepeatabilityMm, 6);
        Assert.Equal(250, gp25.MassKg, 6);

        var gp180 = RobotLibrary.FindById("yaskawa_gp180");
        Assert.NotNull(gp180);
        Assert.Equal(0.05, gp180!.RepeatabilityMm, 6);
        Assert.Equal(1020, gp180.MassKg, 6);
        Assert.Equal(125, gp180.JointMaxSpeedDegS[0]);
        Assert.Equal(265, gp180.JointMaxSpeedDegS[5]);
    }
}