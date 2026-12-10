using System;
using System.Linq;

namespace KengaCAD.Tests;

/// <summary>Проверки прямой кинематики (Денавит—Хартенберг) на эталонном GP25.</summary>
public class KinematicsFkTests
{
    private static readonly DhParams[] Gp25 = RobotKinematics.YaskawaGp25;

    [Fact]
    public void Fk_Home_MatchesDatasheetTcp()
    {
        // Все суставы в 0: TCP = (1050, 0, -315), горизонтальный радиус 1050.
        var fk = RobotKinematics.FkFull(new double[6], Gp25);
        Assert.Equal(1050.0, fk.TcpPos.X, 3);
        Assert.Equal(0.0, fk.TcpPos.Y, 3);
        Assert.Equal(-315.0, fk.TcpPos.Z, 3);
    }

    [Fact]
    public void Fk_ReturnsBasePlusSixLinkPositions()
    {
        var fk = RobotKinematics.FkFull(new[] { 10.0, -20, 30, 0, 15, 0 }, Gp25);
        Assert.Equal(7, fk.LinkPositions.Count); // база + 6 звеньев
    }

    [Fact]
    public void Fk_J1Rotation_SweepsAroundBaseAxis()
    {
        // J1=+90 и J1=-90 должны давать зеркальные TCP по азимуту (одинаковый радиус).
        var a = RobotKinematics.FkFull(new[] { 90.0, -30, 40, 0, 0, 0 }, Gp25).TcpPos;
        var b = RobotKinematics.FkFull(new[] { -90.0, -30, 40, 0, 0, 0 }, Gp25).TcpPos;
        double ra = Math.Sqrt(a.X * a.X + a.Y * a.Y);
        double rb = Math.Sqrt(b.X * b.X + b.Y * b.Y);
        Assert.Equal(ra, rb, 3);
        Assert.Equal(a.Z, b.Z, 3);
        // Азимуты разные (не вырождено в 0).
        Assert.True(ra > 100);
    }

    [Fact]
    public void Fk_Transform_IsRigidRotation()
    {
        // Столбцы матрицы поворота — ортонормированы (det ≈ 1).
        var fk = RobotKinematics.FkFull(new[] { 25.0, -40, 55, 30, -20, 80 }, Gp25);
        double[,] R = fk.T;
        double det =
            R[0, 0] * (R[1, 1] * R[2, 2] - R[1, 2] * R[2, 1]) -
            R[0, 1] * (R[1, 0] * R[2, 2] - R[1, 2] * R[2, 0]) +
            R[0, 2] * (R[1, 0] * R[2, 1] - R[1, 1] * R[2, 0]);
        Assert.Equal(1.0, det, 3);
    }

    [Fact]
    public void CheckReach_InsideWorkspace_IsReachable()
    {
        var min = new double[] { -180, -105, -86, -200, -150, -455 };
        var max = new double[] { 180, 155, 160, 200, 150, 455 };
        var fk = RobotKinematics.FkFull(new[] { 0.0, -40, 50, 0, 20, 0 }, Gp25).TcpPos;
        var res = RobotKinematics.CheckReach(fk, Gp25, min, max, 1730);
        Assert.True(res.Reachable, res.Reason);
    }

    [Fact]
    public void CheckReach_FarOutside_IsUnreachable()
    {
        var min = new double[] { -180, -105, -86, -200, -150, -455 };
        var max = new double[] { 180, 155, 160, 200, 150, 455 };
        // 12 метров вперёд — заведомо недостижимо для reach 1730.
        var res = RobotKinematics.CheckReach((12000, 0, 0), Gp25, min, max, 1730);
        Assert.False(res.Reachable);
    }
}
