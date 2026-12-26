using System;
using System.Collections.Generic;
using KengaCAD.Core;

namespace KengaCAD
{
    /// <summary>
    /// Адаптер: превращает сущности чертежа в геометрию для OSNAP из ядра.
    /// Сущности живут в ядре, поэтому адаптеру остаётся только разложить их
    /// на сегменты/дуги/окружности, которые понимает привязка.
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

        public static CadSnapGeometry FromEntity(CadEntity entity)
        {
            var result = new CadSnapGeometry();
            switch (entity)
            {
                case LineEntity line:
                    result._segments.Add(new Segment2D(line.Start, line.End));
                    break;

                case CircleEntity circle:
                    result._circles.Add(new Circle2D(circle.Center, circle.Radius));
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
                {
                    int segCount = poly.IsClosed ? poly.Points.Count : poly.Points.Count - 1;
                    for (int i = 0; i < segCount; i++)
                    {
                        var a = poly.Points[i];
                        var b = poly.Points[(i + 1) % poly.Points.Count];
                        double bulge = poly.BulgeAt(i);
                        if (Math.Abs(bulge) > 1e-12 &&
                            PolylineArc.TryFromSegment(a, b, bulge, out var arc))
                        {
                            // Дуговой сегмент — привязка видит его как дугу.
                            result._arcs.Add(new Arc2D(arc.Center, arc.Radius,
                                arc.StartAngleDeg, arc.SweepAngleDeg));
                        }
                        else
                        {
                            result._segments.Add(new Segment2D(a, b));
                        }
                    }
                    break;
                }

                case ArcEntity arc:
                    // дуга задаётся центром, радиусом, начальным углом и развёрткой (CCW)
                    result._arcs.Add(new Arc2D(arc.Center, arc.Radius,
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