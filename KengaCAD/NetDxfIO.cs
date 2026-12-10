using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using netDxf;
using netDxf.Entities;
using SkiaSharp;
using DxfLine = netDxf.Entities.Line;
using WpfColor = System.Windows.Media.Color;

namespace KengaCAD
{
    /// <summary>
    /// Импорт/экспорт DXF. Round-trip обязан сохранять геометрию, слои и цвета:
    /// чертёж открывается из AutoCAD и сохраняется обратно без потерь.
    /// </summary>
    public static class NetDxfIO
    {
        public static List<CadEntity> Import(string filePath)
        {
            var doc = DxfDocument.Load(filePath);
            var result = new List<CadEntity>();
            if (doc == null) return result;

            foreach (var line in doc.Entities.Lines)
                result.Add(new LineEntity(
                    new SKPoint((float)line.StartPoint.X, (float)line.StartPoint.Y),
                    new SKPoint((float)line.EndPoint.X, (float)line.EndPoint.Y),
                    ToWpfColor(line.Color), line.Layer.Name));
            foreach (var circle in doc.Entities.Circles)
                result.Add(new CircleEntity(
                    new SKPoint((float)circle.Center.X, (float)circle.Center.Y),
                    (float)circle.Radius, ToWpfColor(circle.Color), circle.Layer.Name));
            foreach (var arc in doc.Entities.Arcs)
            {
                float start = (float)arc.StartAngle;
                float end = (float)arc.EndAngle;
                float sweep = end - start;
                if (sweep < 0) sweep += 360;
                result.Add(new ArcEntity(
                    new SKPoint((float)arc.Center.X, (float)arc.Center.Y),
                    (float)arc.Radius, start, sweep, ToWpfColor(arc.Color), arc.Layer.Name));
            }
            foreach (var pl in doc.Entities.Polylines2D)
            {
                var pts = pl.Vertexes.Select(v => new SKPoint((float)v.Position.X, (float)v.Position.Y)).ToList();
                if (pts.Count >= 2)
                    result.Add(new PolylineEntity(pts, ToWpfColor(pl.Color), pl.Layer.Name, pl.IsClosed));
            }
            foreach (var pl3 in doc.Entities.Polylines3D)
            {
                var pts = pl3.Vertexes.Select(v => new SKPoint((float)v.X, (float)v.Y)).ToList();
                if (pts.Count >= 2)
                    result.Add(new PolylineEntity(pts, ToWpfColor(pl3.Color), pl3.Layer.Name, pl3.IsClosed));
            }
            foreach (var text in doc.Entities.Texts)
                result.Add(new TextEntity(
                    new SKPoint((float)text.Position.X, (float)text.Position.Y),
                    text.Value, ToWpfColor(text.Color), text.Layer.Name, (float)text.Height));

            // Размеры: раньше экспортировались вообще молча терялись.
            foreach (var dim in doc.Entities.Dimensions)
            {
                var color = ToWpfColor(dim.Color);
                var layer = dim.Layer.Name;
                if (dim is AlignedDimension ad)
                {
                    var p1 = new SKPoint((float)ad.FirstReferencePoint.X, (float)ad.FirstReferencePoint.Y);
                    var p2 = new SKPoint((float)ad.SecondReferencePoint.X, (float)ad.SecondReferencePoint.Y);
                    result.Add(new DimLinearEntity(p1, p2, DimLinePoint(ad), color, layer));
                }
                else if (dim is RadialDimension rd)
                {
                    var center = new SKPoint((float)rd.CenterPoint.X, (float)rd.CenterPoint.Y);
                    var refPt = new SKPoint((float)rd.ReferencePoint.X, (float)rd.ReferencePoint.Y);
                    float radius = (float)Math.Sqrt(
                        Math.Pow(refPt.X - center.X, 2) + Math.Pow(refPt.Y - center.Y, 2));
                    result.Add(new DimRadiusEntity(center, radius, refPt, color, layer));
                }
            }
            return result;
        }

        /// <summary>
        /// Позиция линии линейного размера: середина базовой линии + нормаль на offset.
        /// </summary>
        private static SKPoint DimLinePoint(AlignedDimension ad)
        {
            var p1 = ad.FirstReferencePoint;
            var p2 = ad.SecondReferencePoint;
            var mid = new SKPoint((float)((p1.X + p2.X) * 0.5), (float)((p1.Y + p2.Y) * 0.5));
            double dx = p2.X - p1.X, dy = p2.Y - p1.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-9) return mid;
            // Левая нормаль к базовой линии; знак offset задаёт сторону.
            double nx = -dy / len, ny = dx / len;
            double off = ad.Offset;
            return new SKPoint((float)(mid.X + nx * off), (float)(mid.Y + ny * off));
        }

        public static void Export(string filePath, IEnumerable<CadEntity> entities)
        {
            var doc = new DxfDocument();
            foreach (var ent in entities ?? Enumerable.Empty<CadEntity>())
            {
                var color = ToAci(ent.Color);
                switch (ent)
                {
                    case LineEntity l:
                        doc.Entities.Add(new DxfLine(
                            V2(l.Start.X, l.Start.Y), V2(l.End.X, l.End.Y))
                        { Color = color, Layer = LayerOf(doc, ent.Layer) });
                        break;
                    case CircleEntity c:
                        doc.Entities.Add(new Circle(V2(c.Center.X, c.Center.Y), c.Radius)
                        { Color = color, Layer = LayerOf(doc, ent.Layer) });
                        break;
                    case ArcEntity a:
                        // DXF-дуга всегда идёт против часовой от StartAngle к EndAngle,
                        // поэтому приводим (start, sweep) к CCW-интервалу — иначе
                        // дуга по часовой записывалась бы как дополняющая её.
                        float s = a.StartAngle, e = a.StartAngle + a.SweepAngle;
                        float lo = Math.Min(s, e), hi = Math.Max(s, e);
                        doc.Entities.Add(new Arc(V2(a.Center.X, a.Center.Y), a.Radius, lo, hi)
                        { Color = color, Layer = LayerOf(doc, ent.Layer) });
                        break;
                    case PolylineEntity pl when pl.Points.Count >= 2:
                        AddPolyline(doc, ent, pl.Points, pl.IsClosed);
                        break;
                    case RectangleEntity r:
                        // Прямоугольник — замкнутая полилиния (как RECTANG в AutoCAD),
                        // иначе при чтении обратно он распадался на 4 отдельных отрезка.
                        AddPolyline(doc, ent, new List<SKPoint>
                        {
                            new(r.X0, r.Y0), new(r.X1, r.Y0), new(r.X1, r.Y1), new(r.X0, r.Y1)
                        }, true);
                        break;
                    case TextEntity t:
                        doc.Entities.Add(new Text(t.Text, V2(t.Position.X, t.Position.Y), t.Height)
                        { Color = color, Layer = LayerOf(doc, ent.Layer) });
                        break;
                    case DimLinearEntity d:
                        AddAlignedDimension(doc, ent, d);
                        break;
                    case DimRadiusEntity dr:
                        AddRadialDimension(doc, ent, dr);
                        break;
                }
            }
            doc.Save(filePath);
        }

        private static void AddPolyline(DxfDocument doc, CadEntity ent, List<SKPoint> points, bool closed)
        {
            var poly = new Polyline2D(points.Select(p => new Polyline2DVertex(p.X, p.Y)).ToList(), closed);
            poly.Color = ToAci(ent.Color);
            poly.Layer = LayerOf(doc, ent.Layer);
            doc.Entities.Add(poly);
        }

        private static void AddAlignedDimension(DxfDocument doc, CadEntity ent, DimLinearEntity d)
        {
            var p1 = V2(d.P1.X, d.P1.Y);
            var p2 = V2(d.P2.X, d.P2.Y);
            double dx = p2.X - p1.X, dy = p2.Y - p1.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            double midX = (p1.X + p2.X) * 0.5, midY = (p1.Y + p2.Y) * 0.5;
            double offset = 0;
            if (len > 1e-9)
            {
                // Знаковое расстояние от середины базовой линии до точки выноски.
                double nx = -dy / len, ny = dx / len;
                offset = (d.DimLinePoint.X - midX) * nx + (d.DimLinePoint.Y - midY) * ny;
            }
            var dim = new AlignedDimension(p1, p2, offset);
            dim.Color = ToAci(ent.Color);
            dim.Layer = LayerOf(doc, ent.Layer);
            doc.Entities.Add(dim);
        }

        private static void AddRadialDimension(DxfDocument doc, CadEntity ent, DimRadiusEntity dr)
        {
            var center = V2(dr.Center.X, dr.Center.Y);
            // Опорная точка лежит на окружности — в направлении точки выноски.
            double dx = dr.LabelPoint.X - dr.Center.X, dy = dr.LabelPoint.Y - dr.Center.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            var reference = len > 1e-9
                ? V2(dr.Center.X + dx / len * dr.Radius, dr.Center.Y + dy / len * dr.Radius)
                : V2(dr.Center.X + dr.Radius, dr.Center.Y);
            var dim = new RadialDimension(center, reference);
            dim.Color = ToAci(ent.Color);
            dim.Layer = LayerOf(doc, ent.Layer);
            doc.Entities.Add(dim);
        }

        private static Vector2 V2(double x, double y) => new((float)x, (float)y);

        /// <summary>Слои не дублируются: если слой с таким именем уже есть — переиспользуем.</summary>
        private static netDxf.Tables.Layer LayerOf(DxfDocument doc, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) name = "0";
            if (doc.Layers.TryGetValue(name, out var existing)) return existing;
            var layer = new netDxf.Tables.Layer(name);
            doc.Layers.Add(layer);
            return layer;
        }

        /// <summary>TrueColor: WPF Color → AciColor без потери RGB.</summary>
        private static AciColor ToAci(Color c) => new(c.R, c.G, c.B);

        private static WpfColor ToWpfColor(netDxf.AciColor color)
        {
            var c = color.ToColor();
            return WpfColor.FromRgb(c.R, c.G, c.B);
        }
    }
}
