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
            StrokeWidth = LineweightToWidth(entity, width),
            IsAntialias = true,
            IsStroke = true,
            PathEffect = DashEffect(entity.Linetype)
        };

        /// <summary>Толщина линии: базовая ширина умножается на отношение
        /// толщины сущности (мм) к базовой 0.25 мм; ноль — базовая.</summary>
        private static float LineweightToWidth(CadEntity entity, float width) =>
            entity.Lineweight > 0 ? width * (float)(entity.Lineweight / 0.25) : width;

        /// <summary>Эффект штриховки по типу линии; null — сплошная.</summary>
        private static SKPathEffect? DashEffect(string linetype) => linetype switch
        {
            "Dashed" => SKPathEffect.CreateDash(new float[] { 4f, 2f }, 0),
            "Dotted" => SKPathEffect.CreateDash(new float[] { 1f, 3f }, 0),
            "DashDot" => SKPathEffect.CreateDash(new float[] { 4f, 2f, 1f, 2f }, 0),
            _ => null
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
                case MTextEntity mtext:
                    DrawMText(mtext, canvas);
                    break;
                case DimDiameterEntity dimDiameter:
                    DrawDimDiameter(dimDiameter, canvas);
                    break;
                case DimAngularEntity dimAngular:
                    DrawDimAngular(dimAngular, canvas);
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

                case MTextEntity mtext:
                {
                    var b = mtext.GetBounds();
                    return point.X >= b.MinX - 5 && point.X <= b.MaxX + 5 &&
                           point.Y >= b.MinY - 5 && point.Y <= b.MaxY + 5;
                }

                case DimDiameterEntity dimDiameter:
                    return CadGeometry.DistancePointToSegment(ToCore(point), dimDiameter.Center, dimDiameter.Edge) < tolerance;

                case DimAngularEntity dimAngular:
                {
                    var core = ToCore(point);
                    return CadGeometry.DistancePointToSegment(core, dimAngular.Vertex, dimAngular.P1) < tolerance ||
                           CadGeometry.DistancePointToSegment(core, dimAngular.Vertex, dimAngular.P2) < tolerance;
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
                    // Резолв: попадание по сущностям блока, иначе — радиус вокруг вставки
                    if (BlockResolver != null)
                    {
                        var def = BlockResolver(blockRef.BlockName);
                        if (def != null && def.Entities.Count > 0)
                        {
                            var core = ToCore(point);
                            double s = blockRef.Scale;
                            double cos = Math.Cos(blockRef.RotationRad), sin = Math.Sin(blockRef.RotationRad);
                            // Обратное преобразование точки в систему блока
                            double dx = core.X - blockRef.InsertPoint.X;
                            double dy = core.Y - blockRef.InsertPoint.Y;
                            double lx = (dx * cos + dy * sin) / s + def.BasePoint.X;
                            double ly = (-dx * sin + dy * cos) / s + def.BasePoint.Y;
                            var local = new Point2D(lx, ly);
                            foreach (var be in def.Entities)
                                if (IsHit(be, ToSk(local), tolerance))
                                    return true;
                            return false;
                        }
                    }
                    var corePoint = ToCore(point);
                    return corePoint.DistanceTo(blockRef.InsertPoint) < 50 * blockRef.Scale + tolerance;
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
            // Глобальная ширина полилинии (PEDIT Width) — в тех же мировых единицах,
            // что и геометрия; 0 — обычная тонкая линия.
            float strokeW = poly.Width > 0 ? (float)poly.Width : (poly.IsSelected ? 3f : 2f);
            using var paint = StrokePaint(poly, strokeW);
            int segCount = poly.IsClosed ? poly.Points.Count : poly.Points.Count - 1;
            for (int i = 0; i < segCount; i++)
            {
                var a = poly.Points[i];
                var b = poly.Points[(i + 1) % poly.Points.Count];
                double bulge = poly.BulgeAt(i);
                if (Math.Abs(bulge) > 1e-12 &&
                    PolylineArc.TryFromSegment(a, b, bulge, out var arc))
                {
                    // Дуговой сегмент: та же система углов, что у ArcEntity.
                    var rect = new SKRect(
                        (float)(arc.Center.X - arc.Radius), (float)(arc.Center.Y - arc.Radius),
                        (float)(arc.Center.X + arc.Radius), (float)(arc.Center.Y + arc.Radius));
                    using var path = new SKPath();
                    path.AddArc(rect, (float)arc.StartAngleDeg, (float)arc.SweepAngleDeg);
                    canvas.DrawPath(path, paint);
                }
                else
                {
                    canvas.DrawLine(ToSk(a), ToSk(b), paint);
                }
            }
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

        private static void DrawMText(MTextEntity mtext, SKCanvas canvas)
        {
            using var paint = new SKPaint
            {
                Color = ToSkColor(mtext.Color),
                TextSize = (float)mtext.Height,
                IsAntialias = true,
                IsStroke = false
            };
            var lines = mtext.Lines;
            double lineH = mtext.Height * 1.2;
            for (int i = 0; i < lines.Count; i++)
                canvas.DrawText(lines[i], (float)mtext.Position.X, (float)(mtext.Position.Y + i * lineH), paint);
            if (mtext.IsSelected)
            {
                var b = mtext.GetBounds();
                using var sel = new SKPaint { Color = SKColors.Cyan, StrokeWidth = 1f, IsAntialias = true, IsStroke = true };
                canvas.DrawRect((float)(b.MinX - 2), (float)(b.MinY - 2), (float)(b.Width + 4), (float)(b.Height + 4), sel);
            }
        }

        private static void DrawDimDiameter(DimDiameterEntity dim, SKCanvas canvas)
        {
            using var paint = StrokePaint(dim, dim.IsSelected ? 2f : 1f);
            using var textPaint = new SKPaint
            {
                Color = ToSkColor(dim.Color),
                TextSize = 14f,
                IsAntialias = true
            };
            // Линия через центр в направлении выноски + выноска
            canvas.DrawLine(ToSk(dim.Center), ToSk(dim.Edge), paint);
            canvas.DrawLine(ToSk(dim.Edge), ToSk(dim.LabelPoint), paint);
            canvas.DrawText($"Ø{dim.Diameter:F1}", (float)dim.LabelPoint.X, (float)(dim.LabelPoint.Y - 4), textPaint);
        }

        private static void DrawDimAngular(DimAngularEntity dim, SKCanvas canvas)
        {
            using var paint = StrokePaint(dim, dim.IsSelected ? 2f : 1f);
            using var textPaint = new SKPaint
            {
                Color = ToSkColor(dim.Color),
                TextSize = 14f,
                IsAntialias = true
            };
            // Лучи
            canvas.DrawLine(ToSk(dim.Vertex), ToSk(dim.P1), paint);
            canvas.DrawLine(ToSk(dim.Vertex), ToSk(dim.P2), paint);
            // Дуга между лучами (радиус = 0.4 от меньшей длины луча)
            double r1 = dim.Vertex.DistanceTo(dim.P1);
            double r2 = dim.Vertex.DistanceTo(dim.P2);
            double r = Math.Min(r1, r2) * 0.4;
            if (r > 1e-6)
            {
                double a1 = Math.Atan2(dim.P1.Y - dim.Vertex.Y, dim.P1.X - dim.Vertex.X) * 180 / Math.PI;
                double sweep = dim.AngleDeg;
                using var arcPath = new SKPath();
                var rect = new SKRect((float)(dim.Vertex.X - r), (float)(dim.Vertex.Y - r),
                    (float)(dim.Vertex.X + r), (float)(dim.Vertex.Y + r));
                arcPath.AddArc(rect, (float)a1, (float)sweep);
                canvas.DrawPath(arcPath, paint);
            }
            canvas.DrawText($"{dim.AngleDeg:F1}°", (float)dim.LabelPoint.X, (float)(dim.LabelPoint.Y - 4), textPaint);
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
            // Резолв: если определение блока есть — рисуем его сущности
            // (сдвиг к точке вставки, поворот, масштаб); иначе — крест.
            if (BlockResolver != null)
            {
                var def = BlockResolver(blockRef.BlockName);
                if (def != null && def.Entities.Count > 0)
                {
                    var dx = blockRef.InsertPoint.X - def.BasePoint.X;
                    var dy = blockRef.InsertPoint.Y - def.BasePoint.Y;
                    double cos = Math.Cos(blockRef.RotationRad), sin = Math.Sin(blockRef.RotationRad);
                    double scale = blockRef.Scale;

                    Point2D Transform(Point2D p)
                    {
                        double x = (p.X - def.BasePoint.X) * scale;
                        double y = (p.Y - def.BasePoint.Y) * scale;
                        return new Point2D(
                            blockRef.InsertPoint.X + x * cos - y * sin,
                            blockRef.InsertPoint.Y + x * sin + y * cos);
                    }

                    foreach (var ent in def.Entities)
                    {
                        var copy = ent.Clone();
                        // Сдвиг и масштаб уже применены через Transform — применяем их
                        // к каждой вершине через MoveEntity/ScaleEntity.
                        switch (copy)
                        {
                            case LineEntity l:
                                l.Start = Transform(l.Start); l.End = Transform(l.End);
                                break;
                            case CircleEntity c:
                                c.Center = Transform(c.Center); c.Radius *= scale;
                                break;
                            case RectangleEntity r:
                            {
                                var p0 = Transform(new Point2D(r.X0, r.Y0));
                                var p1 = Transform(new Point2D(r.X1, r.Y1));
                                r.X0 = Math.Min(p0.X, p1.X); r.Y0 = Math.Min(p0.Y, p1.Y);
                                r.X1 = Math.Max(p0.X, p1.X); r.Y1 = Math.Max(p0.Y, p1.Y);
                                break;
                            }
                            case PolylineEntity pl:
                                for (int i = 0; i < pl.Points.Count; i++)
                                    pl.Points[i] = Transform(pl.Points[i]);
                                break;
                            case ArcEntity a:
                                a.Center = Transform(a.Center);
                                a.Radius *= scale;
                                a.StartAngle += blockRef.RotationRad * 180.0 / Math.PI;
                                break;
                            case TextEntity t:
                                t.Position = Transform(t.Position);
                                t.Height *= scale;
                                break;
                            case EllipseEntity e:
                                e.Center = Transform(e.Center);
                                e.MajorRadius *= scale;
                                e.MinorRadius *= scale;
                                e.RotationRad += blockRef.RotationRad;
                                break;
                            case SplineEntity sp:
                                for (int i = 0; i < sp.ControlPoints.Count; i++)
                                    sp.ControlPoints[i] = Transform(sp.ControlPoints[i]);
                                break;
                        }
                        Draw(copy, canvas);
                    }

                    // Атрибуты блока: текст в позициях из определений (ATTDEF),
                    // значения — из вставки (ATTREF) или defaults.
                    if (def.Attributes.Count > 0)
                    {
                        foreach (var attr in def.Attributes)
                        {
                            string value = blockRef.AttributeValues.TryGetValue(attr.Tag, out var v) ? v : attr.DefaultValue;
                            if (string.IsNullOrEmpty(value)) continue;
                            var pos = Transform(attr.Position);
                            using var attrPaint = new SKPaint
                            {
                                Color = ToSkColor(blockRef.Color),
                                TextSize = (float)(attr.Height * scale),
                                IsAntialias = true
                            };
                            canvas.DrawText(value, (float)pos.X, (float)pos.Y, attrPaint);
                        }
                    }
                    return;
                }
            }

            // Запасной вариант: крест в точке вставки
            using var paint = StrokePaint(blockRef, blockRef.IsSelected ? 2f : 1f);
            double crossR = 10 * blockRef.Scale;
            canvas.DrawLine(ToSk(new Point2D(blockRef.InsertPoint.X - crossR, blockRef.InsertPoint.Y)),
                ToSk(new Point2D(blockRef.InsertPoint.X + crossR, blockRef.InsertPoint.Y)), paint);
            canvas.DrawLine(ToSk(new Point2D(blockRef.InsertPoint.X, blockRef.InsertPoint.Y - crossR)),
                ToSk(new Point2D(blockRef.InsertPoint.X, blockRef.InsertPoint.Y + crossR)), paint);
        }

        /// <summary>Резолвер имён блоков → определение (устанавливается окном).</summary>
        public static Func<string, CadBlockDefinition?>? BlockResolver { get; set; }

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