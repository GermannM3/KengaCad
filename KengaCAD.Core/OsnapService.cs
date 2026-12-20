using System;
using System.Collections.Generic;

namespace KengaCAD.Core;

/// <summary>Вид объектной привязки (OSNAP).</summary>
public enum OsnapKind
{
    Endpoint,
    Midpoint,
    Center,
    Intersection,
    Quadrant,
    Perpendicular,
    Tangent,
    Nearest
}

/// <summary>
/// Геометрия, по которой ищутся привязки. Реализуется адаптером над сущностями
/// (в WPF-клиенте — CadSnapGeometry).
/// </summary>
public interface ISnapGeometry
{
    bool IsVisible { get; }
    IReadOnlyList<Segment2D> Segments { get; }
    IReadOnlyList<Arc2D> Arcs { get; }
    IReadOnlyList<Circle2D> Circles { get; }
    /// <summary>Явный центр (для окружности/дуги/прямоугольника); может быть null.</summary>
    Point2D? Center { get; }
}

/// <summary>Настройки поиска привязки.</summary>
public sealed class OsnapOptions
{
    /// <summary>Радиус захвата в миллиметрах (мир).</summary>
    public double ToleranceMm { get; set; } = 15;

    /// <summary>Включённые виды привязок.</summary>
    public HashSet<OsnapKind> Enabled { get; set; } = DefaultEnabled();

    public static HashSet<OsnapKind> DefaultEnabled() => new()
    {
        OsnapKind.Endpoint,
        OsnapKind.Midpoint,
        OsnapKind.Center,
        OsnapKind.Intersection,
        OsnapKind.Quadrant,
        OsnapKind.Nearest
    };

    public static OsnapOptions Default() => new();

    public static OsnapOptions For(params OsnapKind[] kinds) =>
        new() { Enabled = new HashSet<OsnapKind>(kinds) };

    public bool IsEnabled(OsnapKind kind) => Enabled.Contains(kind);
}

/// <summary>Найденная привязка.</summary>
public sealed class OsnapResult
{
    public Point2D Point { get; init; }
    public OsnapKind Kind { get; init; }
    public ISnapGeometry? Source { get; init; }
    public double Distance { get; init; }
}

/// <summary>
/// Настоящая объектная привязка: конец, середина, центр, пересечение, квадрант,
/// проекция, касательная, ближайшая точка. Заменяет прежний grid-snap.
/// </summary>
public static class OsnapService
{
    private static readonly OsnapKind[] PriorityOrder =
    {
        OsnapKind.Endpoint,
        OsnapKind.Midpoint,
        OsnapKind.Center,
        OsnapKind.Intersection,
        OsnapKind.Quadrant,
        OsnapKind.Perpendicular,
        OsnapKind.Tangent,
        OsnapKind.Nearest
    };

    private static int Priority(OsnapKind kind)
    {
        for (int i = 0; i < PriorityOrder.Length; i++)
            if (PriorityOrder[i] == kind) return i;
        return PriorityOrder.Length;
    }

    private readonly struct Candidate
    {
        public Point2D Point { get; }
        public OsnapKind Kind { get; }
        public ISnapGeometry? Source { get; }
        public double Distance { get; }

        public Candidate(Point2D point, OsnapKind kind, ISnapGeometry? source, double distance)
        {
            Point = point;
            Kind = kind;
            Source = source;
            Distance = distance;
        }
    }

    /// <summary>
    /// Найти ближайшую привязку к точке target среди видимых сущностей.
    /// Возвращает null, если в пределах допуска ничего нет.
    /// </summary>
    public static OsnapResult? Resolve(Point2D target, IReadOnlyList<ISnapGeometry> entities, OsnapOptions options)
    {
        if (entities == null || entities.Count == 0 || options == null)
            return null;

        double tol = Math.Max(0, options.ToleranceMm);
        var candidates = new List<Candidate>();

        foreach (var entity in entities)
        {
            if (entity == null || !entity.IsVisible) continue;
            CollectPerEntity(target, entity, options, tol, candidates);
        }

        if (options.IsEnabled(OsnapKind.Intersection))
            CollectIntersections(target, entities, options, tol, candidates);

        if (candidates.Count == 0)
            return null;

        Candidate best = candidates[0];
        foreach (var c in candidates)
        {
            if (c.Distance < best.Distance - 1e-9)
                best = c;
            else if (Math.Abs(c.Distance - best.Distance) <= 1e-9 &&
                     Priority(c.Kind) < Priority(best.Kind))
                best = c;
        }

        return new OsnapResult
        {
            Point = best.Point,
            Kind = best.Kind,
            Source = best.Source,
            Distance = best.Distance
        };
    }

    private static void CollectPerEntity(Point2D target, ISnapGeometry entity, OsnapOptions options,
        double tol, List<Candidate> candidates)
    {
        if (options.IsEnabled(OsnapKind.Endpoint))
        {
            foreach (var s in entity.Segments)
            {
                Add(candidates, target, s.Start, OsnapKind.Endpoint, entity, tol);
                Add(candidates, target, s.End, OsnapKind.Endpoint, entity, tol);
            }
            foreach (var a in entity.Arcs)
            {
                Add(candidates, target, a.StartPoint, OsnapKind.Endpoint, entity, tol);
                Add(candidates, target, a.EndPoint, OsnapKind.Endpoint, entity, tol);
            }
        }

        if (options.IsEnabled(OsnapKind.Midpoint))
        {
            foreach (var s in entity.Segments)
                Add(candidates, target, s.Midpoint, OsnapKind.Midpoint, entity, tol);
        }

        if (options.IsEnabled(OsnapKind.Center))
        {
            if (entity.Center.HasValue)
                Add(candidates, target, entity.Center.Value, OsnapKind.Center, entity, tol);
            foreach (var a in entity.Arcs)
                Add(candidates, target, a.Center, OsnapKind.Center, entity, tol);
            foreach (var c in entity.Circles)
                Add(candidates, target, c.Center, OsnapKind.Center, entity, tol);
        }

        if (options.IsEnabled(OsnapKind.Quadrant))
        {
            foreach (var c in entity.Circles)
            {
                Add(candidates, target, c.PointAtDeg(0), OsnapKind.Quadrant, entity, tol);
                Add(candidates, target, c.PointAtDeg(90), OsnapKind.Quadrant, entity, tol);
                Add(candidates, target, c.PointAtDeg(180), OsnapKind.Quadrant, entity, tol);
                Add(candidates, target, c.PointAtDeg(270), OsnapKind.Quadrant, entity, tol);
            }
            foreach (var a in entity.Arcs)
            {
                foreach (double ang in new[] { 0.0, 90.0, 180.0, 270.0 })
                    if (a.ContainsAngleDeg(ang))
                        Add(candidates, target, a.PointAtDeg(ang), OsnapKind.Quadrant, entity, tol);
            }
        }

        if (options.IsEnabled(OsnapKind.Perpendicular))
        {
            foreach (var s in entity.Segments)
            {
                var proj = ProjectionService.ProjectOntoSegment(target, s);
                // проекция, совпавшая с концом, — это Endpoint, а не перпендикуляр
                if (proj.DistanceTo(s.Start) > GeometryTolerance.Distance &&
                    proj.DistanceTo(s.End) > GeometryTolerance.Distance)
                    Add(candidates, target, proj, OsnapKind.Perpendicular, entity, tol);
            }
        }

        if (options.IsEnabled(OsnapKind.Tangent))
        {
            foreach (var c in entity.Circles)
                foreach (var p in TangentPoints(target, c))
                    Add(candidates, target, p, OsnapKind.Tangent, entity, tol);
            foreach (var a in entity.Arcs)
                foreach (var p in TangentPoints(target, a.ToCircle()))
                    if (a.ContainsAngleDeg(a.Center.VectorTo(p).AngleDeg()))
                        Add(candidates, target, p, OsnapKind.Tangent, entity, tol);
        }

        if (options.IsEnabled(OsnapKind.Nearest))
        {
            foreach (var s in entity.Segments)
            {
                var nr = DistanceService.PointToSegment(target, s);
                Add(candidates, target, nr.Closest, OsnapKind.Nearest, entity, tol);
            }
            foreach (var c in entity.Circles)
            {
                var nr = DistanceService.PointToCircle(target, c);
                Add(candidates, target, nr.Closest, OsnapKind.Nearest, entity, tol);
            }
            foreach (var a in entity.Arcs)
            {
                var nr = DistanceService.PointToArc(target, a);
                Add(candidates, target, nr.Closest, OsnapKind.Nearest, entity, tol);
            }
        }
    }

    private static void CollectIntersections(Point2D target, IReadOnlyList<ISnapGeometry> entities,
        OsnapOptions options, double tol, List<Candidate> candidates)
    {
        var visible = new List<ISnapGeometry>();
        foreach (var e in entities)
            if (e != null && e.IsVisible) visible.Add(e);

        for (int i = 0; i < visible.Count; i++)
        {
            var a = visible[i];
            // сегмент-сегмент внутри одной сущности (самопересечение полилинии)
            CollectSegmentSegment(target, a.Segments, a.Segments, a, tol, candidates);

            for (int j = i + 1; j < visible.Count; j++)
            {
                var b = visible[j];
                CollectSegmentSegment(target, a.Segments, b.Segments, a, tol, candidates);
                CollectSegmentCircle(target, a.Segments, b.Circles, a, tol, candidates);
                CollectSegmentCircle(target, b.Segments, a.Circles, a, tol, candidates);
                CollectCircleCircle(target, a.Circles, b.Circles, a, tol, candidates);
            }
        }
    }

    private static void CollectSegmentSegment(Point2D target, IReadOnlyList<Segment2D> first,
        IReadOnlyList<Segment2D> second, ISnapGeometry source, double tol, List<Candidate> candidates)
    {
        foreach (var s1 in first)
        {
            foreach (var s2 in second)
            {
                if (s1.Equals(s2)) continue;
                var p = IntersectionService.SegmentSegment(s1, s2);
                if (p.HasValue) Add(candidates, target, p.Value, OsnapKind.Intersection, source, tol);
            }
        }
    }

    private static void CollectSegmentCircle(Point2D target, IReadOnlyList<Segment2D> segments,
        IReadOnlyList<Circle2D> circles, ISnapGeometry source, double tol, List<Candidate> candidates)
    {
        foreach (var s in segments)
        {
            foreach (var c in circles)
            {
                foreach (var p in IntersectionService.SegmentCircle(s, c))
                    Add(candidates, target, p, OsnapKind.Intersection, source, tol);
            }
        }
    }

    private static void CollectCircleCircle(Point2D target, IReadOnlyList<Circle2D> first,
        IReadOnlyList<Circle2D> second, ISnapGeometry source, double tol, List<Candidate> candidates)
    {
        foreach (var c1 in first)
        {
            foreach (var c2 in second)
            {
                if (c1.Equals(c2)) continue;
                foreach (var p in IntersectionService.CircleCircle(c1, c2))
                    Add(candidates, target, p, OsnapKind.Intersection, source, tol);
            }
        }
    }

    /// <summary>Точки касания из внешней точки target к окружности.</summary>
    public static List<Point2D> TangentPoints(Point2D target, Circle2D circle)
    {
        var result = new List<Point2D>();
        double d = target.DistanceTo(circle.Center);
        if (d <= circle.Radius + GeometryTolerance.Distance) return result;

        double baseAngle = circle.Center.VectorTo(target).AngleDeg();
        double alpha = Math.Acos(Math.Clamp(circle.Radius / d, -1.0, 1.0)) * 180.0 / Math.PI;

        result.Add(circle.PointAtDeg(baseAngle + alpha));
        result.Add(circle.PointAtDeg(baseAngle - alpha));
        return result;
    }

    private static void Add(List<Candidate> candidates, Point2D target, Point2D point,
        OsnapKind kind, ISnapGeometry source, double tolerance)
    {
        double distance = target.DistanceTo(point);
        if (distance > tolerance + 1e-9) return;
        candidates.Add(new Candidate(point, kind, source, distance));
    }
}
