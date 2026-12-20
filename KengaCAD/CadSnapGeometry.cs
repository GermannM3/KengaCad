using System;
using System.Collections.Generic;
using KengaCAD.Core;
using SkiaSharp;

namespace KengaCAD
{
    /// <summary>
    /// Адаптер: превращает CadEntity (WPF/Skia) в геометрию для OSNAP из ядра.
    /// Живёт в UI-проекте, потому что оперирует сущностями чертежа, а не абстрактной математикой.
    /// </summary>
    public sealed class CadSnapGeometry : ISnapGeometry
    {
        private readonly List<Segment2D> _segments = new();
        private readonly List<Arc2D> _arcs = new();
        private readonly List<Circle2D> _circles = new();

        public bool IsVisible { get; set; } = true;

        public IReadOnlyList<Segment2D> Segments => _segments;
        public IReadOnlyList<Arc2D> Arcs => _arcs;
        public IReadOnlyList<Circle2D> Circles => _circles;

        /// <summary>Центр (для окружности/дуги). Для остальных — null.</summary>
        public Point2D? Center => _circles.Count > 0 ? _circles[0].Center
                                : _arcs.Count > 0 ? _arcs[0].Center
                                : null;

        private static Point2D ToCore(SKPoint p) => new(p.X, p.Y);

        public static CadSnapGeometry FromEntity(CadEntity entity)
        {
            var result = new CadSnapGeometry();
            switch (entity)
            {
                case LineEntity line:
                    result._segments.Add(new Segment2D(ToCore(line.Start), ToCore(line.End)));
                    break;

                case CircleEntity circle:
                    result._circles.Add(new Circle2D(ToCore(circle.Center), circle.Radius));
                    break;

                case RectangleEntity rect:
                    var tl = new Point2D(rect.X0, rect.Y0);
                    var tr = new Point2D(rect.X1, rect.Y0);
                    var br = new Point2D(rect.X1, rect.Y1);
                    var bl = new Point2D(rect.X0, rect.Y1);
                    result._segments.Add(new Segment2D(tl, tr));
                    result._segments.Add(new Segment2D(tr, br));
                    result._segments.Add(new Segment2D(br, bl));
                    result._segments.Add(new Segment2D(bl, tl));
                    break;

                case PolylineEntity poly:
                    for (int i = 0; i + 1 < poly.Points.Count; i++)
                        result._segments.Add(new Segment2D(ToCore(poly.Points[i]), ToCore(poly.Points[i + 1])));
                    if (poly.IsClosed && poly.Points.Count > 2)
                        result._segments.Add(new Segment2D(ToCore(poly.Points[poly.Points.Count - 1]),
                                                           ToCore(poly.Points[0])));
                    break;

                case ArcEntity arc:
                    // в Skia дуга задаётся центром, радиусом, начальным углом и развёрткой (CCW)
                    result._arcs.Add(new Arc2D(ToCore(arc.Center), arc.Radius,
                                               arc.StartAngle, arc.SweepAngle));
                    break;
            }
            return result;
        }

        /// <summary>Собрать геометрию для списка сущностей (видимые, не тексты).</summary>
        public static List<ISnapGeometry> FromEntities(IEnumerable<CadEntity> entities)
        {
            var result = new List<ISnapGeometry>();
            foreach (var e in entities)
            {
                if (e is TextEntity) continue; // текст не участвует в привязках
                result.Add(FromEntity(e));
            }
            return result;
        }
    }
}
