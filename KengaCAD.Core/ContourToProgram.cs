using System;
using System.Collections.Generic;

namespace KengaCAD;

/// <summary>Результат превращения траектории контура в программу движений.</summary>
public sealed class ContourToProgramResult
{
    public List<ProgramWaypoint> Waypoints { get; } = new();
    public List<ProgramOperation> Operations { get; } = new();

    /// <summary>Сколько точек не попало в программу из-за слияния близких.</summary>
    public int MergedCount { get; set; }

    /// <summary>Суммарная длина пути TCP по принятым точкам, мм.</summary>
    public double PathLengthMm { get; set; }

    /// <summary>Программа упёрлась в лимит точек и была обрезана (контур может не замкнуться).</summary>
    public bool Truncated { get; set; }
}

/// <summary>
/// Траектория контура → программа движений (точки + операции).
///
/// Зачем: контур чертежа дискретизируется с шагом в доли миллиметра, а контроллер такой
/// объём не переваривает и не имеет смысла — соседние точки лежат на одной прямой. Кроме
/// того, пока контур жил только как «траектория», он обходил валидацию и экспорт программ:
/// контроллер получал его лишь в том случае, если программных точек нет вовсе, а ориентация
/// инструмента терялась на пути через часть постпроцессоров. Здесь контур приводится к
/// обычным <see cref="ProgramWaypoint"/>/<see cref="ProgramOperation"/>, поэтому дальше
/// идут те же проверки достижимости, коллизий и те же экспортёры, что и для ручной программы.
/// </summary>
public static class ContourToProgram
{
    public const double DefaultSpeedMmS = 120;
    public const double DefaultAccelMmS2 = 300;

    /// <summary>Допуск слияния точек по позиции, мм.</summary>
    public const double DefaultMergeTolMm = 0.5;

    /// <summary>Допуск слияния точек по ориентации, град.</summary>
    public const double DefaultMergeTolDeg = 0.5;

    /// <summary>Сколько точек попадает в программу по умолчанию.</summary>
    public const int DefaultMaxPoints = 500;

    /// <summary>Разница углов, приведённая к -180..180.</summary>
    public static double AngleDeltaDeg(double a, double b)
    {
        double d = Math.IEEERemainder(a - b, 360.0);
        if (d > 180.0) d -= 360.0;
        if (d < -180.0) d += 360.0;
        return d;
    }

    /// <summary>
    /// Строит программу по траектории. Первая операция — <c>MoveJ</c> (подход к контуру),
    /// остальные — <c>MoveL</c>: резать/варить по контуру нужно строго по прямой между
    /// точками, а не по joint-интерполяции, которая идёт по дуге в пространстве суставов.
    /// </summary>
    /// <param name="trajectory">Точки контура с ориентацией.</param>
    /// <param name="speed">Скорость TCP, мм/с; ≤0 берётся по умолчанию.</param>
    /// <param name="accel">Ускорение, мм/с²; ≤0 берётся по умолчанию.</param>
    /// <param name="mergeTolMm">Допуск слияния по позиции, мм; ≤0 — без слияния.</param>
    /// <param name="mergeTolDeg">Допуск слияния по ориентации, град; ≤0 — без слияния.</param>
    /// <param name="maxPoints">Максимум точек в программе; ≤0 — без ограничения.</param>
    public static ContourToProgramResult Build(
        IReadOnlyList<TrajectoryPoint>? trajectory,
        double speed = DefaultSpeedMmS,
        double accel = DefaultAccelMmS2,
        double mergeTolMm = DefaultMergeTolMm,
        double mergeTolDeg = DefaultMergeTolDeg,
        int maxPoints = DefaultMaxPoints)
    {
        var result = new ContourToProgramResult();
        if (trajectory == null || trajectory.Count == 0)
            return result;

        double v = speed > 0 ? speed : DefaultSpeedMmS;
        double a = accel > 0 ? accel : DefaultAccelMmS2;

        TrajectoryPoint? last = null;
        foreach (var pt in trajectory)
        {
            if (pt == null) continue;

            if (last != null && (mergeTolMm > 0 || mergeTolDeg > 0))
            {
                double dx = last.X - pt.X, dy = last.Y - pt.Y, dz = last.Z - pt.Z;
                double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                double dRx = Math.Abs(AngleDeltaDeg(pt.Rx, last.Rx));
                double dRy = Math.Abs(AngleDeltaDeg(pt.Ry, last.Ry));
                double dRz = Math.Abs(AngleDeltaDeg(pt.Rz, last.Rz));

                bool nearPos = mergeTolMm > 0 && dist <= mergeTolMm;
                bool nearRot = mergeTolDeg > 0 &&
                               dRx <= mergeTolDeg && dRy <= mergeTolDeg && dRz <= mergeTolDeg;
                if (nearPos && nearRot)
                {
                    result.MergedCount++;
                    continue;
                }
            }

            last = pt;
            result.Waypoints.Add(new ProgramWaypoint
            {
                Index = result.Waypoints.Count + 1,
                X = pt.X,
                Y = pt.Y,
                Z = pt.Z,
                Rx = pt.Rx,
                Ry = pt.Ry,
                Rz = pt.Rz,
                Speed = v,
                Accel = a
            });
            result.Operations.Add(new ProgramOperation
            {
                Index = result.Operations.Count + 1,
                Type = result.Operations.Count == 0 ? "MoveJ" : "MoveL",
                WaypointIndex = result.Waypoints.Count,
                Speed = v,
                Accel = a
            });

            if (maxPoints > 0 && result.Waypoints.Count >= maxPoints)
            {
                result.Truncated = result.Waypoints.Count < trajectory.Count;
                break;
            }
        }

        double len = 0;
        for (int i = 1; i < result.Waypoints.Count; i++)
        {
            var p = result.Waypoints[i - 1];
            var q = result.Waypoints[i];
            double dx = q.X - p.X, dy = q.Y - p.Y, dz = q.Z - p.Z;
            len += Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
        result.PathLengthMm = len;
        return result;
    }
}
