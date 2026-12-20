using System;
using System.Collections.Generic;

namespace KengaCAD.Core;

/// <summary>Точка 2D. Не привязана к UI-типам, чтобы ядро оставалось кроссплатформенным.</summary>
public readonly struct Point2D : IEquatable<Point2D>
{
    public double X { get; }
    public double Y { get; }

    public Point2D(double x, double y)
    {
        X = x;
        Y = y;
    }

    public double DistanceTo(Point2D other)
    {
        double dx = X - other.X;
        double dy = Y - other.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    public Vector2D VectorTo(Point2D other) => new(other.X - X, other.Y - Y);

    public Point2D Offset(Vector2D v) => new(X + v.X, Y + v.Y);

    /// <summary>Линейная интерполяция: t = 0 — эта точка, t = 1 — other.</summary>
    public Point2D Lerp(Point2D other, double t) =>
        new(X + (other.X - X) * t, Y + (other.Y - Y) * t);

    public Point2D Rotate(double angleRad, Point2D center)
    {
        double cos = Math.Cos(angleRad);
        double sin = Math.Sin(angleRad);
        double dx = X - center.X;
        double dy = Y - center.Y;
        return new Point2D(
            center.X + dx * cos - dy * sin,
            center.Y + dx * sin + dy * cos);
    }

    public bool Equals(Point2D other) =>
        Math.Abs(X - other.X) <= GeometryTolerance.Distance &&
        Math.Abs(Y - other.Y) <= GeometryTolerance.Distance;

    public override bool Equals(object? obj) => obj is Point2D p && Equals(p);

    public override int GetHashCode() => HashCode.Combine(
        Math.Round(X, GeometryTolerance.RoundingDigits),
        Math.Round(Y, GeometryTolerance.RoundingDigits));

    public static bool operator ==(Point2D a, Point2D b) => a.Equals(b);
    public static bool operator !=(Point2D a, Point2D b) => !a.Equals(b);

    public override string ToString() =>
        $"({X.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)}, " +
        $"{Y.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)})";
}

/// <summary>Вектор 2D.</summary>
public readonly struct Vector2D : IEquatable<Vector2D>
{
    public double X { get; }
    public double Y { get; }

    public Vector2D(double x, double y)
    {
        X = x;
        Y = y;
    }

    public double Length => Math.Sqrt(X * X + Y * Y);

    public Vector2D Normalized()
    {
        double len = Length;
        return len < GeometryTolerance.Distance ? new Vector2D(0, 0) : new Vector2D(X / len, Y / len);
    }

    public double Dot(Vector2D other) => X * other.X + Y * other.Y;

    public double Cross(Vector2D other) => X * other.Y - Y * other.X;

    /// <summary>Угол вектора в градусах, от 0 до 360.</summary>
    public double AngleDeg()
    {
        double deg = Math.Atan2(Y, X) * 180.0 / Math.PI;
        if (deg < 0) deg += 360.0;
        return deg;
    }

    public Vector2D Rotate(double angleRad)
    {
        double cos = Math.Cos(angleRad);
        double sin = Math.Sin(angleRad);
        return new Vector2D(X * cos - Y * sin, X * sin + Y * cos);
    }

    public Vector2D Scale(double factor) => new(X * factor, Y * factor);

    public bool Equals(Vector2D other) =>
        Math.Abs(X - other.X) <= GeometryTolerance.Distance &&
        Math.Abs(Y - other.Y) <= GeometryTolerance.Distance;

    public override bool Equals(object? obj) => obj is Vector2D v && Equals(v);

    public override int GetHashCode() => HashCode.Combine(X, Y);

    public static bool operator ==(Vector2D a, Vector2D b) => a.Equals(b);
    public static bool operator !=(Vector2D a, Vector2D b) => !a.Equals(b);
}

/// <summary>Отрезок 2D (направленный).</summary>
public readonly struct Segment2D : IEquatable<Segment2D>
{
    public Point2D Start { get; }
    public Point2D End { get; }

    public Segment2D(Point2D start, Point2D end)
    {
        Start = start;
        End = end;
    }

    public double Length => Start.DistanceTo(End);

    public Point2D Midpoint => Start.Lerp(End, 0.5);

    public Vector2D Direction
    {
        get
        {
            var v = Start.VectorTo(End);
            var n = v.Normalized();
            return n.Length < GeometryTolerance.Distance ? new Vector2D(1, 0) : n;
        }
    }

    /// <summary>Точка на отрезке: t = 0 — Start, t = 1 — End.</summary>
    public Point2D PointAt(double t) => Start.Lerp(End, t);

    /// <summary>Належит ли точка на отрезке (в пределах допуска).</summary>
    public bool Contains(Point2D point)
    {
        var dist = DistanceService.PointToSegment(point, this);
        return dist.Distance <= GeometryTolerance.Distance;
    }

    public bool Equals(Segment2D other) => Start.Equals(other.Start) && End.Equals(other.End);

    public override bool Equals(object? obj) => obj is Segment2D s && Equals(s);

    public override int GetHashCode() => HashCode.Combine(Start, End);
}

/// <summary>Окружность 2D.</summary>
public readonly struct Circle2D : IEquatable<Circle2D>
{
    public Point2D Center { get; }
    public double Radius { get; }

    public Circle2D(Point2D center, double radius)
    {
        Center = center;
        Radius = radius;
    }

    /// <summary>Точка на окружности под заданным углом (градусы, 0 = +X, CCW).</summary>
    public Point2D PointAtDeg(double angleDeg)
    {
        double rad = angleDeg * Math.PI / 180.0;
        return new Point2D(
            Center.X + Radius * Math.Cos(rad),
            Center.Y + Radius * Math.Sin(rad));
    }

    public bool Equals(Circle2D other) =>
        Center.Equals(other.Center) &&
        Math.Abs(Radius - other.Radius) <= GeometryTolerance.Distance;

    public override bool Equals(object? obj) => obj is Circle2D c && Equals(c);

    public override int GetHashCode() => HashCode.Combine(Center, Radius);
}

/// <summary>
/// Дуга 2D. Угол отсчитывается от +X, положительное направление — против часовой.
/// </summary>
public readonly struct Arc2D : IEquatable<Arc2D>
{
    public Point2D Center { get; }
    public double Radius { get; }
    /// <summary>Начальный угол, градусы (нормализован 0..360).</summary>
    public double StartAngleDeg { get; }
    /// <summary>Величина развёртки, градусы (всегда >= 0, направление CCW).</summary>
    public double SweepAngleDeg { get; }

    public Arc2D(Point2D center, double radius, double startAngleDeg, double sweepAngleDeg)
    {
        Center = center;
        Radius = radius;
        StartAngleDeg = NormalizeDeg(startAngleDeg);
        SweepAngleDeg = Math.Abs(sweepAngleDeg);
    }

    public Point2D StartPoint => PointAtDeg(StartAngleDeg);

    public Point2D EndPoint => PointAtDeg(StartAngleDeg + SweepAngleDeg);

    public Point2D PointAtDeg(double angleDeg)
    {
        double rad = angleDeg * Math.PI / 180.0;
        return new Point2D(
            Center.X + Radius * Math.Cos(rad),
            Center.Y + Radius * Math.Sin(rad));
    }

    public Circle2D ToCircle() => new(Center, Radius);

    /// <summary>Находится ли угол внутри дуги (в пределах допуска).</summary>
    public bool ContainsAngleDeg(double angleDeg)
    {
        double rel = NormalizeDeg(angleDeg - StartAngleDeg);
        return rel <= SweepAngleDeg + GeometryTolerance.Angle ||
               rel >= 360.0 - GeometryTolerance.Angle;
    }

    /// <summary>Точка на дуге по абсолютному углу; null, если угол вне дуги.</summary>
    public Point2D? PointOnArcDeg(double angleDeg) =>
        ContainsAngleDeg(angleDeg) ? PointAtDeg(angleDeg) : null;

    public static double NormalizeDeg(double deg)
    {
        double r = deg % 360.0;
        if (r < 0) r += 360.0;
        return r;
    }

    public bool Equals(Arc2D other) =>
        Center.Equals(other.Center) &&
        Math.Abs(Radius - other.Radius) <= GeometryTolerance.Distance &&
        Math.Abs(StartAngleDeg - other.StartAngleDeg) <= GeometryTolerance.Angle &&
        Math.Abs(SweepAngleDeg - other.SweepAngleDeg) <= GeometryTolerance.Angle;

    public override bool Equals(object? obj) => obj is Arc2D a && Equals(a);

    public override int GetHashCode() => HashCode.Combine(Center, Radius, StartAngleDeg, SweepAngleDeg);
}

/// <summary>Ограничивающий прямоугольник 2D.</summary>
public readonly struct BoundingBox2D
{
    public Point2D Min { get; }
    public Point2D Max { get; }

    public BoundingBox2D(Point2D min, Point2D max)
    {
        Min = min;
        Max = max;
    }

    public static BoundingBox2D Empty { get; } =
        new BoundingBox2D(new Point2D(double.MaxValue, double.MaxValue),
                          new Point2D(double.MinValue, double.MinValue));

    public bool IsValid => Min.X <= Max.X && Min.Y <= Max.Y;

    public Point2D Center => new((Min.X + Max.X) / 2.0, (Min.Y + Max.Y) / 2.0);

    public double Width => Max.X - Min.X;
    public double Height => Max.Y - Min.Y;

    public bool Contains(Point2D p) =>
        p.X >= Min.X - GeometryTolerance.Distance && p.X <= Max.X + GeometryTolerance.Distance &&
        p.Y >= Min.Y - GeometryTolerance.Distance && p.Y <= Max.Y + GeometryTolerance.Distance;

    public BoundingBox2D Union(BoundingBox2D other)
    {
        if (!IsValid) return other;
        if (!other.IsValid) return this;
        return new BoundingBox2D(
            new Point2D(Math.Min(Min.X, other.Min.X), Math.Min(Min.Y, other.Min.Y)),
            new Point2D(Math.Max(Max.X, other.Max.X), Math.Max(Max.Y, other.Max.Y)));
    }

    public BoundingBox2D Expand(double margin) =>
        new(new Point2D(Min.X - margin, Min.Y - margin),
            new Point2D(Max.X + margin, Max.Y + margin));

    public bool Intersects(BoundingBox2D other) =>
        Min.X <= other.Max.X + GeometryTolerance.Distance &&
        Max.X >= other.Min.X - GeometryTolerance.Distance &&
        Min.Y <= other.Max.Y + GeometryTolerance.Distance &&
        Max.Y >= other.Min.Y - GeometryTolerance.Distance;

    public static BoundingBox2D FromPoints(IEnumerable<Point2D> points)
    {
        double minX = double.MaxValue, minY = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue;
        bool any = false;
        foreach (var p in points)
        {
            any = true;
            minX = Math.Min(minX, p.X);
            minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X);
            maxY = Math.Max(maxY, p.Y);
        }
        return any ? new BoundingBox2D(new Point2D(minX, minY), new Point2D(maxX, maxY)) : Empty;
    }
}

/// <summary>Аффинное преобразование: поворот вокруг центра, масштаб и перенос.</summary>
public readonly struct Transform2D
{
    public Point2D Translation { get; }
    public double RotationDeg { get; }
    public double Scale { get; }

    public Transform2D(Point2D translation, double rotationDeg = 0, double scale = 1)
    {
        Translation = translation;
        RotationDeg = rotationDeg;
        Scale = scale;
    }

    public static Transform2D Identity { get; } = new Transform2D(new Point2D(0, 0));

    public Point2D Apply(Point2D p)
    {
        double rad = RotationDeg * Math.PI / 180.0;
        double cos = Math.Cos(rad);
        double sin = Math.Sin(rad);
        double x = p.X * Scale;
        double y = p.Y * Scale;
        return new Point2D(
            Translation.X + x * cos - y * sin,
            Translation.Y + x * sin + y * cos);
    }

    public Point2D ApplyInverse(Point2D p)
    {
        double rad = -RotationDeg * Math.PI / 180.0;
        double cos = Math.Cos(rad);
        double sin = Math.Sin(rad);
        double x = p.X - Translation.X;
        double y = p.Y - Translation.Y;
        double inv = Scale != 0 ? 1.0 / Scale : 1.0;
        return new Point2D(
            (x * cos - y * sin) * inv,
            (x * sin + y * cos) * inv);
    }

    public Transform2D Then(Transform2D other) =>
        new(other.Apply(Translation), RotationDeg + other.RotationDeg, Scale * other.Scale);
}

/// <summary>Единые допуски сравнения. Везде в ядре используется только через них.</summary>
public static class GeometryTolerance
{
    /// <summary>Линейный допуск сравнения (в тех же единицах, что и координаты).</summary>
    public const double Distance = 1e-6;

    /// <summary>Угловой допуск в радианах.</summary>
    public const double Angle = 1e-9;

    /// <summary>Число знаков округления для хеширования.</summary>
    public const int RoundingDigits = 6;
}
