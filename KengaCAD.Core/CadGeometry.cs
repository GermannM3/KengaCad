using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD.Core;

/// <summary>
/// Геометрические операции над сущностями документа: перенос, поворот, зеркало,
/// масштаб, обрезка/продление, скругление. Живёт в ядре — без SkiaSharp и WPF,
/// поэтому всё это проверяется тестом без окна.
/// </summary>
public static class CadGeometry
{
    public static double DistancePointToSegment(Point2D p, Point2D a, Point2D b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double lenSq = dx * dx + dy * dy;
        if (lenSq < 1e-9) return p.DistanceTo(a);
        double t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq, 0, 1);
        var proj = new Point2D(a.X + t * dx, a.Y + t * dy);
        return proj.DistanceTo(p);
    }

    public static Point2D RotatePoint(Point2D p, Point2D center, double angleRad) => p.Rotate(angleRad, center);

    public static void RotateEntity(CadEntity ent, Point2D center, double angleRad)
    {
        switch (ent)
        {
            case LineEntity l:
                l.Start = RotatePoint(l.Start, center, angleRad);
                l.End = RotatePoint(l.End, center, angleRad);
                break;
            case CircleEntity c:
                c.Center = RotatePoint(c.Center, center, angleRad);
                break;
            case RectangleEntity r:
            {
                var p0 = RotatePoint(new Point2D(r.X0, r.Y0), center, angleRad);
                var p1 = RotatePoint(new Point2D(r.X1, r.Y1), center, angleRad);
                r.X0 = Math.Min(p0.X, p1.X); r.Y0 = Math.Min(p0.Y, p1.Y);
                r.X1 = Math.Max(p0.X, p1.X); r.Y1 = Math.Max(p0.Y, p1.Y);
                break;
            }
            case PolylineEntity pl:
                for (int i = 0; i < pl.Points.Count; i++)
                    pl.Points[i] = RotatePoint(pl.Points[i], center, angleRad);
                break;
            case ArcEntity arc:
                arc.Center = RotatePoint(arc.Center, center, angleRad);
                arc.StartAngle += angleRad * 180.0 / Math.PI;
                break;
            case TextEntity t:
                t.Position = RotatePoint(t.Position, center, angleRad);
                break;
            case DimLinearEntity d:
                d.P1 = RotatePoint(d.P1, center, angleRad);
                d.P2 = RotatePoint(d.P2, center, angleRad);
                d.DimLinePoint = RotatePoint(d.DimLinePoint, center, angleRad);
                break;
            case DimRadiusEntity dr:
                dr.Center = RotatePoint(dr.Center, center, angleRad);
                dr.LabelPoint = RotatePoint(dr.LabelPoint, center, angleRad);
                break;
        }
    }

    public static void MirrorEntity(CadEntity ent, Point2D a, Point2D b)
    {
        Point2D MirrorPt(Point2D p)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double lenSq = dx * dx + dy * dy;
            if (lenSq < 1e-9) return p;
            double t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq;
            var proj = new Point2D(a.X + t * dx, a.Y + t * dy);
            return new Point2D(2 * proj.X - p.X, 2 * proj.Y - p.Y);
        }

        switch (ent)
        {
            case LineEntity l:
                l.Start = MirrorPt(l.Start);
                l.End = MirrorPt(l.End);
                break;
            case CircleEntity c:
                c.Center = MirrorPt(c.Center);
                break;
            case RectangleEntity r:
            {
                var p0 = MirrorPt(new Point2D(r.X0, r.Y0));
                var p1 = MirrorPt(new Point2D(r.X1, r.Y1));
                r.X0 = Math.Min(p0.X, p1.X); r.Y0 = Math.Min(p0.Y, p1.Y);
                r.X1 = Math.Max(p0.X, p1.X); r.Y1 = Math.Max(p0.Y, p1.Y);
                break;
            }
            case PolylineEntity pl:
                for (int i = 0; i < pl.Points.Count; i++)
                    pl.Points[i] = MirrorPt(pl.Points[i]);
                // Зеркало меняет направление обхода: дуга переворачивается.
                for (int i = 0; i < pl.Bulges.Count; i++)
                    pl.Bulges[i] = -pl.Bulges[i];
                break;
            case ArcEntity arc:
                arc.Center = MirrorPt(arc.Center);
                arc.StartAngle = -arc.StartAngle;
                arc.SweepAngle = -arc.SweepAngle;
                break;
            case TextEntity t:
                t.Position = MirrorPt(t.Position);
                break;
            case DimLinearEntity d:
                d.P1 = MirrorPt(d.P1); d.P2 = MirrorPt(d.P2); d.DimLinePoint = MirrorPt(d.DimLinePoint);
                break;
            case DimRadiusEntity dr:
                dr.Center = MirrorPt(dr.Center);
                dr.LabelPoint = MirrorPt(dr.LabelPoint);
                break;
        }
    }

    public static void MoveEntity(CadEntity ent, Point2D delta)
    {
        switch (ent)
        {
            case LineEntity l:
                l.Start = new Point2D(l.Start.X + delta.X, l.Start.Y + delta.Y);
                l.End = new Point2D(l.End.X + delta.X, l.End.Y + delta.Y);
                break;
            case CircleEntity c:
                c.Center = new Point2D(c.Center.X + delta.X, c.Center.Y + delta.Y);
                break;
            case RectangleEntity r:
                r.X0 += delta.X; r.Y0 += delta.Y; r.X1 += delta.X; r.Y1 += delta.Y;
                break;
            case PolylineEntity pl:
                for (int i = 0; i < pl.Points.Count; i++)
                    pl.Points[i] = new Point2D(pl.Points[i].X + delta.X, pl.Points[i].Y + delta.Y);
                break;
            case ArcEntity a:
                a.Center = new Point2D(a.Center.X + delta.X, a.Center.Y + delta.Y);
                break;
            case TextEntity t:
                t.Position = new Point2D(t.Position.X + delta.X, t.Position.Y + delta.Y);
                break;
            case DimLinearEntity d:
                d.P1 = new Point2D(d.P1.X + delta.X, d.P1.Y + delta.Y);
                d.P2 = new Point2D(d.P2.X + delta.X, d.P2.Y + delta.Y);
                d.DimLinePoint = new Point2D(d.DimLinePoint.X + delta.X, d.DimLinePoint.Y + delta.Y);
                break;
            case DimRadiusEntity dr:
                dr.Center = new Point2D(dr.Center.X + delta.X, dr.Center.Y + delta.Y);
                dr.LabelPoint = new Point2D(dr.LabelPoint.X + delta.X, dr.LabelPoint.Y + delta.Y);
                break;
            case EllipseEntity e:
                e.Center = new Point2D(e.Center.X + delta.X, e.Center.Y + delta.Y);
                break;
            case SplineEntity s:
                for (int i = 0; i < s.ControlPoints.Count; i++)
                    s.ControlPoints[i] = new Point2D(s.ControlPoints[i].X + delta.X, s.ControlPoints[i].Y + delta.Y);
                break;
            case HatchEntity h:
                MoveEntity(h.Boundary, delta);
                break;
            case BlockReferenceEntity br:
                br.InsertPoint = new Point2D(br.InsertPoint.X + delta.X, br.InsertPoint.Y + delta.Y);
                break;
            case MTextEntity mt:
                mt.Position = new Point2D(mt.Position.X + delta.X, mt.Position.Y + delta.Y);
                break;
            case DimDiameterEntity dd:
                dd.Center = new Point2D(dd.Center.X + delta.X, dd.Center.Y + delta.Y);
                dd.LabelPoint = new Point2D(dd.LabelPoint.X + delta.X, dd.LabelPoint.Y + delta.Y);
                break;
            case DimAngularEntity da:
                da.Vertex = new Point2D(da.Vertex.X + delta.X, da.Vertex.Y + delta.Y);
                da.P1 = new Point2D(da.P1.X + delta.X, da.P1.Y + delta.Y);
                da.P2 = new Point2D(da.P2.X + delta.X, da.P2.Y + delta.Y);
                da.LabelPoint = new Point2D(da.LabelPoint.X + delta.X, da.LabelPoint.Y + delta.Y);
                break;
        }
    }

    public static void ScaleEntity(CadEntity ent, Point2D center, double factor)
    {
        Point2D ScalePt(Point2D p) => new(
            center.X + (p.X - center.X) * factor,
            center.Y + (p.Y - center.Y) * factor);

        switch (ent)
        {
            case LineEntity l:
                l.Start = ScalePt(l.Start);
                l.End = ScalePt(l.End);
                break;
            case CircleEntity c:
                c.Center = ScalePt(c.Center);
                c.Radius *= factor;
                break;
            case RectangleEntity r:
            {
                var p0 = ScalePt(new Point2D(r.X0, r.Y0));
                var p1 = ScalePt(new Point2D(r.X1, r.Y1));
                r.X0 = Math.Min(p0.X, p1.X); r.Y0 = Math.Min(p0.Y, p1.Y);
                r.X1 = Math.Max(p0.X, p1.X); r.Y1 = Math.Max(p0.Y, p1.Y);
                break;
            }
            case PolylineEntity pl:
                for (int i = 0; i < pl.Points.Count; i++)
                    pl.Points[i] = ScalePt(pl.Points[i]);
                break;
            case ArcEntity a:
                a.Center = ScalePt(a.Center);
                a.Radius *= factor;
                break;
            case TextEntity t:
                t.Position = ScalePt(t.Position);
                t.Height *= factor;
                break;
            case DimLinearEntity d:
                d.P1 = ScalePt(d.P1); d.P2 = ScalePt(d.P2); d.DimLinePoint = ScalePt(d.DimLinePoint);
                break;
            case DimRadiusEntity dr:
                dr.Center = ScalePt(dr.Center);
                dr.Radius *= factor;
                dr.LabelPoint = ScalePt(dr.LabelPoint);
                break;
            case EllipseEntity e:
                e.Center = ScalePt(e.Center);
                e.MajorRadius *= factor;
                e.MinorRadius *= factor;
                break;
            case SplineEntity s:
                for (int i = 0; i < s.ControlPoints.Count; i++)
                    s.ControlPoints[i] = ScalePt(s.ControlPoints[i]);
                break;
            case HatchEntity h:
                ScaleEntity(h.Boundary, center, factor);
                h.Spacing *= factor;
                break;
            case BlockReferenceEntity br:
                br.InsertPoint = ScalePt(br.InsertPoint);
                br.Scale *= factor;
                break;
            case MTextEntity mt:
                mt.Position = ScalePt(mt.Position);
                mt.Height *= factor;
                mt.Width *= factor;
                break;
            case DimDiameterEntity dd:
                dd.Center = ScalePt(dd.Center);
                dd.Radius *= factor;
                dd.LabelPoint = ScalePt(dd.LabelPoint);
                break;
            case DimAngularEntity da:
                da.Vertex = ScalePt(da.Vertex);
                da.P1 = ScalePt(da.P1);
                da.P2 = ScalePt(da.P2);
                da.LabelPoint = ScalePt(da.LabelPoint);
                break;
        }
    }

    public static CadEntity? CloneEntity(CadEntity ent, Point2D delta)
    {
        var copy = ent.Clone();
        if (delta.X != 0 || delta.Y != 0)
            MoveEntity(copy, delta);
        return copy;
    }

    public static List<(Point2D A, Point2D B)> GetSegments(CadEntity ent)
    {
        var segs = new List<(Point2D, Point2D)>();
        switch (ent)
        {
            case LineEntity l:
                segs.Add((l.Start, l.End));
                break;
            case RectangleEntity r:
                segs.Add((new(r.X0, r.Y0), new(r.X1, r.Y0)));
                segs.Add((new(r.X1, r.Y0), new(r.X1, r.Y1)));
                segs.Add((new(r.X1, r.Y1), new(r.X0, r.Y1)));
                segs.Add((new(r.X0, r.Y1), new(r.X0, r.Y0)));
                break;
            case PolylineEntity pl:
                for (int i = 0; i < pl.Points.Count - 1; i++)
                    segs.Add((pl.Points[i], pl.Points[i + 1]));
                break;
        }
        return segs;
    }

    public static bool TrySegmentIntersection(Point2D a1, Point2D a2, Point2D b1, Point2D b2, out Point2D hit)
    {
        hit = default;
        double d = (a2.X - a1.X) * (b2.Y - b1.Y) - (a2.Y - a1.Y) * (b2.X - b1.X);
        if (Math.Abs(d) < 1e-9) return false;
        double ua = ((b2.X - b1.X) * (a1.Y - b1.Y) - (b2.Y - b1.Y) * (a1.X - b1.X)) / d;
        double ub = ((a2.X - a1.X) * (a1.Y - b1.Y) - (a2.Y - a1.Y) * (a1.X - b1.X)) / d;
        if (ua < 0 || ua > 1 || ub < 0 || ub > 1) return false;
        hit = new Point2D(a1.X + ua * (a2.X - a1.X), a1.Y + ua * (a2.Y - a1.Y));
        return true;
    }

    public static bool TryTrimLine(LineEntity line, CadEntity boundary, Point2D pickPoint, out LineEntity? result)
    {
        result = null;
        var boundarySegs = GetSegments(boundary);
        var hits = new List<(Point2D pt, double t)>();
        foreach (var (b1, b2) in boundarySegs)
        {
            if (TrySegmentIntersection(line.Start, line.End, b1, b2, out var hit))
            {
                double t = ParamOnSegment(line.Start, line.End, hit);
                if (t > 0.001 && t < 0.999)
                    hits.Add((hit, t));
            }
        }
        if (hits.Count == 0) return false;

        double pickT = ParamOnSegment(line.Start, line.End, pickPoint);
        hits.Sort((x, y) => x.t.CompareTo(y.t));
        var nearest = hits.OrderBy(h => Math.Abs(h.t - pickT)).First();
        if (pickT < nearest.t)
            result = new LineEntity(line.Start, nearest.pt, line.Color, line.Layer);
        else
            result = new LineEntity(nearest.pt, line.End, line.Color, line.Layer);
        return result != null;
    }

    public static bool TryExtendLine(LineEntity line, CadEntity boundary, Point2D pickPoint, out LineEntity? result)
    {
        result = null;
        var boundarySegs = GetSegments(boundary);
        var dir = new Vector2D(line.End.X - line.Start.X, line.End.Y - line.Start.Y);
        double len = Math.Sqrt(dir.X * dir.X + dir.Y * dir.Y);
        if (len < 1e-9) return false;
        dir = new Vector2D(dir.X / len, dir.Y / len);

        double pickTStart = pickPoint.DistanceTo(line.Start);
        double pickTEnd = pickPoint.DistanceTo(line.End);
        bool extendFromStart = pickTStart < pickTEnd;

        Point2D rayStart = extendFromStart ? line.Start : line.End;
        Point2D rayDir = extendFromStart
            ? new Point2D(rayStart.X - dir.X * 10000, rayStart.Y - dir.Y * 10000)
            : new Point2D(rayStart.X + dir.X * 10000, rayStart.Y + dir.Y * 10000);

        Point2D? bestHit = null;
        double bestDist = double.MaxValue;
        foreach (var (b1, b2) in boundarySegs)
        {
            if (TryRaySegmentIntersection(rayStart, rayDir, b1, b2, out var hit))
            {
                double d = rayStart.DistanceTo(hit);
                if (d > 1 && d < bestDist)
                {
                    bestDist = d;
                    bestHit = hit;
                }
            }
        }
        if (bestHit == null) return false;
        result = extendFromStart
            ? new LineEntity(bestHit.Value, line.End, line.Color, line.Layer)
            : new LineEntity(line.Start, bestHit.Value, line.Color, line.Layer);
        return true;
    }

    private static bool TryRaySegmentIntersection(Point2D r1, Point2D r2, Point2D s1, Point2D s2, out Point2D hit)
    {
        hit = default;
        double rdx = r2.X - r1.X, rdy = r2.Y - r1.Y;
        double sdx = s2.X - s1.X, sdy = s2.Y - s1.Y;
        double d = rdx * sdy - rdy * sdx;
        if (Math.Abs(d) < 1e-9) return false;
        double ua = ((s1.X - r1.X) * sdy - (s1.Y - r1.Y) * sdx) / d;
        double ub = ((s1.X - r1.X) * rdy - (s1.Y - r1.Y) * rdx) / d;
        if (ua < 0 || ub < 0 || ub > 1) return false;
        hit = new Point2D(r1.X + ua * rdx, r1.Y + ua * rdy);
        return true;
    }

    private static double ParamOnSegment(Point2D a, Point2D b, Point2D p)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double lenSq = dx * dx + dy * dy;
        if (lenSq < 1e-9) return 0;
        return Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq, 0, 1);
    }

    public static ArcEntity? TryFilletLines(LineEntity l1, LineEntity l2, double radius)
    {
        if (!TryLineIntersectionInfinite(l1, l2, out var corner)) return null;
        double d1 = corner.DistanceTo(l1.Start) > corner.DistanceTo(l1.End)
            ? corner.DistanceTo(l1.Start) : corner.DistanceTo(l1.End);
        double d2 = corner.DistanceTo(l2.Start) > corner.DistanceTo(l2.End)
            ? corner.DistanceTo(l2.Start) : corner.DistanceTo(l2.End);
        if (radius > d1 * 0.9 || radius > d2 * 0.9 || radius < 1) return null;

        var dir1 = NormalizeAwayFrom(corner, l1);
        var dir2 = NormalizeAwayFrom(corner, l2);
        double angle = Math.Acos(Math.Clamp(dir1.X * dir2.X + dir1.Y * dir2.Y, -1, 1));
        if (angle < 0.05 || angle > Math.PI - 0.05) return null;

        double tanHalf = Math.Tan(angle * 0.5);
        double dist = radius / tanHalf;
        var t1 = new Point2D(corner.X + dir1.X * dist, corner.Y + dir1.Y * dist);
        var t2 = new Point2D(corner.X + dir2.X * dist, corner.Y + dir2.Y * dist);
        var center = new Point2D((t1.X + t2.X) * 0.5, (t1.Y + t2.Y) * 0.5);
        double r = center.DistanceTo(t1);
        double start = Math.Atan2(t1.Y - center.Y, t1.X - center.X) * 180 / Math.PI;
        double end = Math.Atan2(t2.Y - center.Y, t2.X - center.X) * 180 / Math.PI;
        double sweep = end - start;
        if (sweep > 180) sweep -= 360;
        if (sweep < -180) sweep += 360;
        return new ArcEntity(center, r, start, sweep, l1.Color, l1.Layer);
    }

    private static Vector2D NormalizeAwayFrom(Point2D corner, LineEntity line)
    {
        var far = corner.DistanceTo(line.Start) > corner.DistanceTo(line.End) ? line.Start : line.End;
        double dx = far.X - corner.X, dy = far.Y - corner.Y;
        double len = Math.Sqrt(dx * dx + dy * dy);
        return len < 1e-9 ? new Vector2D(1, 0) : new Vector2D(dx / len, dy / len);
    }

    /// <summary>
    /// Фаска между двумя линиями (CHAMFER): от угла пересечения отступают на
    /// <paramref name="distance"/> по каждой линии, линии укорачиваются, между
    /// точками отступа вставляется отрезок фаски.
    /// </summary>
    public static bool TryChamferLines(LineEntity l1, LineEntity l2, double distance,
        out LineEntity? trim1, out LineEntity? trim2, out LineEntity? chamfer)
    {
        trim1 = null; trim2 = null; chamfer = null;
        if (distance < 1e-6) return false;
        if (!TryLineIntersectionInfinite(l1, l2, out var corner)) return false;

        double d1 = corner.DistanceTo(l1.Start) > corner.DistanceTo(l1.End)
            ? corner.DistanceTo(l1.Start) : corner.DistanceTo(l1.End);
        double d2 = corner.DistanceTo(l2.Start) > corner.DistanceTo(l2.End)
            ? corner.DistanceTo(l2.Start) : corner.DistanceTo(l2.End);
        if (distance > d1 * 0.9 || distance > d2 * 0.9) return false;

        var dir1 = NormalizeAwayFrom(corner, l1);
        var dir2 = NormalizeAwayFrom(corner, l2);
        double angle = Math.Acos(Math.Clamp(dir1.X * dir2.X + dir1.Y * dir2.Y, -1, 1));
        if (angle < 0.05 || angle > Math.PI - 0.05) return false;

        var t1 = new Point2D(corner.X + dir1.X * distance, corner.Y + dir1.Y * distance);
        var t2 = new Point2D(corner.X + dir2.X * distance, corner.Y + dir2.Y * distance);

        // Дальний от угла конец каждой линии остаётся на месте.
        var far1 = corner.DistanceTo(l1.Start) >= corner.DistanceTo(l1.End) ? l1.Start : l1.End;
        var far2 = corner.DistanceTo(l2.Start) >= corner.DistanceTo(l2.End) ? l2.Start : l2.End;

        trim1 = new LineEntity(far1, t1, l1.Color, l1.Layer);
        trim2 = new LineEntity(far2, t2, l2.Color, l2.Layer);
        chamfer = new LineEntity(t1, t2, l1.Color, l1.Layer);
        return true;
    }

    public static bool TryLineIntersectionInfinite(LineEntity l1, LineEntity l2, out Point2D hit)    {
        hit = default;
        double d = (l1.End.X - l1.Start.X) * (l2.End.Y - l2.Start.Y) - (l1.End.Y - l1.Start.Y) * (l2.End.X - l2.Start.X);
        if (Math.Abs(d) < 1e-9) return false;
        double ua = ((l2.End.X - l2.Start.X) * (l1.Start.Y - l2.Start.Y) - (l2.End.Y - l2.Start.Y) * (l1.Start.X - l2.Start.X)) / d;
        hit = new Point2D(l1.Start.X + ua * (l1.End.X - l1.Start.X), l1.Start.Y + ua * (l1.End.Y - l1.Start.Y));
        return true;
    }

    /// <summary>
    /// Растягивание (STRETCH): вершины сущности, попавшие в рамку, сдвигаются
    /// на <paramref name="delta"/>, остальные остаются на месте. Возвращает true,
    /// если что-то сдвинулось.
    /// </summary>
    public static bool StretchEntity(CadEntity entity, CadBounds window, Point2D delta)
    {
        bool Inside(Point2D p) =>
            p.X >= window.MinX && p.X <= window.MaxX && p.Y >= window.MinY && p.Y <= window.MaxY;

        bool changed = false;
        void MoveIfInside(ref Point2D p)
        {
            if (!Inside(p)) return;
            p = new Point2D(p.X + delta.X, p.Y + delta.Y);
            changed = true;
        }

        switch (entity)
        {
            case LineEntity l:
            {
                var s = l.Start; var e = l.End;
                MoveIfInside(ref s);
                MoveIfInside(ref e);
                if (changed) { l.Start = s; l.End = e; }
                break;
            }
            case PolylineEntity pl:
                for (int i = 0; i < pl.Points.Count; i++)
                {
                    var p = pl.Points[i];
                    if (!Inside(p)) continue;
                    pl.Points[i] = new Point2D(p.X + delta.X, p.Y + delta.Y);
                    changed = true;
                }
                break;
            case RectangleEntity r:
            {
                var p0 = new Point2D(r.X0, r.Y0);
                var p1 = new Point2D(r.X1, r.Y1);
                MoveIfInside(ref p0);
                MoveIfInside(ref p1);
                if (changed)
                {
                    r.X0 = Math.Min(p0.X, p1.X); r.Y0 = Math.Min(p0.Y, p1.Y);
                    r.X1 = Math.Max(p0.X, p1.X); r.Y1 = Math.Max(p0.Y, p1.Y);
                }
                break;
            }
            case CircleEntity c:
            {
                var center = c.Center;
                MoveIfInside(ref center);
                if (changed) c.Center = center;
                break;
            }
            case ArcEntity a:
            {
                var center = a.Center;
                MoveIfInside(ref center);
                if (changed) a.Center = center;
                break;
            }
            case TextEntity t:
            {
                var pos = t.Position;
                MoveIfInside(ref pos);
                if (changed) t.Position = pos;
                break;
            }
            case DimLinearEntity d:
            {
                var p1 = d.P1; var p2 = d.P2; var dp = d.DimLinePoint;
                MoveIfInside(ref p1);
                MoveIfInside(ref p2);
                MoveIfInside(ref dp);
                if (changed) { d.P1 = p1; d.P2 = p2; d.DimLinePoint = dp; }
                break;
            }
            case DimRadiusEntity dr:
            {
                var center = dr.Center; var label = dr.LabelPoint;
                MoveIfInside(ref center);
                MoveIfInside(ref label);
                if (changed) { dr.Center = center; dr.LabelPoint = label; }
                break;
            }
        }
        return changed;
    }

    /// <summary>
    /// Прямоугольный массив (ARRAY): копии сущности по сетке
    /// <paramref name="rows"/> × <paramref name="columns"/> с шагом
    /// (<paramref name="dx"/>, <paramref name="dy"/>). Исходная сущность остаётся
    /// на месте, возвращаются только копии (без неё самой).
    /// </summary>
    public static List<CadEntity> ArrayEntity(CadEntity entity, int rows, int columns, double dx, double dy)
    {
        var result = new List<CadEntity>();
        if (rows < 1) rows = 1;
        if (columns < 1) columns = 1;
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < columns; c++)
            {
                if (r == 0 && c == 0) continue;   // позиция оригинала
                var copy = entity.Clone();
                copy.Id = EntityId.NewId();
                MoveEntity(copy, new Point2D(c * dx, r * dy));
                result.Add(copy);
            }
        }
        return result;
    }

    /// <summary>
    /// Круговой массив (POLARARRAY): <paramref name="count"/> копий вокруг
    /// <paramref name="center"/> на дуге <paramref name="fillAngleDeg"/> градусов.
    /// Оригинал остаётся на месте (i=0), возвращаются копии i=1..count-1.
    /// При <paramref name="rotateCopies"/> каждая копия доворачивается на свой угол.
    /// </summary>
    public static List<CadEntity> ArrayPolar(CadEntity entity, Point2D center, int count,
        double fillAngleDeg = 360.0, bool rotateCopies = true)
    {
        var result = new List<CadEntity>();
        if (count < 2) return result;
        if (Math.Abs(fillAngleDeg) < 1e-9) return result;

        // При заполнении 360° шаг = 360/count (копии не слипаются с оригиналом);
        // при меньшем заполнении шаг = fill/(count-1), как в AutoCAD.
        double step = Math.Abs(fillAngleDeg) >= 360.0 - 1e-9
            ? fillAngleDeg / count
            : fillAngleDeg / (count - 1);

        for (int i = 1; i < count; i++)
        {
            double angleRad = step * i * Math.PI / 180.0;
            var copy = entity.Clone();
            copy.Id = EntityId.NewId();
            if (rotateCopies)
            {
                // Орбита вокруг центра + поворот ориентации (стандартный POLARARRAY).
                RotateEntity(copy, center, angleRad);
            }
            else
            {
                // Орбита позиции без поворота ориентации: вращаем якорь (центр bounds)
                // вокруг центра и переносим копию на смещение якоря.
                var bounds = entity.GetBounds();
                var anchor = new Point2D((bounds.MinX + bounds.MaxX) * 0.5, (bounds.MinY + bounds.MaxY) * 0.5);
                double dx = anchor.X - center.X, dy = anchor.Y - center.Y;
                double cos = Math.Cos(angleRad), sin = Math.Sin(angleRad);
                var newAnchor = new Point2D(center.X + dx * cos - dy * sin, center.Y + dx * sin + dy * cos);
                MoveEntity(copy, new Point2D(newAnchor.X - anchor.X, newAnchor.Y - anchor.Y));
            }
            result.Add(copy);
        }
        return result;
    }

    /// <summary>Точка на ломаной на расстоянии <paramref name="distance"/> от её начала.</summary>
    public static (Point2D Point, double AngleRad) PointOnPath(IReadOnlyList<Point2D> path, double distance)
    {
        if (path == null || path.Count == 0) return (new Point2D(0, 0), 0);
        if (path.Count == 1) return (path[0], 0);

        double remaining = Math.Max(0, distance);
        for (int i = 0; i < path.Count - 1; i++)
        {
            double segLen = path[i].DistanceTo(path[i + 1]);
            if (segLen <= 1e-12) continue;
            if (remaining <= segLen)
            {
                double t = remaining / segLen;
                var p = new Point2D(
                    path[i].X + (path[i + 1].X - path[i].X) * t,
                    path[i].Y + (path[i + 1].Y - path[i].Y) * t);
                double angle = Math.Atan2(path[i + 1].Y - path[i].Y, path[i + 1].X - path[i].X);
                return (p, angle);
            }
            remaining -= segLen;
        }
        // За пределами — последняя точка.
        var last = path[^1];
        double lastAngle = Math.Atan2(last.Y - path[^2].Y, last.X - path[^2].X);
        return (last, lastAngle);
    }

    /// <summary>Полная длина ломаной.</summary>
    public static double PathLength(IReadOnlyList<Point2D> path)
    {
        if (path == null) return 0;
        double len = 0;
        for (int i = 0; i < path.Count - 1; i++) len += path[i].DistanceTo(path[i + 1]);
        return len;
    }

    /// <summary>
    /// Массив по траектории (PATHARRAY): <paramref name="count"/> копий, равномерно
    /// распределённых вдоль ломаной <paramref name="path"/> (от начала до конца).
    /// Каждая копия доворачивается по касательной к пути. Оригинал не включается —
    /// возвращаются все <paramref name="count"/> копий.
    /// </summary>
    public static List<CadEntity> ArrayAlongPath(CadEntity entity, IReadOnlyList<Point2D> path, int count)
    {
        var result = new List<CadEntity>();
        if (entity == null || path == null || path.Count < 2 || count < 1) return result;

        double total = PathLength(path);
        if (total <= 1e-9) return result;

        for (int i = 0; i < count; i++)
        {
            // Равномерные позиции: i/(count-1) при count>1, иначе 0.
            double t = count > 1 ? (double)i / (count - 1) : 0;
            var (p, angle) = PointOnPath(path, t * total);

            var copy = entity.Clone();
            copy.Id = EntityId.NewId();
            // Позиционируем по первой точке оригинала: сдвигаем так, чтобы её «якорь»
            // (началоbounds) совпал с точкой на пути, и доворачиваем по касательной.
            var bounds = entity.GetBounds();
            double anchorX = bounds.MinX;
            double anchorY = (bounds.MinY + bounds.MaxY) * 0.5;
            MoveEntity(copy, new Point2D(p.X - anchorX, p.Y - anchorY));
            RotateEntity(copy, p, angle);
            result.Add(copy);
        }
        return result;
    }

    /// <summary>
    /// Собрать одну ломаную из отрезков (PEDIT/JOIN). Концы, совпадающие в пределах
    /// <paramref name="tolerance"/>, считаются одной вершиной. Разветвления
    /// (вершина с более чем двумя сегментами) и несвязанные группы отрезков —
    /// не ломаная: результат false.
    /// </summary>
    public static bool TryJoinLines(IEnumerable<LineEntity> lines, double tolerance, out PolylineEntity? result)
    {
        result = null;
        if (tolerance <= 0) tolerance = 1e-6;

        var source = lines?.ToList() ?? new List<LineEntity>();
        var segments = source
            .Where(l => l.Start.DistanceTo(l.End) > 1e-9)
            .Select(l => (A: l.Start, B: l.End))
            .ToList();
        if (segments.Count < 2) return false;

        // Узлы: совпадающие (в пределах tolerance) концы объединяем в одну вершину.
        var nodes = new List<Point2D>();
        int NodeIndex(Point2D p)
        {
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i].DistanceTo(p) <= tolerance) return i;
            nodes.Add(p);
            return nodes.Count - 1;
        }

        var ends = new int[segments.Count * 2];
        for (int i = 0; i < segments.Count; i++)
        {
            ends[i * 2] = NodeIndex(segments[i].A);
            ends[i * 2 + 1] = NodeIndex(segments[i].B);
        }

        int Degree(int node)
        {
            int count = 0;
            foreach (var end in ends) if (end == node) count++;
            return count;
        }

        foreach (var node in ends.Distinct())
            if (Degree(node) > 2) return false;   // разветвление — ломаную не собрать

        // Старт: открытая вершина (степень 1). Если их нет — все узлы по паре
        // сегментов, значит контур замкнут.
        int start = -1;
        bool closed = true;
        foreach (var node in ends.Distinct())
        {
            if (Degree(node) != 2) { start = node; closed = false; break; }
        }
        if (start < 0) start = ends[0];

        var used = new bool[segments.Count];
        var points = new List<Point2D> { nodes[start] };
        int current = start;
        while (true)
        {
            int seg = -1, next = -1;
            for (int i = 0; i < segments.Count; i++)
            {
                if (used[i]) continue;
                if (ends[i * 2] == current) { seg = i; next = ends[i * 2 + 1]; break; }
                if (ends[i * 2 + 1] == current) { seg = i; next = ends[i * 2]; break; }
            }
            if (seg < 0) break;
            used[seg] = true;
            points.Add(nodes[next]);
            current = next;
            if (closed && current == start) break;
        }

        // Часть отрезков осталась — это несколько разных контуров, а не одна ломаная.
        foreach (var u in used) if (!u) return false;
        if (points.Count < 2) return false;
        for (int i = 1; i < points.Count; i++)
            if (points[i].DistanceTo(points[i - 1]) <= 1e-9) return false;

        // Замкнутая ломаная: последняя точка совпадает с первой, дубль убираем.
        if (points.Count > 1 && points[0].DistanceTo(points[points.Count - 1]) <= tolerance)
        {
            points.RemoveAt(points.Count - 1);
            closed = true;
        }

        result = new PolylineEntity(points, source[0].Color, source[0].Layer, closed);
        return true;
    }

    public static List<CadEntity> InstantiateBlock(CadBlockDefinition block, Point2D insertPoint)
    {
        var delta = new Point2D(insertPoint.X - block.BasePoint.X, insertPoint.Y - block.BasePoint.Y);
        return block.Entities.Select(e => CloneEntity(e, delta)!).ToList();
    }

    /// <summary>
    /// Смещение сущности (OFFSET) на <paramref name="distance"/> в сторону точки
    /// <paramref name="side"/>. Поддерживаются линия, окружность, дуга,
    /// прямоугольник и полилиния; null — если смещение невозможно.
    /// </summary>
    public static CadEntity? OffsetEntity(CadEntity entity, double distance, Point2D side)
    {
        if (distance < 1e-6) return null;

        switch (entity)
        {
            case LineEntity l:
            {
                double dx = l.End.X - l.Start.X, dy = l.End.Y - l.Start.Y;
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1e-9) return null;
                double nx = -dy / len, ny = dx / len;   // нормаль слева
                double sign = (side.X - l.Start.X) * nx + (side.Y - l.Start.Y) * ny >= 0 ? 1 : -1;
                double ox = nx * distance * sign, oy = ny * distance * sign;
                return new LineEntity(new Point2D(l.Start.X + ox, l.Start.Y + oy),
                    new Point2D(l.End.X + ox, l.End.Y + oy), l.Color, l.Layer);
            }
            case CircleEntity c:
            {
                bool inward = side.DistanceTo(c.Center) < c.Radius;
                double r = inward ? c.Radius - distance : c.Radius + distance;
                return r < 1e-6 ? null : new CircleEntity(c.Center, r, c.Color, c.Layer);
            }
            case ArcEntity a:
            {
                bool inward = side.DistanceTo(a.Center) < a.Radius;
                double r = inward ? a.Radius - distance : a.Radius + distance;
                return r < 1e-6 ? null : new ArcEntity(a.Center, r, a.StartAngle, a.SweepAngle, a.Color, a.Layer);
            }
            case RectangleEntity r:
            {
                bool inside = side.X > r.X0 && side.X < r.X1 && side.Y > r.Y0 && side.Y < r.Y1;
                if (inside)
                {
                    double nx0 = r.X0 + distance, ny0 = r.Y0 + distance;
                    double nx1 = r.X1 - distance, ny1 = r.Y1 - distance;
                    if (nx1 - nx0 < 1e-6 || ny1 - ny0 < 1e-6) return null;
                    return new RectangleEntity(new Point2D(nx0, ny0), new Point2D(nx1, ny1), r.Color, r.Layer);
                }
                return new RectangleEntity(new Point2D(r.X0 - distance, r.Y0 - distance),
                    new Point2D(r.X1 + distance, r.Y1 + distance), r.Color, r.Layer);
            }
            case PolylineEntity pl:
                return OffsetPolyline(pl, distance, side);
            default:
                return null;
        }
    }

    /// <summary>
    /// Смещение полилинии: смещённые сегменты, вершины — пересечения смежных
    /// смещённых линий; если они параллельны, берётся сдвиг вершины по нормали.
    /// </summary>
    private static PolylineEntity? OffsetPolyline(PolylineEntity pl, double distance, Point2D side)
    {
        // Дуги раскладываем точками: смещение работает с хордами, иначе дуга
        // потерялась бы (точное смещение дуги — отдельная тяжёлая задача).
        var pts = pl.HasBulges ? pl.Flatten() : pl.Points;
        int n = pts.Count;
        if (n < 2) return null;

        int segCount = pl.IsClosed ? n : n - 1;
        var dirs = new Vector2D[segCount];
        var normals = new Vector2D[segCount];
        for (int i = 0; i < segCount; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % n];
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-9) return null;
            dirs[i] = new Vector2D(dx / len, dy / len);
            normals[i] = new Vector2D(-dy / len, dx / len);
        }

        // Сторона — по ближайшему к точке сегменту.
        double sign = 1;
        double best = double.MaxValue;
        for (int i = 0; i < segCount; i++)
        {
            double d = DistancePointToSegment(side, pts[i], pts[(i + 1) % n]);
            if (d < best)
            {
                best = d;
                sign = (side.X - pts[i].X) * normals[i].X + (side.Y - pts[i].Y) * normals[i].Y >= 0 ? 1 : -1;
            }
        }

        double d0 = distance * sign;
        Point2D OffsetPoint(int seg) =>
            new(pts[seg].X + normals[seg].X * d0, pts[seg].Y + normals[seg].Y * d0);

        Point2D Corner(int prevSeg, int nextSeg)
        {
            var o1 = OffsetPoint(prevSeg);
            var o2 = OffsetPoint(nextSeg);
            // Пересечение бесконечных прямых: смещённые линии могут не
            // пересекаться внутри отрезков, а вершина всё равно нужна.
            double denom = dirs[prevSeg].X * dirs[nextSeg].Y - dirs[prevSeg].Y * dirs[nextSeg].X;
            if (Math.Abs(denom) > 1e-9)
            {
                double t = ((o2.X - o1.X) * dirs[nextSeg].Y - (o2.Y - o1.Y) * dirs[nextSeg].X) / denom;
                return new Point2D(o1.X + dirs[prevSeg].X * t, o1.Y + dirs[prevSeg].Y * t);
            }
            return OffsetPoint(nextSeg);
        }

        var result = new List<Point2D>(n);
        if (pl.IsClosed)
        {
            for (int i = 0; i < n; i++)
                result.Add(Corner((i - 1 + segCount) % segCount, i));
        }
        else
        {
            result.Add(OffsetPoint(0));
            for (int i = 1; i < n - 1; i++)
                result.Add(Corner(i - 1, i));
            // Конечная вершина сдвигается по нормали последнего сегмента.
            var last = pts[n - 1];
            result.Add(new Point2D(
                last.X + normals[segCount - 1].X * d0,
                last.Y + normals[segCount - 1].Y * d0));
        }
        return new PolylineEntity(result, pl.Color, pl.Layer, pl.IsClosed);
    }

    public static CadBounds GetBounds(IEnumerable<CadEntity> entities)
    {
        var b = CadBounds.Empty;
        foreach (var e in entities)
            b = b.Union(e.GetBounds());
        return b;
    }
}
