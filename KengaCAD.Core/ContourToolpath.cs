using System;
using System.Collections.Generic;

namespace KengaCAD;

/// <summary>Тип примитива контура чертежа.</summary>
public enum ContourKind
{
    Line,
    Arc,
    Circle
}

/// <summary>
/// Плоский примитив контура (линия, дуга, окружность) в координатах чертежа.
///
/// Углы — в градусах, отсчёт от оси +X, положительный разворот = против часовой стрелки
/// в математических координатах (так же, как хранит <c>ArcEntity</c>). Для траектории
/// важна только согласованность: точки обязаны лежать на окружности и идти от старта к концу.
/// </summary>
public readonly struct ContourPrimitive
{
    public ContourKind Kind { get; init; }
    public double X0 { get; init; }
    public double Y0 { get; init; }
    public double X1 { get; init; }
    public double Y1 { get; init; }
    public double Radius { get; init; }
    public double StartDeg { get; init; }
    public double SweepDeg { get; init; }

    public static ContourPrimitive Line(double x0, double y0, double x1, double y1) => new()
    {
        Kind = ContourKind.Line,
        X0 = x0, Y0 = y0, X1 = x1, Y1 = y1
    };

    /// <summary>Дуга окружности. <paramref name="sweepDeg"/> может быть отрицательным (по часовой).</summary>
    public static ContourPrimitive Arc(double cx, double cy, double radius, double startDeg, double sweepDeg) => new()
    {
        Kind = ContourKind.Arc,
        X0 = cx, Y0 = cy,
        Radius = radius, StartDeg = startDeg, SweepDeg = sweepDeg
    };

    /// <summary>Полная окружность. Знак <paramref name="sweepDeg"/> задаёт направление обхода.</summary>
    public static ContourPrimitive Circle(double cx, double cy, double radius, double sweepDeg = 360.0) => new()
    {
        Kind = ContourKind.Circle,
        X0 = cx, Y0 = cy,
        Radius = radius, StartDeg = 0, SweepDeg = sweepDeg
    };
}

/// <summary>
/// Зазор между двумя соседними примитивами контура: насколько конец одного разошёлся
/// с началом следующего, мм.
///
/// Зачем: чертёж обводят по отрезкам, и обводка почти никогда не сходится точно — линия
/// №3 заканчивается в 4 мм от начала линии №4. <see cref="ContourToolpath.Build"/> ставит
/// такие точки просто подряд, и робот идёт между ними хордой: деталь получает скошенный
/// угол вместо вершины. Зазор обязан называться до экспорта, а не всплывать на контроллере.
/// </summary>
public readonly struct ContourGap
{
    /// <summary>Порядковый номер примитива, который закончился раньше.</summary>
    public int From { get; init; }

    /// <summary>Порядковый номер примитива, который начался позже.</summary>
    public int To { get; init; }

    /// <summary>Расстояние между концом <see cref="From"/> и началом <see cref="To"/>, мм.</summary>
    public double LengthMm { get; init; }

    public override string ToString() => $"P{From}→P{To}: {LengthMm:0.##} мм";
}

/// <summary>
/// Превращение контура чертежа в траекторию TCP.
///
/// Зачем: раньше плоские сущности отдавались в симуляцию «как есть» — круг превращался
/// в ОДНУ точку в центре, дуга игнорировалась вовсе, полилиния шла по вершинам без
/// промежуточных точек. Для сварки/резки по контуру из AutoCAD это непригодно: робот
/// получал огрызок траектории. Здесь контур дискретизируется с гарантированным шагом
/// по хорде, поэтому и симуляция, и экспорт в контроллер видят реальный путь.
/// </summary>
public static class ContourToolpath
{
    /// <summary>Допуск совпадения стыков примитивов, мм.</summary>
    private const double JoinTol = 1e-6;

    /// <summary>
    /// Максимальный угловой шаг дуги, при котором хорда между соседними точками не превышает
    /// <paramref name="stepMm"/>. Хорда = 2R·sin(dθ/2), отсюда dθ = 2·asin(step/(2R)).
    /// Шаг больше диаметра даёт полуокружность: дальше увеличивать угол нельзя.
    /// </summary>
    public static double MaxAngularStepDeg(double radius, double stepMm)
    {
        if (radius <= 0) return 0;
        if (stepMm <= 0) return 0;
        double ratio = stepMm / (2.0 * radius);
        if (ratio >= 1.0) return 180.0;
        return 2.0 * Math.Asin(ratio) * 180.0 / Math.PI;
    }

    /// <summary>Число сегментов для дуги заданного разворота при ограничении по хорде.</summary>
    public static int SegmentCount(double radius, double sweepDeg, double stepMm)
    {
        double sweep = Math.Abs(sweepDeg);
        if (sweep < 1e-12) return 0;
        double maxStep = MaxAngularStepDeg(radius, stepMm);
        if (maxStep < 1e-9) return 1;
        return Math.Max(1, (int)Math.Ceiling(sweep / maxStep));
    }

    /// <summary>Точки дуги, включая обе крайние. Пустой список для вырожденных данных.</summary>
    public static List<(double X, double Y)> ArcPoints(double cx, double cy, double radius,
        double startDeg, double sweepDeg, double stepMm)
    {
        var pts = new List<(double, double)>();
        if (radius <= 0 || stepMm <= 0 || Math.Abs(sweepDeg) < 1e-12) return pts;

        int n = SegmentCount(radius, sweepDeg, stepMm);
        if (n <= 0) return pts;

        for (int i = 0; i <= n; i++)
        {
            double ang = (startDeg + sweepDeg * i / n) * Math.PI / 180.0;
            pts.Add((cx + radius * Math.Cos(ang), cy + radius * Math.Sin(ang)));
        }
        return pts;
    }

    /// <summary>Точки линии, включая обе крайние. Шаг не превышает <paramref name="stepMm"/>.</summary>
    public static List<(double X, double Y)> LinePoints(double x0, double y0, double x1, double y1, double stepMm)
    {
        var pts = new List<(double, double)>();
        double dx = x1 - x0, dy = y1 - y0;
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1e-12)
        {
            pts.Add((x0, y0));
            return pts;
        }
        if (stepMm <= 0)
        {
            pts.Add((x0, y0));
            pts.Add((x1, y1));
            return pts;
        }

        int n = Math.Max(1, (int)Math.Ceiling(len / stepMm));
        for (int i = 0; i <= n; i++)
        {
            double t = i / (double)n;
            pts.Add((x0 + dx * t, y0 + dy * t));
        }
        return pts;
    }

    /// <summary>Плоские точки одного примитива без привязки к соседям.</summary>
    public static List<(double X, double Y)> PrimitivePoints(in ContourPrimitive p, double stepMm)
        => p.Kind switch
        {
            ContourKind.Line => LinePoints(p.X0, p.Y0, p.X1, p.Y1, stepMm),
            ContourKind.Arc => ArcPoints(p.X0, p.Y0, p.Radius, p.StartDeg, p.SweepDeg, stepMm),
            ContourKind.Circle => ArcPoints(p.X0, p.Y0, p.Radius, p.StartDeg, p.SweepDeg, stepMm),
            _ => new List<(double, double)>()
        };

    /// <summary>
    /// Траектория по последовательности примитивов. Стыки не дублируются: если конец
    /// предыдущего примитива совпадает с началом следующего, точка добавляется один раз.
    /// </summary>
    /// <param name="primitives">Контур в порядке обхода.</param>
    /// <param name="stepMm">Максимальный шаг между соседними точками, мм.</param>
    /// <param name="z">Высота плоскости, мм.</param>
    /// <param name="closeLoop">Замкнуть контур: последняя точка совпадёт с первой.</param>
    public static List<TrajectoryPoint> Build(
        IEnumerable<ContourPrimitive> primitives,
        double stepMm,
        double z = 0,
        bool closeLoop = false)
    {
        var result = new List<TrajectoryPoint>();
        if (primitives == null) return result;

        foreach (var p in primitives)
        {
            var pts = PrimitivePoints(p, stepMm);
            foreach (var (x, y) in pts)
            {
                if (result.Count > 0)
                {
                    var last = result[^1];
                    double dx = last.X - x, dy = last.Y - y;
                    if (Math.Sqrt(dx * dx + dy * dy) <= JoinTol) continue;
                }
                result.Add(TrajectoryPoint.FromXyz(x, y, z));
            }
        }

        if (closeLoop && result.Count > 1)
        {
            var first = result[0];
            var last = result[^1];
            double dx = first.X - last.X, dy = first.Y - last.Y;
            if (Math.Sqrt(dx * dx + dy * dy) > JoinTol)
                result.Add(TrajectoryPoint.FromXyz(first.X, first.Y, z));
        }

        return result;
    }

    /// <summary>Полная окружность как замкнутый контур.</summary>
    public static List<TrajectoryPoint> BuildCircle(double cx, double cy, double radius, double stepMm, double z = 0)
        => Build(new[] { ContourPrimitive.Circle(cx, cy, radius) }, stepMm, z, closeLoop: true);

    /// <summary>
    /// Зазоры между примитивами в порядке обхода. Считаются только концы примитивов, поэтому
    /// дёшевы и не зависят от шага дискретизации: сходится обводка или нет — вопрос геометрии,
    /// а не плотности точек.
    /// </summary>
    /// <param name="primitives">Контур в порядке обхода.</param>
    /// <param name="stepMm">Шаг дискретизации — нужен только для дуг и окружностей.</param>
    public static List<ContourGap> PrimitiveGaps(IEnumerable<ContourPrimitive>? primitives, double stepMm)
    {
        var gaps = new List<ContourGap>();
        if (primitives == null) return gaps;

        (double X, double Y)? prevEnd = null;
        int index = 0;
        foreach (var p in primitives)
        {
            var pts = PrimitivePoints(p, stepMm);
            if (pts.Count == 0) continue; // пустой примитив контур не рвёт

            var start = pts[0];
            if (prevEnd.HasValue)
            {
                double dx = prevEnd.Value.X - start.X;
                double dy = prevEnd.Value.Y - start.Y;
                double dist = System.Math.Sqrt(dx * dx + dy * dy);
                if (dist > JoinTol)
                    gaps.Add(new ContourGap { From = index - 1, To = index, LengthMm = dist });
            }

            prevEnd = pts[^1];
            index++;
        }
        return gaps;
    }
}
