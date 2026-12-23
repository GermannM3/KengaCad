using System;
using System.Collections.Generic;
using KengaCAD.Core;
using SkiaSharp;

namespace KengaCAD
{
    /// <summary>
    /// Мост между моделью чертежа (ядро, Point2D) и рисованием Skia.
    /// Модель не знает про Skia — только этот файл переводит координаты и цвет.
    /// </summary>
    public static class CadRenderer
    {
        /// <summary>Допуск попадания по умолчанию, в мировых единицах чертежа.</summary>
        public const float DefaultTolerance = 10f;

        public static SKPoint ToSk(Point2D p) => new((float)p.X, (float)p.Y);

        public static Point2D ToCore(SKPoint p) => new(p.X, p.Y);

        /// <summary>CadColor → цвет WPF (для индикаторов и списков).</summary>
        public static System.Windows.Media.Color ToWpf(CadColor color) =>
            System.Windows.Media.Color.FromRgb(color.R, color.G, color.B);

        /// <summary>Цвет WPF → CadColor.</summary>
        public static CadColor FromWpf(System.Windows.Media.Color color) =>
            CadColor.FromRgb(color.R, color.G, color.B);

        private static SKColor ToSkColor(CadColor color) =>
            new(color.R, color.G, color.B, color.A);

        private static SKPaint StrokePaint(CadEntity entity, float width) => new()
        {
            Color = ToSkColor(entity.Color),
            StrokeWidth = width,
            IsAntialias = true,
            IsStroke = true
        };

        private static void DrawSelectionDot(SKCanvas canvas, Point2D center)
        {
            using var sel = new SKPaint { Color = SKColors.Cyan, StrokeWidth = 1f, IsAntialias = true, IsStroke = true };
            canvas.DrawCircle(ToSk(center), 5, sel);
        }

        /// <summary>Нарисовать одну сущность.</summary>
        public static void Draw(CadEntity entity, SKCanvas canvas)
        {
            switch (entity)
            {
                case LineEntity line:
                    DrawLine(line, canvas);
                    break;
                case CircleEntity circle:
                    DrawCircle(circle, canvas);
                    break;
                case RectangleEntity rect:
                    DrawRectangle(rect, canvas);
                    break;
                case PolylineEntity poly:
                    DrawPolyline(poly, canvas);
                    break;
                case ArcEntity arc:
                    DrawArc(arc, canvas);
                    break;
                case TextEntity text:
                    DrawText(text, canvas);
                    break;
                case DimLinearEntity dimLinear:
                    DrawDimLinear(dimLinear, canvas);
                    break;
                case DimRadiusEntity dimRadius:
                    DrawDimRadius(dimRadius, canvas);
                    break;
                case EllipseEntity ellipse:
                    DrawEllipse(ellipse, canvas);
                    break;
                case SplineEntity spline:
                    DrawSpline(spline, canvas);
                    break;
                case BlockReferenceEntity blockRef:
                    DrawBlockReference(blockRef, canvas);
                    break;
                case HatchEntity hatch:
                    DrawHatch(hatch, canvas);
                    break;
            }
        }

        /// <summary>Нарисовать список сущностей.</summary>
        public static void DrawAll(IEnumerable<CadEntity> entities, SKCanvas canvas)
        {
            foreach (var e in entities) Draw(e, canvas);
        }

        /// <summary>Попадание курсора: сущность или null.</summary>
        public static bool IsHit(CadEntity entity, SKPoint point, float tolerance = DefaultTolerance)
        {
            switch (entity)
            {
                case LineEntity line:
                    return CadGeometry.DistancePointToSegment(ToCore(point), line.Start, line.End) < tolerance;

                case CircleEntity circle:
                    return Math.Abs(ToCore(point).DistanceTo(circle.Center) - circle.Radius) < tolerance;

                case RectangleEntity rect:
                {
                    double tol = tolerance / 2.0;
                    if (point.X < rect.X0 - tol || point.X > rect.X1 + tol ||
                        point.Y < rect.Y0 - tol || point.Y > rect.Y1 + tol) return false;
                    return point.X <= rect.X0 + tol || point.X >= rect.X1 - tol ||
                           point.Y <= rect.Y0 + tol || point.Y >= rect.Y1 - tol;
                }

                case PolylineEntity poly:
                {
                    var core = ToCore(point);
                    for (int i = 0; i < poly.Points.Count - 1; i++)
                        if (CadGeometry.DistancePointToSegment(core, poly.Points[i], poly.Points[i + 1]) < tolerance)
                            return true;
                    if (poly.IsClosed && poly.Points.Count > 2 &&
                        CadGeometry.DistancePointToSegment(core, poly.Points[^1], poly.Points[0]) < tolerance)
                        return true;
                    return false;
                }

                case ArcEntity arc:
                {
                    var core = ToCore(point);
                    double dist = core.DistanceTo(arc.Center);
                    if (Math.Abs(dist - arc.Radius) > tolerance) return false;
                    double angle = NormAngle(Math.Atan2(point.Y - arc.Center.Y, point.X - arc.Center.X) * 180.0 / Math.PI);
                    double s = NormAngle(arc.StartAngle);
                    double sweep = arc.SweepAngle;
                    return sweep >= 0
                        ? NormAngle(angle - s) <= sweep
                        : NormAngle(s - angle) <= -sweep;
                }

                case TextEntity text:
                {
                    var b = text.GetBounds();
                    return point.X >= b.MinX - 5 && point.X <= b.MaxX + 5 &&
                           point.Y >= b.MinY - 5 && point.Y <= b.MaxY + 5;
                }

                case DimLinearEntity dim:
                {
                    var core = ToCore(point);
                    return CadGeometry.DistancePointToSegment(core, dim.P1, dim.P2) < tolerance ||
                           CadGeometry.DistancePointToSegment(core, dim.Mid, dim.DimLinePoint) < tolerance;
                }

                case DimRadiusEntity dimRadius:
                    return CadGeometry.DistancePointToSegment(ToCore(point), dimRadius.Center, dimRadius.Edge) < tolerance;

                case EllipseEntity ellipse:
                {
                    // Приблизительный hit-test: расстояние до ближайшей точки аппроксимации
                    var core = ToCore(point);
                    foreach (var p in ellipse.GetPoints(32))
                        if (core.DistanceTo(p) < tolerance * 2)
                            return true;
                    return false;
                }

                case SplineEntity spline:
                {
                    var core = ToCore(point);
                    foreach (var p in spline.Sample(8))
                        if (core.DistanceTo(p) < tolerance * 2)
                            return true;
                    return false;
                }

                case BlockReferenceEntity blockRef:
                {
                    var core = ToCore(point);
                    return core.DistanceTo(blockRef.InsertPoint) < 50 * blockRef.Scale + tolerance;
                }

                case HatchEntity hatch:
                    return hatch.Boundary.HitTest(ToCore(point), tolerance);

                default:
                    return false;
            }
        }

        private static double NormAngle(double a)
        {
            a %= 360.0;
            if (a < 0) a += 360.0;
            return a;
        }

        // ── рисование ───────────────────────────────────────────────────────────

        private static void DrawLine(LineEntity line, SKCanvas canvas)
        {
            using var paint = StrokePaint(line, line.IsSelected ? 3f : 2f);
            canvas.DrawLine(ToSk(line.Start), ToSk(line.End), paint);
            if (line.IsSelected)
            {
                DrawSelectionDot(canvas, line.Start);
                DrawSelectionDot(canvas, line.End);
            }
        }

        private static void DrawCircle(CircleEntity circle, SKCanvas canvas)
        {
            using var paint = StrokePaint(circle, circle.IsSelected ? 3f : 2f);
            canvas.DrawCircle(ToSk(circle.Center), (float)circle.Radius, paint);
            if (circle.IsSelected)
            {
                using var sel = new SKPaint { Color = SKColors.Cyan, StrokeWidth = 1f, IsAntialias = true, IsStroke = true };
                canvas.DrawCircle(ToSk(circle.Center), (float)circle.Radius + 5, sel);
            }
        }

        private static void DrawRectangle(RectangleEntity rect, SKCanvas canvas)
        {
            using var paint = StrokePaint(rect, rect.IsSelected ? 3f : 2f);
            canvas.DrawLine((float)rect.X0, (float)rect.Y0, (float)rect.X1, (float)rect.Y0, paint);
            canvas.DrawLine((float)rect.X1, (float)rect.Y0, (float)rect.X1, (float)rect.Y1, paint);
            canvas.DrawLine((float)rect.X1, (float)rect.Y1, (float)rect.X0, (float)rect.Y1, paint);
            canvas.DrawLine((float)rect.X0, (float)rect.Y1, (float)rect.X0, (float)rect.Y0, paint);
        }

        private static void DrawPolyline(PolylineEntity poly, SKCanvas canvas)
        {
            if (poly.Points.Count < 2) return;
            using var paint = StrokePaint(poly, poly.IsSelected ? 3f : 2f);
            for (int i = 0; i < poly.Points.Count - 1; i++)
                canvas.DrawLine(ToSk(poly.Points[i]), ToSk(poly.Points[i + 1]), paint);
            if (poly.IsClosed)
                canvas.DrawLine(ToSk(poly.Points[^1]), ToSk(poly.Points[0]), paint);
        }

        private static void DrawArc(ArcEntity arc, SKCanvas canvas)
        {
            using var paint = StrokePaint(arc, arc.IsSelected ? 3f : 2f);
            paint.Style = SKPaintStyle.Stroke;
            var rect = new SKRect(
                (float)(arc.Center.X - arc.Radius), (float)(arc.Center.Y - arc.Radius),
                (float)(arc.Center.X + arc.Radius), (float)(arc.Center.Y + arc.Radius));
            using var path = new SKPath();
            path.AddArc(rect, (float)arc.StartAngle, (float)arc.SweepAngle);
            canvas.DrawPath(path, paint);
            if (arc.IsSelected) DrawSelectionDot(canvas, arc.Center);
        }

        private static void DrawText(TextEntity text, SKCanvas canvas)
        {
            using var paint = new SKPaint
            {
                Color = ToSkColor(text.Color),
                TextSize = (float)text.Height,
                IsAntialias = true,
                IsStroke = false
            };
            canvas.DrawText(text.Text, (float)text.Position.X, (float)text.Position.Y, paint);
            if (text.IsSelected)
            {
                var b = text.GetBounds();
                using var sel = new SKPaint { Color = SKColors.Cyan, StrokeWidth = 1f, IsAntialias = true, IsStroke = true };
                canvas.DrawRect((float)(b.MinX - 2), (float)(b.MinY - 2), (float)(b.Width + 4), (float)(b.Height + 4), sel);
            }
        }

        private static void DrawDimLinear(DimLinearEntity dim, SKCanvas canvas)
        {
            using var paint = StrokePaint(dim, dim.IsSelected ? 2f : 1f);
            using var textPaint = new SKPaint
            {
                Color = ToSkColor(dim.Color),
                TextSize = 14f,
                IsAntialias = true
            };
            canvas.DrawLine(ToSk(dim.P1), ToSk(dim.P2), paint);
            canvas.DrawLine(ToSk(dim.Mid), ToSk(dim.DimLinePoint), paint);
            canvas.DrawText($"{dim.Distance:F1}", (float)dim.DimLinePoint.X, (float)(dim.DimLinePoint.Y - 4), textPaint);
        }

        private static void DrawDimRadius(DimRadiusEntity dim, SKCanvas canvas)
        {
            using var paint = StrokePaint(dim, dim.IsSelected ? 2f : 1f);
            using var textPaint = new SKPaint
            {
                Color = ToSkColor(dim.Color),
                TextSize = 14f,
                IsAntialias = true
            };
            canvas.DrawLine(ToSk(dim.Center), ToSk(dim.Edge), paint);
            canvas.DrawLine(ToSk(dim.Edge), ToSk(dim.LabelPoint), paint);
            canvas.DrawText($"R{dim.Radius:F1}", (float)dim.LabelPoint.X, (float)(dim.LabelPoint.Y - 4), textPaint);
        }

        private static void DrawEllipse(EllipseEntity ellipse, SKCanvas canvas)
        {
            using var paint = StrokePaint(ellipse, ellipse.IsSelected ? 2f : 1f);
            var points = ellipse.GetPoints(64);
            if (points.Count < 2) return;
            using var path = new SKPath();
            path.MoveTo(ToSk(points[0]));
            for (int i = 1; i < points.Count; i++)
                path.LineTo(ToSk(points[i]));
            path.Close();
            canvas.DrawPath(path, paint);
        }

        private static void DrawSpline(SplineEntity spline, SKCanvas canvas)
        {
            using var paint = StrokePaint(spline, spline.IsSelected ? 2f : 1f);
            var points = spline.Sample(16);
            if (points.Count < 2) return;
            using var path = new SKPath();
            path.MoveTo(ToSk(points[0]));
            for (int i = 1; i < points.Count; i++)
                path.LineTo(ToSk(points[i]));
            canvas.DrawPath(path, paint);
        }

        private static void DrawBlockReference(BlockReferenceEntity blockRef, SKCanvas canvas)
        {
            // Блок рисуется как крест в точке вставки (реальные сущности — после резолва)
            using var paint = StrokePaint(blockRef, blockRef.IsSelected ? 2f : 1f);
            double r = 10 * blockRef.Scale;
            canvas.DrawLine(ToSk(new Point2D(blockRef.InsertPoint.X - r, blockRef.InsertPoint.Y)),
                ToSk(new Point2D(blockRef.InsertPoint.X + r, blockRef.InsertPoint.Y)), paint);
            canvas.DrawLine(ToSk(new Point2D(blockRef.InsertPoint.X, blockRef.InsertPoint.Y - r)),
                ToSk(new Point2D(blockRef.InsertPoint.X, blockRef.InsertPoint.Y + r)), paint);
        }

        private static void DrawHatch(HatchEntity hatch, SKCanvas canvas)
        {
            // Граница — тонкая, штриховка — основная
            using var boundaryPaint = StrokePaint(hatch, 1f);
            var boundary = hatch.Boundary;
            if (boundary.Points.Count >= 2)
            {
                using var path = new SKPath();
                path.MoveTo(ToSk(boundary.Points[0]));
                for (int i = 1; i < boundary.Points.Count; i++)
                    path.LineTo(ToSk(boundary.Points[i]));
                if (boundary.IsClosed) path.Close();
                canvas.DrawPath(path, boundaryPaint);
            }

            // Линии штриховки, обрезанные по границе (упрощённо: рисуем все, клип — границей)
            using var hatchPaint = StrokePaint(hatch, hatch.IsSelected ? 2f : 1f);
            canvas.Save();
            using (var clip = new SKPath())
            {
                if (boundary.Points.Count >= 3)
                {
                    clip.MoveTo(ToSk(boundary.Points[0]));
                    for (int i = 1; i < boundary.Points.Count; i++)
                        clip.LineTo(ToSk(boundary.Points[i]));
                    clip.Close();
                    canvas.ClipPath(clip);
                }
            }
            foreach (var (start, end) in hatch.GetHatchLines())
                canvas.DrawLine(ToSk(start), ToSk(end), hatchPaint);
            canvas.Restore();
        }
    }
}