using System;

namespace KengaCAD.Core;

/// <summary>
/// Дуговой сегмент полилинии, заданный выпуклостью (DXF bulge):
/// bulge = tan(включённого угла / 4). Знак задаёт направление от начала
/// сегмента к концу: положительный — против часовой, отрицательный — по
/// часовой; |bulge| = 1 — полуокружность. Угол отсчитывается от +X,
/// положительное направление — против часовой (как у <see cref="ArcEntity"/>).
/// </summary>
public readonly struct PolylineArc
{
    public Point2D Center { get; }
    public double Radius { get; }

    /// <summary>Начальный угол, градусы (нормализован 0..360).</summary>
    public double StartAngleDeg { get; }

    /// <summary>Развёртка со знаком, градусы: плюс — против часовой.</summary>
    public double SweepAngleDeg { get; }

    private PolylineArc(Point2D center, double radius, double startAngleDeg, double sweepAngleDeg)
    {
        Center = center;
        Radius = radius;
        StartAngleDeg = startAngleDeg;
        SweepAngleDeg = sweepAngleDeg;
    }

    /// <summary>
    /// Дуга по концам сегмента и выпуклости. Возвращает false, если сегмент
    /// прямой (bulge ≈ 0) или хорда вырождена.
    /// </summary>
    public static bool TryFromSegment(Point2D start, Point2D end, double bulge, out PolylineArc arc)
    {
        arc = default;
        if (Math.Abs(bulge) < 1e-12) return false;
        double dx = end.X - start.X, dy = end.Y - start.Y;
        double chord = Math.Sqrt(dx * dx + dy * dy);
        if (chord < 1e-12) return false;

        double theta = 4.0 * Math.Atan(bulge);   // включённый угол, рад, со знаком
        double radius = chord * (1.0 + bulge * bulge) / (4.0 * Math.Abs(bulge));
        // Центр — от середины хорды по левой нормали на c·(1−b²)/(4b):
        // при |b|<1 центр слева от хорды (дуга короче полуокружности),
        // при |b|>1 — справа (дуга длиннее полуокружности), при |b|=1 — на хорде.
        double off = chord * (1.0 - bulge * bulge) / (4.0 * bulge);
        var center = new Point2D(
            (start.X + end.X) * 0.5 - dy / chord * off,
            (start.Y + end.Y) * 0.5 + dx / chord * off);
        double startDeg = Math.Atan2(start.Y - center.Y, start.X - center.X) * 180.0 / Math.PI;
        arc = new PolylineArc(center, radius, startDeg, theta * 180.0 / Math.PI);
        return true;
    }

    /// <summary>Точка на дуге: t=0 — начало сегмента, t=1 — конец.</summary>
    public Point2D PointAt(double t)
    {
        double ang = (StartAngleDeg + SweepAngleDeg * t) * Math.PI / 180.0;
        return new Point2D(Center.X + Radius * Math.Cos(ang), Center.Y + Radius * Math.Sin(ang));
    }

    /// <summary>Точка на дуге по абсолютному углу (градусы).</summary>
    public Point2D PointAtAngleDeg(double angleDeg)
    {
        double rad = angleDeg * Math.PI / 180.0;
        return new Point2D(Center.X + Radius * Math.Cos(rad), Center.Y + Radius * Math.Sin(rad));
    }

    /// <summary>Середина дуги.</summary>
    public Point2D MidPoint => PointAt(0.5);

    /// <summary>Входит ли абсолютный угол (градусы) в дугу.</summary>
    public bool ContainsAngleDeg(double angleDeg)
    {
        double rel = angleDeg - StartAngleDeg;
        rel %= 360.0;
        if (rel < 0) rel += 360.0;
        double sweep = Math.Abs(SweepAngleDeg) % 360.0;
        return SweepAngleDeg >= 0
            ? rel <= sweep + 1e-9
            : rel >= 360.0 - sweep - 1e-9 || rel <= 1e-9;
    }

    /// <summary>Расстояние от точки до дуги (вне сектора — до ближайшего конца).</summary>
    public double DistanceTo(Point2D point)
    {
        double dx = point.X - Center.X, dy = point.Y - Center.Y;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        double ang = Math.Atan2(dy, dx) * 180.0 / Math.PI;
        if (dist > 1e-12 && ContainsAngleDeg(ang)) return Math.Abs(dist - Radius);
        return Math.Min(point.DistanceTo(PointAt(0)), point.DistanceTo(PointAt(1)));
    }

    /// <summary>Габарит дуги: концы плюс кардинальные углы, попавшие в сектор.</summary>
    public CadBounds GetBounds()
    {
        var p0 = PointAt(0);
        var p1 = PointAt(1);
        double minX = Math.Min(p0.X, p1.X), maxX = Math.Max(p0.X, p1.X);
        double minY = Math.Min(p0.Y, p1.Y), maxY = Math.Max(p0.Y, p1.Y);
        foreach (var cardinal in new[] { 0.0, 90.0, 180.0, 270.0 })
        {
            if (!ContainsAngleDeg(cardinal)) continue;
            var p = PointAtAngleDeg(cardinal);
            minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X);
            minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y);
        }
        return new CadBounds(minX, minY, maxX, maxY);
    }

    /// <summary>Число хорд для растеризации дуги (шаг не крупнее <paramref name="maxStepDeg"/>).</summary>
    public int SegmentCount(double maxStepDeg = 15.0)
    {
        double sweep = Math.Abs(SweepAngleDeg);
        return Math.Max(2, (int)Math.Ceiling(sweep / maxStepDeg));
    }
}