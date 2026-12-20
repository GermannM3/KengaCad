using System;
using System.Collections.Generic;

namespace KengaCAD.Core;

/// <summary>Результат проекции точки на геометрический объект.</summary>
public readonly struct ProjectionResult
{
    public Point2D Closest { get; }
    public double Distance { get; }

    public ProjectionResult(Point2D closest, double distance)
    {
        Closest = closest;
        Distance = distance;
    }
}

/// <summary>Ближайшая точка на отрезке, окружности или дуге.</summary>
public static class DistanceService
{
    public static ProjectionResult PointToSegment(Point2D point, Segment2D segment)
    {
        var d = segment.Start.VectorTo(segment.End);
        double len2 = d.Dot(d);
        if (len2 < GeometryTolerance.Distance * GeometryTolerance.Distance)
        {
            return new ProjectionResult(segment.Start, point.DistanceTo(segment.Start));
        }

        var ap = segment.Start.VectorTo(point);
        double t = ap.Dot(d) / len2;
        t = Math.Clamp(t, 0.0, 1.0);
        var closest = segment.PointAt(t);
        return new ProjectionResult(closest, point.DistanceTo(closest));
    }

    public static double PointToLine(Point2D point, Segment2D line)
    {
        var d = line.Direction;
        var ap = line.Start.VectorTo(point);
        // перпендикулярная составляющая ap относительно d
        double cross = d.Cross(ap);
        return Math.Abs(cross);
    }

    public static ProjectionResult PointToCircle(Point2D point, Circle2D circle)
    {
        var v = circle.Center.VectorTo(point);
        if (v.Length < GeometryTolerance.Distance)
        {
            var farthest = circle.PointAtDeg(0);
            return new ProjectionResult(farthest, circle.Radius);
        }

        var dir = v.Normalized();
        var closest = new Point2D(
            circle.Center.X + dir.X * circle.Radius,
            circle.Center.Y + dir.Y * circle.Radius);
        return new ProjectionResult(closest, point.DistanceTo(closest));
    }

    public static ProjectionResult PointToArc(Point2D point, Arc2D arc)
    {
        var v = arc.Center.VectorTo(point);
        if (v.Length >= GeometryTolerance.Distance)
        {
            double angle = v.AngleDeg();
            if (arc.ContainsAngleDeg(angle))
            {
                var onArc = arc.PointAtDeg(angle);
                return new ProjectionResult(onArc, point.DistanceTo(onArc));
            }
        }
        else
        {
            // точка в центре дуги: ближайшая — середина дуги
            var mid = arc.PointAtDeg(arc.StartAngleDeg + arc.SweepAngleDeg / 2.0);
            return new ProjectionResult(mid, arc.Radius);
        }

        // угол вне дуги → ближе всего один из концов
        var start = arc.StartPoint;
        var end = arc.EndPoint;
        double ds = point.DistanceTo(start);
        double de = point.DistanceTo(end);
        return ds <= de
            ? new ProjectionResult(start, ds)
            : new ProjectionResult(end, de);
    }
}

/// <summary>Проекции точки на объекты (используется OSNAP и командами).</summary>
public static class ProjectionService
{
    public static Point2D ProjectOntoSegment(Point2D point, Segment2D segment) =>
        DistanceService.PointToSegment(point, segment).Closest;

    public static Point2D ProjectOntoCircle(Point2D point, Circle2D circle) =>
        DistanceService.PointToCircle(point, circle).Closest;

    /// <summary>Проекция на дугу; null, если угол точки вне дуги.</summary>
    public static Point2D? ProjectOntoArc(Point2D point, Arc2D arc)
    {
        var v = arc.Center.VectorTo(point);
        if (v.Length < GeometryTolerance.Distance)
            return arc.PointAtDeg(arc.StartAngleDeg + arc.SweepAngleDeg / 2.0);
        double angle = v.AngleDeg();
        return arc.ContainsAngleDeg(angle) ? arc.PointAtDeg(angle) : null;
    }
}

/// <summary>Пересечения отрезков, окружностей и дуг.</summary>
public static class IntersectionService
{
    /// <summary>Пересечение двух отрезков (в пределах их длины). null — не пересекаются.</summary>
    public static Point2D? SegmentSegment(Segment2D a, Segment2D b)
    {
        var p = a.Start;
        var r = new Vector2D(a.End.X - a.Start.X, a.End.Y - a.Start.Y);
        var q = b.Start;
        var s = new Vector2D(b.End.X - b.Start.X, b.End.Y - b.Start.Y);

        double denom = r.Cross(s);
        if (Math.Abs(denom) < GeometryTolerance.Distance)
            return null; // параллельны или коллинеарны

        var qp = p.VectorTo(q);
        double t = qp.Cross(s) / denom;
        double u = qp.Cross(r) / denom;

        const double eps = 1e-9;
        if (t < -eps || t > 1 + eps || u < -eps || u > 1 + eps)
            return null;

        return p.Lerp(a.End, Math.Clamp(t, 0.0, 1.0));
    }

    /// <summary>Пересечение двух бесконечных прямых. null — параллельны.</summary>
    public static Point2D? LineLine(Segment2D a, Segment2D b)
    {
        var p = a.Start;
        var r = a.Direction;
        var q = b.Start;
        var s = b.Direction;

        double denom = r.Cross(s);
        if (Math.Abs(denom) < GeometryTolerance.Distance)
            return null;

        var qp = p.VectorTo(q);
        double t = qp.Cross(s) / denom;
        return new Point2D(p.X + r.X * t, p.Y + r.Y * t);
    }

    /// <summary>Пересечения отрезка с окружностью (0, 1 или 2 точки).</summary>
    public static List<Point2D> SegmentCircle(Segment2D segment, Circle2D circle)
    {
        var result = new List<Point2D>();
        var d = new Vector2D(segment.End.X - segment.Start.X, segment.End.Y - segment.Start.Y);
        // f = начало отрезка минус центр (стандартная запись квадратного уравнения)
        var f = circle.Center.VectorTo(segment.Start);

        double a = d.Dot(d);
        if (a < GeometryTolerance.Distance * GeometryTolerance.Distance)
        {
            if (Math.Abs(segment.Start.DistanceTo(circle.Center) - circle.Radius) <= GeometryTolerance.Distance)
                result.Add(segment.Start);
            return result;
        }

        double b = 2 * f.Dot(d);
        double c = f.Dot(f) - circle.Radius * circle.Radius;
        double disc = b * b - 4 * a * c;
        if (disc < -GeometryTolerance.Distance)
            return result;

        if (disc < 0) disc = 0;
        double sqrt = Math.Sqrt(disc);

        AddUnique(result, segment, (-b - sqrt) / (2 * a));
        AddUnique(result, segment, (-b + sqrt) / (2 * a));
        return result;
    }

    private static void AddUnique(List<Point2D> result, Segment2D segment, double t)
    {
        const double eps = 1e-9;
        if (t < -eps || t > 1 + eps) return;
        var p = segment.PointAt(Math.Clamp(t, 0.0, 1.0));
        foreach (var existing in result)
            if (existing.DistanceTo(p) <= GeometryTolerance.Distance)
                return;
        result.Add(p);
    }

    /// <summary>Пересечения двух окружностей (0, 1 или 2 точки).</summary>
    public static List<Point2D> CircleCircle(Circle2D a, Circle2D b)
    {
        var result = new List<Point2D>();
        double d = a.Center.DistanceTo(b.Center);
        if (d < GeometryTolerance.Distance)
            return result; // концентрические
        if (d > a.Radius + b.Radius + GeometryTolerance.Distance)
            return result;
        if (d < Math.Abs(a.Radius - b.Radius) - GeometryTolerance.Distance)
            return result;

        double x = (a.Radius * a.Radius - b.Radius * b.Radius + d * d) / (2 * d);
        double h2 = a.Radius * a.Radius - x * x;
        if (h2 < -GeometryTolerance.Distance) return result;
        if (h2 < 0) h2 = 0;
        double h = Math.Sqrt(h2);

        var dir = a.Center.VectorTo(b.Center).Normalized();
        var basePoint = new Point2D(a.Center.X + dir.X * x, a.Center.Y + dir.Y * x);
        var perp = new Vector2D(-dir.Y, dir.X);

        if (h <= GeometryTolerance.Distance)
        {
            result.Add(basePoint);
            return result;
        }

        result.Add(new Point2D(basePoint.X + perp.X * h, basePoint.Y + perp.Y * h));
        result.Add(new Point2D(basePoint.X - perp.X * h, basePoint.Y - perp.Y * h));
        return result;
    }

    /// <summary>Пересечения отрезка с дугой.</summary>
    public static List<Point2D> SegmentArc(Segment2D segment, Arc2D arc)
    {
        var result = new List<Point2D>();
        foreach (var p in SegmentCircle(segment, arc.ToCircle()))
        {
            var v = arc.Center.VectorTo(p);
            if (v.Length < GeometryTolerance.Distance) continue;
            if (arc.ContainsAngleDeg(v.AngleDeg()))
                result.Add(p);
        }
        return result;
    }
}
