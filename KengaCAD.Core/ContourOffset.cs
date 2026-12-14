using System;
using System.Collections.Generic;

namespace KengaCAD;

/// <summary>
/// Смещение контура на величину compensations: зазор резака/горелки, припуск под чистовой проход.
///
/// Зачем: чертёж почти всегда рисуется по номиналу детали, а резать/варить надо по линии
/// с учётом толщины резака или кромки. RoboCAD и старые постпроцессоры это умеют, а
/// «голый» экспорт контура — нет: робот идёт точно по линии чертежа и режет деталь в размер
/// с ошибкой на половину ширины резака. Здесь контур сдвигается по нормали с miter-стыками
/// в вершинах и ограничением miter-доли, чтобы на острых углах точка не улетала в бесконечность.
/// </summary>
public static class ContourOffset
{
    /// <summary>Допуск совпадения первой и последней точки для признака «контур замкнут», мм.</summary>
    public const double ClosedTolMm = 1e-6;

    /// <summary>
    /// Максимальное отношение miter-смещения к заданному. На остром угле нормали почти
    /// совпадают, и наивное пересечение уводит вершину на десятки миллиметров — здесь
    /// доля ограничена, стык «съезжает» ближе к контуру.
    /// </summary>
    public const double DefaultMiterLimit = 5.0;

    /// <summary>Замкнут ли контур (первая точка совпадает с последней).</summary>
    public static bool IsClosed(IReadOnlyList<TrajectoryPoint>? points, double tolMm = ClosedTolMm)
    {
        if (points == null || points.Count < 2) return false;
        var a = points[0];
        var b = points[^1];
        double dx = a.X - b.X, dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy) <= tolMm;
    }

    /// <summary>
    /// Площадь по формуле шнурования, мм². Положительная — обход против часовой стрелки.
    /// Нужна, чтобы «наружу» означало одно и то же независимо от того, как чертёж обведён.
    /// </summary>
    public static double SignedAreaMm2(IReadOnlyList<TrajectoryPoint> points)
    {
        if (points == null || points.Count < 3) return 0;
        double sum = 0;
        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var q = points[(i + 1) % points.Count];
            sum += p.X * q.Y - q.X * p.Y;
        }
        return sum / 2.0;
    }

    /// <summary>
    /// Смещённый контур. <paramref name="distanceMm"/> > 0 — наружу для обхода против часовой
    /// стрелки, < 0 — внутрь. Z и ориентация инструмента переносятся без изменений: смещение
    /// работает в плоскости чертежа, а не в пространстве.
    /// </summary>
    /// <param name="points">Точки контура.</param>
    /// <param name="distanceMm">Величина смещения, мм.</param>
    /// <param name="closed">Замкнут ли контур; при true стык считается по кольцу.</param>
    /// <param name="miterLimit">Максимальное отношение miter-смещения к заданному; ≤0 — без ограничения.</param>
    public static List<TrajectoryPoint> Offset(
        IReadOnlyList<TrajectoryPoint>? points,
        double distanceMm,
        bool closed,
        double miterLimit = DefaultMiterLimit)
    {
        var result = new List<TrajectoryPoint>();
        if (points == null || points.Count == 0) return result;

        // Замкнутый контур обычно приходит с дублем: последняя точка равна первой
        // (так строятся круг и замкнутая полилиния). Для РАСЧЁТА нормалей это не вершина,
        // а хвост: с ним у первой точки «предыдущая» совпадает с ней самой и нормаль
        // считается по одному отрезку. Но из РЕЗУЛЬТАТА дубль убирать нельзя — вместе с
        // ним пропадает замыкающий отрезок, и робот не возвращается в старт.
        int n = points.Count;
        bool dropTail = closed && n >= 3 && SamePoint(points[0], points[n - 1], ClosedTolMm);
        int m = dropTail ? n - 1 : n;

        for (int i = 0; i < n; i++)
        {
            var p = points[i];
            result.Add(TrajectoryPoint.FromXyz(p.X, p.Y, p.Z, p.Rx, p.Ry, p.Rz));
        }

        if (Math.Abs(distanceMm) < 1e-12 || result.Count < 2)
            return result;

        n = m;
        // Знак задаётся направлением обхода: иначе один и тот же вход давал бы «наружу»
        // для CCW и «внутрь» для CW, и деталь уходила бы в размер со знаком от случайности.
        double sign = closed ? (SignedAreaMm2(result) >= 0 ? 1.0 : -1.0) : 1.0;
        double minCos = miterLimit > 0 ? 1.0 / miterLimit : 1e-9;

        // Нормали обязательно считаются по исходным точкам. Точки — ссылки, и если
        // смещать их на ходу, соседние нормали берутся уже от смещённой геометрии: ошибка
        // накапливается вдоль контура, и круг превращается в винт.
        var normals = new (double X, double Y, double Shift)[n];

        for (int i = 0; i < n; i++)
        {
            var p = result[i];
            var prev = closed ? result[(i - 1 + n) % n] : (i > 0 ? result[i - 1] : result[i]);
            var next = closed ? result[(i + 1) % n] : (i < n - 1 ? result[i + 1] : result[i]);

            (double X, double Y) dirIn = RightNormal(p.X - prev.X, p.Y - prev.Y);
            if (dirIn.X == 0 && dirIn.Y == 0) dirIn = RightNormal(next.X - p.X, next.Y - p.Y);
            (double X, double Y) dirOut = RightNormal(next.X - p.X, next.Y - p.Y);
            if (dirOut.X == 0 && dirOut.Y == 0) dirOut = dirIn;

            (double X, double Y) nIn = (dirIn.X * sign, dirIn.Y * sign);
            (double X, double Y) nOut = (dirOut.X * sign, dirOut.Y * sign);

            double bx = nIn.X + nOut.X, by = nIn.Y + nOut.Y;
            double len = Math.Sqrt(bx * bx + by * by);
            double nx, ny;
            if (len < 1e-9)
            {
                // Разворот на 180°: биссектрисы нет, смещаем по нормали входного отрезка.
                nx = nIn.X; ny = nIn.Y;
            }
            else
            {
                nx = bx / len; ny = by / len;
            }

            double denom = nx * nOut.X + ny * nOut.Y;
            if (denom < minCos) denom = minCos;

            normals[i] = (nx, ny, distanceMm / denom);
        }

        for (int i = 0; i < n; i++)
        {
            result[i].X += normals[i].X * normals[i].Shift;
            result[i].Y += normals[i].Y * normals[i].Shift;
        }

        // Замыкающий дубль — та же вершина, что и первая: смещать его надо тем же
        // вектором, иначе отрезок «последняя точка → старт» уедет и контур разорвётся.
        if (dropTail && result.Count > n)
        {
            result[^1].X = result[0].X;
            result[^1].Y = result[0].Y;
        }

        return result;
    }

    /// <summary>
    /// Смещение с автоматическим определением замкнутости. Пригодится, когда замкнутость
    /// заранее неизвестна: контур с совпадающими концами трактуется как кольцо, иначе
    /// «наружу» не определено и берётся правая нормаль обхода. Для повторного прохода
    /// по уже смещённому контуру используйте <see cref="Offset"/> с явным признаком.
    /// </summary>
    public static List<TrajectoryPoint> Apply(
        IReadOnlyList<TrajectoryPoint>? points,
        double distanceMm,
        double miterLimit = DefaultMiterLimit)
        => Offset(points, distanceMm, IsClosed(points), miterLimit);

    /// <summary>Правая нормаль направления (dx,dy), нормированная.</summary>
    private static (double X, double Y) RightNormal(double dx, double dy)
    {
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1e-12) return (0, 0);
        return (dy / len, -dx / len);
    }

    private static bool SamePoint(TrajectoryPoint a, TrajectoryPoint b, double tolMm)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy) <= tolMm;
    }
}
