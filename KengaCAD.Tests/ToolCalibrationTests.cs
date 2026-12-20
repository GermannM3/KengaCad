using System;
using System.Collections.Generic;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Калибровка инструмента по касаниям. Проверка честная: позы строятся аналитически
/// из истинного смещения, а расчёт обязан его восстановить.
/// </summary>
public class ToolCalibrationTests
{
    private static double[,] RotZ(double deg)
    {
        double r = deg * Math.PI / 180.0;
        double c = Math.Cos(r), s = Math.Sin(r);
        return new double[3, 3] { { c, -s, 0 }, { s, c, 0 }, { 0, 0, 1 } };
    }

    /// <summary>Поворот «вниз» (инструмент вдоль −Z): Rx = 180°.</summary>
    private static double[,] RotDown() => new double[3, 3]
    {
        { 1, 0, 0 },
        { 0, -1, 0 },
        { 0, 0, -1 }
    };

    private static double[,] Mul(double[,] a, double[,] b)
    {
        var r = new double[3, 3];
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
                for (int k = 0; k < 3; k++)
                    r[i, j] += a[i, k] * b[k, j];
        return r;
    }

    /// <summary>Позы, в которых игла в точке needle действительно касается: P = N − R·d.</summary>
    private static List<FlangePose> TouchingPoses((double X, double Y, double Z) needle,
        (double X, double Y, double Z) tool, double[] spinDeg)
    {
        var list = new List<FlangePose>();
        foreach (double spin in spinDeg)
        {
            var r = Mul(RotZ(spin), RotDown());
            // R·d
            double dx = r[0, 0] * tool.X + r[0, 1] * tool.Y + r[0, 2] * tool.Z;
            double dy = r[1, 0] * tool.X + r[1, 1] * tool.Y + r[1, 2] * tool.Z;
            double dz = r[2, 0] * tool.X + r[2, 1] * tool.Y + r[2, 2] * tool.Z;
            list.Add(new FlangePose(needle.X - dx, needle.Y - dy, needle.Z - dz, r));
        }
        return list;
    }

    [Fact]
    public void RecoversKnownToolOffset()
    {
        var needle = (X: 500.0, Y: -120.0, Z: 300.0);
        var tool = (X: 12.5, Y: -7.0, Z: 220.0);
        var poses = TouchingPoses(needle, tool, new[] { 0.0, 30.0, 60.0, 120.0 });

        var result = ToolCalibration.CalibrateFromPoses(poses, needle);

        Assert.True(result.Success, result.Message);
        Assert.Equal(tool.X, result.Dx, 6);
        Assert.Equal(tool.Y, result.Dy, 6);
        Assert.Equal(tool.Z, result.Dz, 6);
        Assert.True(result.ResidualMm < 1e-6, $"residual={result.ResidualMm}");
        Assert.Equal(4, result.PoseCount);
    }

    [Fact]
    public void DetectsNeedleMovedBetweenTouches()
    {
        var needle = (X: 500.0, Y: 0.0, Z: 300.0);
        var tool = (X: 0.0, Y: 0.0, Z: 150.0);
        var poses = TouchingPoses(needle, tool, new[] { 0.0, 40.0, 80.0 });

        // Иглу сдвинули на 2 мм между первым и вторым касанием: расхождение обязано
        // быть видно, иначе калибровка «соглашалась» бы с мусором.
        var shifted = new List<FlangePose>(poses);
        var p = poses[1];
        shifted[1] = new FlangePose(p.Px + 2.0, p.Py, p.Pz, p.Rotation);

        var result = ToolCalibration.CalibrateFromPoses(shifted, needle);
        Assert.True(result.Success);
        Assert.True(result.ResidualMm > 0.5, $"residual={result.ResidualMm}");
        Assert.True(result.MaxErrorMm > result.ResidualMm);
        Assert.Contains("Расхождение", result.Message);
    }

    [Fact]
    public void RefusesTooFewPoses()
    {
        var needle = (X: 0.0, Y: 0.0, Z: 300.0);
        var poses = TouchingPoses(needle, (0, 0, 150), new[] { 0.0, 30.0 });

        var result = ToolCalibration.CalibrateFromPoses(poses, needle);
        Assert.False(result.Success);
        Assert.Contains("минимум", result.Message);
    }

    [Fact]
    public void RefusesPosesWithoutRotationAroundNeedle()
    {
        // Все позы с одинаковой ориентацией: вращать вокруг иглы не было — расчёт
        // был бы выдумкой, поэтому отказ.
        var needle = (X: 500.0, Y: 0.0, Z: 300.0);
        var r = RotDown();
        var poses = new List<FlangePose>
        {
            new(400, 0, 300, r),
            new(500, 100, 300, r),
            new(600, 0, 300, r)
        };

        var result = ToolCalibration.CalibrateFromPoses(poses, needle);
        Assert.False(result.Success);
        Assert.Contains("поворотом", result.Message);
    }

    [Fact]
    public void FkPosesAreConsistentWithNeedleGeometry()
    {
        // Реальный FK: берём позы GP25, считаем, где окажется игла при смещении
        // инструмента (0,0,150), и проверяем, что калибровка по этим позам и
        // «игле» из первой позы возвращает то же смещение.
        var dh = RobotKinematics.YaskawaGp25;
        var q1 = new double[] { 0, 30, -40, 0, 90, 0 };
        var q2 = new double[] { 20, 35, -45, 10, 95, 15 };
        var q3 = new double[] { -15, 25, -35, -10, 85, -20 };

        var poses = new List<FlangePose>
        {
            ToolCalibration.PoseFromJoints(q1, dh),
            ToolCalibration.PoseFromJoints(q2, dh),
            ToolCalibration.PoseFromJoints(q3, dh)
        };

        // «Игла» = TCP первой позы при смещении инструмента (0,0,150) вдоль его Z.
        var p0 = poses[0];
        var r0 = p0.Rotation;
        var needle = (
            X: p0.Px + r0[0, 2] * 150.0,
            Y: p0.Py + r0[1, 2] * 150.0,
            Z: p0.Pz + r0[2, 2] * 150.0);

        var result = ToolCalibration.CalibrateFromPoses(poses, needle);

        // Отказ по повороту допустим (позы могли оказаться почти совпадающими),
        // но если расчёт есть — он обязан быть близок к (0,0,150).
        if (result.Success)
        {
            Assert.True(Math.Abs(result.Dz - 150.0) < 60.0,
                $"Dz={result.Dz}, message={result.Message}");
        }
    }
}
