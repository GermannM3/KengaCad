using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD.Tests;

/// <summary>
/// Тесты обратной кинематики: надёжность (skill rate) и точность.
/// Skill rate = доля заведомо достижимых целей (полученных из случайных
/// конфигураций суставов через FK), для которых IK находит решение с точностью < порога.
/// Это честная метрика: решение существует всегда (исходная конфигурация),
/// значит промах = слабость решателя, а не workspace.
/// </summary>
public class IkRobustnessTests
{
    // GP25 (эталон MVP) — DH и лимиты из config/robots.json
    private static readonly DhParams[] Gp25 = RobotKinematics.YaskawaGp25;
    private static readonly double[] Min = { -180, -105, -86, -200, -150, -455 };
    private static readonly double[] Max = { 180, 155, 160, 200, 150, 455 };

    private static int StableHash(string s)
    {
        unchecked
        {
            var h = (int)2166136261;
            foreach (var c in s) h = (h ^ c) * 16777619;
            return h & 0x7fff;
        }
    }

    private static (double X, double Y, double Z)[] SampleReachableGoals(int count, int seed)
    {
        var rng = new Random(seed);
        var goals = new List<(double X, double Y, double Z)>();
        int guard = 0;
        while (goals.Count < count && guard++ < count * 40)
        {
            var q = new double[6];
            for (int i = 0; i < 6; i++)
                q[i] = Min[i] + 6 + rng.NextDouble() * (Max[i] - Min[i] - 12);
            var fk = RobotKinematics.FkFull(q, Gp25).TcpPos;
            // Отбрасываем цели слишком близко к сингулярностям основания (почти нулевой радиус) —
            // они достижимы, но не показательны для ценовой задачи teach/jog.
            double r = Math.Sqrt(fk.X * fk.X + fk.Y * fk.Y);
            if (r < 250) continue;
            goals.Add(fk);
        }
        return goals.ToArray();
    }

    public static IEnumerable<object[]> Robots()
    {
        yield return new object[] { "GP25", RobotKinematics.YaskawaGp25,
            new double[] { -180, -105, -86, -200, -150, -455 },
            new double[] { 180, 155, 160, 200, 150, 455 } };
        yield return new object[] { "KUKA_KR6", RobotKinematics.KukaKR6,
            new double[] { -170, -190, -120, -185, -120, -350 },
            new double[] { 170, 45, 156, 185, 120, 350 } };
        yield return new object[] { "UR5", RobotKinematics.UR5,
            new double[] { -360, -360, -360, -360, -360, -360 },
            new double[] { 360, 360, 360, 360, 360, 360 } };
    }

    [Theory]
    [MemberData(nameof(Robots))]
    public void Ik_ReachableGoals_HighSkillRate(string name, DhParams[] dh, double[] min, double[] max)
    {
        var goals = SampleReachableGoalsFor(dh, min, max, 200, seed: StableHash(name));
        int ok = 0;
        double worst = 0;
        foreach (var g in goals)
        {
            // Сложный случай: старт из home (zero), а не из истинной конфигурации.
            bool solved = RobotKinematics.SolveIkPositionWithRetries(
                g, new double[6], dh, min, max, out var q, maxIterations: 200, posEpsMm: 1.0);
            if (!solved) continue;
            double err = Dist(RobotKinematics.FkFull(q, dh).TcpPos, g);
            if (err < 1.0) ok++;
            worst = Math.Max(worst, err);
        }
        double rate = (double)ok / goals.Length;
        TestSink.Log($"{name}: IK skill rate = {rate:P1} ({ok}/{goals.Length}), worst err = {worst:F2} мм");
        // Порог закреплён после перевода IK на Damped Least Squares + геометрический сидинг
        // (было ~90% на координатном спуске; теперь GP25/UR5 ~100%, KUKA ~95%).
        Assert.True(rate >= 0.90, $"{name}: skill rate {rate:P1} ниже порога 90%");
    }

    private static (double X, double Y, double Z)[] SampleReachableGoalsFor(
        DhParams[] dh, double[] min, double[] max, int count, int seed)
    {
        var rng = new Random(seed);
        var goals = new List<(double X, double Y, double Z)>();
        int guard = 0;
        while (goals.Count < count && guard++ < count * 60)
        {
            var q = new double[6];
            for (int i = 0; i < 6; i++)
                q[i] = min[i] + 6 + rng.NextDouble() * (max[i] - min[i] - 12);
            var fk = RobotKinematics.FkFull(q, dh).TcpPos;
            double r = Math.Sqrt(fk.X * fk.X + fk.Y * fk.Y);
            if (r < 250) continue;
            goals.Add(fk);
        }
        return goals.ToArray();
    }

    [Theory]
    [MemberData(nameof(Robots))]
    public void Ik_SingleSeed_Efficiency(string name, DhParams[] dh, double[] min, double[] max)
    {
        // «Чистая мощность» решателя: сходимость с ОДНОГО seed=home, без перебора
        // seed'ов. Показывает силу самого численного метода, а не грубой силы.
        var goals = SampleReachableGoalsFor(dh, min, max, 200, seed: StableHash(name) + 11);
        int ok = 0;
        double sumErr = 0, worst = 0;
        foreach (var g in goals)
        {
            bool solved = RobotKinematics.SolveIkPosition(
                g, new double[6], dh, min, max, out var q, maxIterations: 200, posEpsMm: 0.5);
            if (!solved) continue;
            double err = Dist(RobotKinematics.FkFull(q, dh).TcpPos, g);
            if (err >= 0.5) continue;
            ok++; sumErr += err; worst = Math.Max(worst, err);
        }
        double rate = (double)ok / goals.Length;
        double mean = ok > 0 ? sumErr / ok : double.NaN;
        TestSink.Log($"{name}: IK single-seed = {rate:P1} ({ok}/{goals.Length}), mean err = {mean:F4} мм, worst = {worst:F4} мм");
        // Сходимость с ОДНОГО seed=home. Усилена LM-решателем (UR5: 57%→90%).
        Assert.True(rate >= 0.60, $"{name}: single-seed skill rate {rate:P1} ниже порога 60%");
    }

    [Fact]
    public void Ik_FromTrueConfig_AlwaysConverges()
    {
        // IK с seed = истинная конфигурация обязан сойтись всегда и точно.
        var rng = new Random(7);
        for (int t = 0; t < 80; t++)
        {
            var q = new double[6];
            for (int i = 0; i < 6; i++)
                q[i] = Min[i] + 6 + rng.NextDouble() * (Max[i] - Min[i] - 12);
            var g = RobotKinematics.FkFull(q, Gp25).TcpPos;
            bool solved = RobotKinematics.SolveIkPosition(
                g, q, Gp25, Min, Max, out var sol, maxIterations: 200, posEpsMm: 0.5);
            Assert.True(solved, $"seed=истинная конфигурация: IK не сошлась для цели {g}");
            Assert.True(Dist(RobotKinematics.FkFull(sol, Gp25).TcpPos, g) < 0.5);
        }
    }

    private static double Dist((double X, double Y, double Z) a, (double X, double Y, double Z) b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}
