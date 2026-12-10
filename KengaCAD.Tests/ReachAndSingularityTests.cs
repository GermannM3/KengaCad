using System;
using System.Collections.Generic;

namespace KengaCAD.Tests;

/// <summary>Рабочий объём (reach) и сингулярность — поведение после исправлений.</summary>
public class ReachAndSingularityTests
{
    private static readonly DhParams[] Gp25 = RobotKinematics.YaskawaGp25;
    private static readonly double[] Min = { -180, -105, -86, -200, -150, -455 };
    private static readonly double[] Max = { 180, 155, 160, 200, 150, 455 };

    [Fact]
    public void Reach_HighButHorizontallyInside_IsNotFalselyRejected()
    {
        // Точка высоко, но горизонтальный радиус 1600 < reach 1730.
        // Старая сферическая проверка (radial3 ≈ 1789 > 1764) ложно отбраковывала её.
        var res = RobotKinematics.CheckReach((1600, 0, 800), Gp25, Min, Max, 1730);
        Assert.DoesNotContain("Вне рабочего объёма", res.Reason);
    }

    [Fact]
    public void Reach_FarHorizontally_IsRejected()
    {
        var res = RobotKinematics.CheckReach((12000, 0, 0), Gp25, Min, Max, 1730);
        Assert.False(res.Reachable);
        Assert.Contains("Вне рабочего объёма", res.Reason);
    }

    [Fact]
    public void Reach_AbsurdlyHigh_IsRejectedByCeiling()
    {
        var res = RobotKinematics.CheckReach((0, 0, 20000), Gp25, Min, Max, 1730);
        Assert.False(res.Reachable);
    }

    [Fact]
    public void Reach_FkGoal_IsReachable()
    {
        // Цель из FK заведомо достижима — CheckReach обязан это подтвердить.
        var goal = RobotKinematics.FkFull(new[] { 15.0, -50, 70, 10, 35, 0 }, Gp25).TcpPos;
        var res = RobotKinematics.CheckReach(goal, Gp25, Min, Max, 1730);
        Assert.True(res.Reachable, res.Reason);
    }

    [Fact]
    public void Singularity_GoodPose_IsNotFlagged()
    {
        // Согнутый локоть + J5=40° — нормальная, маневренная конфигурация.
        var res = RobotKinematics.CheckSingularity(new[] { 0.0, -45, 60, 0, 40, 0 }, Gp25);
        Assert.False(res.Singular, res.Reason);
    }

    [Fact]
    public void Singularity_WristNearZero_IsFlagged()
    {
        var res = RobotKinematics.CheckSingularity(new[] { 0.0, -45, 60, 0, 0.0, 0 }, Gp25);
        Assert.True(res.Singular);
        Assert.Contains("Wrist", res.Reason);
    }

    [Fact]
    public void Singularity_ExtendedElbow_IsFlagged()
    {
        // Grid-search: ищем J2,J3 (при J5=45°, чтобы не сработала wrist-эвристика),
        // при которых manipulability минимальна — это и есть настоящая сингулярность локтя.
        double bestManip = double.MaxValue;
        double bestJ2 = 0, bestJ3 = 0;
        for (double j2 = Min[1] + 10; j2 <= Max[1] - 10; j2 += 10)
            for (double j3 = Min[2] + 10; j3 <= Max[2] - 10; j3 += 10)
            {
                var r = RobotKinematics.CheckSingularity(new[] { 0.0, j2, j3, 0, 45, 0 }, Gp25);
                if (r.JacobianDetProxy < bestManip)
                {
                    bestManip = r.JacobianDetProxy;
                    bestJ2 = j2; bestJ3 = j3;
                }
            }
        var pose = new[] { 0.0, bestJ2, bestJ3, 0.0, 45, 0 };
        var res = RobotKinematics.CheckSingularity(pose, Gp25);
        Assert.True(res.Singular,
            $"мин. manipulability {bestManip:E3} при J2={bestJ2}° J3={bestJ3}° не помечена как сингулярность");
    }

    [Fact]
    public void Singularity_Manipulability_IsNormalized01()
    {
        var good = RobotKinematics.CheckSingularity(new[] { 20.0, -60, 80, 30, 45, 10 }, Gp25);
        Assert.InRange(good.JacobianDetProxy, 0.0, 1.0);
    }
}
