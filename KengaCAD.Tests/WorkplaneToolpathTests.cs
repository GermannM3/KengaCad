using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD.Tests;

/// <summary>
/// Перенос 2D-чертежа в мир робота: рабочая плоскость, высота и ориентация инструмента.
///
/// Ориентация проверяется НЕЗАСИМЫМ способом: в тесте заново считается R = Rz·Ry·Rx
/// (конвенция, которую использует RobotKinematics.RpyDegToRot3), и ось Z инструмента
/// сравнивается с ожидаемым направлением. Так тест не наследует ошибку реализации.
/// </summary>
public class WorkplaneToolpathTests
{
    /// <summary>Независимый пересчёт оси Z инструмента из RPY (ZYX-конвенция).</summary>
    private static (double X, double Y, double Z) ZAxisFromRpy(double rx, double ry, double rz)
    {
        double a = rx * Math.PI / 180, b = ry * Math.PI / 180, c = rz * Math.PI / 180;
        double cx = Math.Cos(a), sx = Math.Sin(a);
        double cy = Math.Cos(b), sy = Math.Sin(b);
        double cz = Math.Cos(c), sz = Math.Sin(c);
        return (cz * sy * cx + sz * sx, sz * sy * cx - cz * sx, cy * cx);
    }

    private static (double X, double Y, double Z) Cross(
        (double X, double Y, double Z) a, (double X, double Y, double Z) b)
        => (a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    private static void AssertUnit(double expectedX, double expectedY, double expectedZ,
        (double X, double Y, double Z) actual)
    {
        Assert.Equal(expectedX, actual.X, 6);
        Assert.Equal(expectedY, actual.Y, 6);
        Assert.Equal(expectedZ, actual.Z, 6);
    }

    [Fact]
    public void ToolZAxis_ForDown_IsWorldMinusZ()
    {
        AssertUnit(0, 0, -1, WorkplaneToolpath.ToolZAxis(WorkPlane.XY, ToolAttitude.Down));
        AssertUnit(0, 0, -1, WorkplaneToolpath.ToolZAxis(WorkPlane.XZ, ToolAttitude.Down));
        AssertUnit(0, 0, -1, WorkplaneToolpath.ToolZAxis(WorkPlane.YZ, ToolAttitude.Down));
    }

    [Fact]
    public void ToolZAxis_Perpendicular_FacesAgainstPlaneNormal()
    {
        // Горелка смотрит на деталь, то есть против нормали плоскости.
        foreach (var plane in new[] { WorkPlane.XY, WorkPlane.XZ, WorkPlane.YZ })
        {
            var n = WorkplaneToolpath.Normal(plane);
            var z = WorkplaneToolpath.ToolZAxis(plane, ToolAttitude.Perpendicular);
            AssertUnit(-n.X, -n.Y, -n.Z, z);
        }
    }

    [Fact]
    public void ToolZAxis_IsUnitVector()
    {
        foreach (var plane in new[] { WorkPlane.XY, WorkPlane.XZ, WorkPlane.YZ })
        foreach (var attitude in new[] { ToolAttitude.Perpendicular, ToolAttitude.Down })
        {
            var z = WorkplaneToolpath.ToolZAxis(plane, attitude);
            double len = Math.Sqrt(z.X * z.X + z.Y * z.Y + z.Z * z.Z);
            Assert.Equal(1.0, len, 9);
        }
    }

    [Fact]
    public void Projection_PreservesRightHandRule()
    {
        // Ключевой инвариант: если он нарушается, чертёж зеркалится и обход контура
        // меняется на обратный — шов пошёл бы в другую сторону.
        foreach (var plane in new[] { WorkPlane.XY, WorkPlane.XZ, WorkPlane.YZ })
        {
            var uAxis = Sub(WorkplaneToolpath.WorldPoint(plane, 1, 0, 0), WorkplaneToolpath.WorldPoint(plane, 0, 0, 0));
            var vAxis = Sub(WorkplaneToolpath.WorldPoint(plane, 0, 1, 0), WorkplaneToolpath.WorldPoint(plane, 0, 0, 0));
            AssertUnit(WorkplaneToolpath.Normal(plane).X, WorkplaneToolpath.Normal(plane).Y,
                WorkplaneToolpath.Normal(plane).Z, Cross(uAxis, vAxis));
        }
    }

    [Fact]
    public void Projection_OffsetShiftsAlongNormal()
    {
        var p = WorkplaneToolpath.WorldPoint(WorkPlane.XY, 10, 20, 350);
        Assert.Equal(10, p.X, 9);
        Assert.Equal(20, p.Y, 9);
        Assert.Equal(350, p.Z, 9);

        var pXZ = WorkplaneToolpath.WorldPoint(WorkPlane.XZ, 10, 20, 350);
        Assert.Equal(10, pXZ.X, 9);
        Assert.Equal(350, pXZ.Y, 9);
        Assert.Equal(-20, pXZ.Z, 9);

        var pYZ = WorkplaneToolpath.WorldPoint(WorkPlane.YZ, 10, 20, 350);
        Assert.Equal(350, pYZ.X, 9);
        Assert.Equal(10, pYZ.Y, 9);
        Assert.Equal(20, pYZ.Z, 9);
    }

    [Fact]
    public void Build_PutsContourOnChosenPlaneWithOrientation()
    {
        var contour = new[] { ContourPrimitive.Line(0, 0, 100, 0) };
        var settings = new WorkplaneSettings
        {
            Plane = WorkPlane.XZ,
            Offset = 400,
            Attitude = ToolAttitude.Perpendicular
        };
        var traj = WorkplaneToolpath.Build(contour, 10, settings);

        Assert.True(traj.Count > 5);
        Assert.All(traj, p => Assert.Equal(400, p.Y, 9));
        Assert.All(traj, p => Assert.Equal(90, p.Rx, 9));
        Assert.Equal(0, traj[0].X, 9);
        Assert.Equal(0, traj[0].Z, 9);
        Assert.Equal(100, traj[^1].X, 9);
        Assert.Equal(0, traj[^1].Z, 9);
    }

    [Fact]
    public void Build_CustomAttitude_UsesOperatorAngles()
    {
        var settings = new WorkplaneSettings
        {
            Plane = WorkPlane.XY,
            Attitude = ToolAttitude.Custom,
            Rx = 30, Ry = 15, Rz = 45
        };
        var traj = WorkplaneToolpath.Build(new[] { ContourPrimitive.Line(0, 0, 50, 0) }, 10, settings);
        Assert.All(traj, p =>
        {
            Assert.Equal(30, p.Rx, 9);
            Assert.Equal(15, p.Ry, 9);
            Assert.Equal(45, p.Rz, 9);
        });
    }

    [Fact]
    public void Build_DefaultSettings_KeepContourPlanarAtZ0()
    {
        var traj = WorkplaneToolpath.Build(new[] { ContourPrimitive.Line(0, 0, 50, 0) }, 10);
        Assert.All(traj, p => Assert.Equal(0, p.Z, 9));
        Assert.All(traj, p => Assert.Equal(180, p.Rx, 9));
    }

    [Fact]
    public void Build_StepIsRespectedOnPlane()
    {
        // Дискретизация идёт в координатах чертежа, поэтому шаг сохраняется и после проекции.
        var traj = WorkplaneToolpath.Build(new[] { ContourPrimitive.Circle(0, 0, 40) }, 5);
        for (int i = 1; i < traj.Count; i++)
        {
            double d = Math.Sqrt(
                Math.Pow(traj[i].X - traj[i - 1].X, 2) +
                Math.Pow(traj[i].Y - traj[i - 1].Y, 2) +
                Math.Pow(traj[i].Z - traj[i - 1].Z, 2));
            Assert.True(d <= 5 + 1e-9, $"шаг {d} превышает 5");
        }
    }

    [Fact]
    public void ToolRpy_MatchesIndependentFormula()
    {
        // Реализация и независимый пересчёт в тесте обязаны совпадать.
        foreach (var plane in new[] { WorkPlane.XY, WorkPlane.XZ, WorkPlane.YZ })
        foreach (var attitude in new[] { ToolAttitude.Perpendicular, ToolAttitude.Down })
        {
            var (rx, ry, rz) = WorkplaneToolpath.ToolRpy(plane, attitude);
            AssertUnit(ZAxisFromRpy(rx, ry, rz).X, ZAxisFromRpy(rx, ry, rz).Y, ZAxisFromRpy(rx, ry, rz).Z,
                WorkplaneToolpath.ToolZAxis(plane, attitude));
        }
    }

    private static (double X, double Y, double Z) Sub(
        (double X, double Y, double Z) a, (double X, double Y, double Z) b)
        => (a.X - b.X, a.Y - b.Y, a.Z - b.Z);
}
