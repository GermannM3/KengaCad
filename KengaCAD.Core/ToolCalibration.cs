using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD;

/// <summary>Поза фланца робота: позиция (мм) и матрица поворота 3×3 (фланец → база).</summary>
public readonly struct FlangePose
{
    public double Px { get; }
    public double Py { get; }
    public double Pz { get; }

    /// <summary>Матрица поворота [row, col], 3×3.</summary>
    public double[,] Rotation { get; }

    public FlangePose(double px, double py, double pz, double[,] rotation)
    {
        Px = px; Py = py; Pz = pz; Rotation = rotation;
    }

    public (double X, double Y, double Z) Position => (Px, Py, Pz);

    /// <summary>Поза из FK: матрица 4×4 → позиция и поворот.</summary>
    public static FlangePose FromFkMatrix(double[,] t)
    {
        var r = new double[3, 3];
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
                r[i, j] = t[i, j];
        return new FlangePose(t[0, 3], t[1, 3], t[2, 3], r);
    }
}

/// <summary>Результат калибровки инструмента.</summary>
public sealed class ToolCalibrationResult
{
    /// <summary>Удалось ли посчитать (достаточно поз и они геометрически осмысленны).</summary>
    public bool Success { get; init; }

    /// <summary>Смещение инструмента в системе фланца, мм.</summary>
    public double Dx { get; init; }
    public double Dy { get; init; }
    public double Dz { get; init; }

    /// <summary>Среднеквадратичное отклонение оценок по позам, мм. Много — касание не в одной точке.</summary>
    public double ResidualMm { get; init; }

    /// <summary>Максимальное отклонение отдельной оценки, мм.</summary>
    public double MaxErrorMm { get; init; }

    public int PoseCount { get; init; }

    /// <summary>Человекочитаемый итог: почему не вышло или насколько результат согласован.</summary>
    public string Message { get; init; } = "";

    public (double X, double Y, double Z) Offset => (Dx, Dy, Dz);
}

/// <summary>
/// Калибровка инструмента (TCP) по касаниям: оператор ведёт иглу в одну и ту же
/// мировую точку при разных поворотах фланца и фиксирует позы. Смещение инструмента
/// в системе фланца — это d = Rᵀ·(N − P); по нескольким позам берём среднее, а
/// разброс оценок показывает, насколько честным было касание.
///
/// Это классический «4-точечный» метод (Yaskawa 6-point, RoboDK 4-point TCP).
/// Без разных поворотов вокруг иглы задача вырождена — на это прямо указывается.
/// </summary>
public static class ToolCalibration
{
    /// <summary>Минимум поз для расчёта.</summary>
    public const int MinPoses = 3;

    /// <summary>
    /// Минимальный разброс ориентаций между позами, °. Меньше — вращать вокруг иглы
    /// фактически не было, и результат был бы выдумкой.
    /// </summary>
    public const double MinRotationSpreadDeg = 5.0;

    /// <summary>Поза из углов суставов (FK).</summary>
    public static FlangePose PoseFromJoints(IReadOnlyList<double> jointsDeg,
        IReadOnlyList<DhParams>? dh = null)
        => FlangePose.FromFkMatrix(RobotKinematics.FkFull(jointsDeg, dh).T);

    /// <summary>Калибровка по готовым позам фланца.</summary>
    public static ToolCalibrationResult CalibrateFromPoses(
        IReadOnlyList<FlangePose> poses,
        (double X, double Y, double Z) needle)
    {
        if (poses == null || poses.Count < MinPoses)
            return new ToolCalibrationResult
            {
                Success = false,
                PoseCount = poses?.Count ?? 0,
                Message = $"Нужно минимум {MinPoses} поз касания, получено {poses?.Count ?? 0}."
            };

        var offsets = new List<(double X, double Y, double Z)>(poses.Count);
        foreach (var pose in poses)
        {
            // Игла в системе фланца: d = Rᵀ·(N − P).
            double ex = needle.X - pose.Px;
            double ey = needle.Y - pose.Py;
            double ez = needle.Z - pose.Pz;
            var r = pose.Rotation;
            offsets.Add((
                r[0, 0] * ex + r[1, 0] * ey + r[2, 0] * ez,
                r[0, 1] * ex + r[1, 1] * ey + r[2, 1] * ez,
                r[0, 2] * ex + r[1, 2] * ey + r[2, 2] * ez));
        }

        double spreadDeg = MaxRotationSpreadDeg(poses);
        if (spreadDeg < MinRotationSpreadDeg)
            return new ToolCalibrationResult
            {
                Success = false,
                PoseCount = poses.Count,
                Message = $"Позы почти не отличаются поворотом (максимум {spreadDeg:F1}°). " +
                          $"Нужно вращать фланец вокруг иглы — иначе задача вырождена."
            };

        double dx = offsets.Sum(o => o.X) / offsets.Count;
        double dy = offsets.Sum(o => o.Y) / offsets.Count;
        double dz = offsets.Sum(o => o.Z) / offsets.Count;

        double sumSq = 0, maxErr = 0;
        foreach (var o in offsets)
        {
            double e = Math.Sqrt((o.X - dx) * (o.X - dx) + (o.Y - dy) * (o.Y - dy) + (o.Z - dz) * (o.Z - dz));
            sumSq += e * e;
            if (e > maxErr) maxErr = e;
        }
        double residual = Math.Sqrt(sumSq / offsets.Count);

        // Порог согласованности: касание «в одну точку» в симуляции даёт ~1e-9;
        // на реальном роботе шум больше, поэтому это предупреждение, а не отказ.
        string message = residual < 0.05
            ? $"OK: {offsets.Count} поз, расхождение {residual:F3} мм."
            : $"Расхождение {residual:F3} мм — касания не в одной точке или игла смещалась. " +
              $"Проверьте позы.";

        return new ToolCalibrationResult
        {
            Success = true,
            Dx = dx, Dy = dy, Dz = dz,
            ResidualMm = residual,
            MaxErrorMm = maxErr,
            PoseCount = poses.Count,
            Message = message
        };
    }

    /// <summary>Калибровка по углам суставов (FK каждой позы).</summary>
    public static ToolCalibrationResult CalibrateTcp(
        IReadOnlyList<IReadOnlyList<double>> jointSetsDeg,
        (double X, double Y, double Z) needle,
        IReadOnlyList<DhParams>? dh = null)
    {
        if (jointSetsDeg == null || jointSetsDeg.Count == 0)
            return new ToolCalibrationResult { Success = false, Message = "Нет поз." };

        var poses = jointSetsDeg.Select(q => PoseFromJoints(q, dh)).ToList();
        return CalibrateFromPoses(poses, needle);
    }

    /// <summary>Максимальный угол поворота между любой парой поз, °.</summary>
    private static double MaxRotationSpreadDeg(IReadOnlyList<FlangePose> poses)
    {
        double max = 0;
        for (int i = 0; i < poses.Count; i++)
            for (int j = i + 1; j < poses.Count; j++)
            {
                double a = AngleBetweenRotations(poses[i].Rotation, poses[j].Rotation);
                if (a > max) max = a;
            }
        return max;
    }

    /// <summary>Угол между двумя поворотами: arccos((tr(R₁ᵀR₂) − 1) / 2).</summary>
    private static double AngleBetweenRotations(double[,] a, double[,] b)
    {
        // tr(AᵀB) = Σ_ij A[j,i]·B[j,i]
        double trace = 0;
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
                trace += a[j, i] * b[j, i];
        double c = (trace - 1.0) / 2.0;
        c = Math.Clamp(c, -1.0, 1.0);
        return Math.Acos(c) * 180.0 / Math.PI;
    }
}
