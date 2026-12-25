using KengaCAD.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using netDxf;
using netDxf.Entities;
using DxfLine = netDxf.Entities.Line;

namespace KengaCAD
{
    /// <summary>
    /// Импорт/экспорт DXF. Round-trip обязан сохранять геометрию, слои и цвета:
    /// чертёж открывается из AutoCAD и сохраняется обратно без потерь.
    /// </summary>
    public static class NetDxfIO
    {
        /// <summary>
        /// Импорт DXF в готовый документ: сущности и таблица слоёв
        /// (имя, цвет, видимость, заморозка, блокировка, тип линии, толщина).
        /// </summary>
        public static CadDocument ImportDocument(string filePath)
        {
            var doc = new CadDocument();
            var dxf = DxfDocument.Load(filePath);
            if (dxf == null) return doc;

            foreach (var layer in dxf.Layers)
            {
                if (layer == null) continue;
                doc.Layers.Add(layer.Name);
                var target = doc.Layers.Get(layer.Name);
                if (target == null) continue;
                target.Color = ToCadColor(layer.Color);
                target.Visible = layer.IsVisible;
                target.Frozen = layer.IsFrozen;
                target.Locked = layer.IsLocked;
                if (!string.IsNullOrWhiteSpace(layer.Linetype?.Name))
                    target.Linetype = layer.Linetype.Name;
                target.Lineweight = (double)layer.Lineweight / 100.0;
            }

            // Блоки DXF → определения блоков документа (имя + сущности + атрибуты)
            foreach (var blk in dxf.Blocks)
            {
                if (blk == null || string.IsNullOrWhiteSpace(blk.Name)) continue;
                // Служебные блоки DXF (*Model_Space, *Paper_Space...) — не пользовательские.
                if (blk.Name.StartsWith("*")) continue;
                var def = new CadBlockDefinition { Name = blk.Name };
                foreach (var be in blk.Entities)
                {
                    var ent = ImportEntity(be);
                    if (ent != null) def.Entities.Add(ent);
                }
                // Атрибуты блока (ATTDEF) — словарь Tag → AttributeDefinition
                foreach (var kv in blk.AttributeDefinitions)
                {
                    var ad = kv.Value;
                    def.Attributes.Add(new BlockAttributeDefinition
                    {
                        Tag = ad.Tag,
                        DefaultValue = ad.Value ?? "",
                        Position = new Point2D(ad.Position.X, ad.Position.Y),
                        Height = ad.Height
                    });
                }
                doc.Blocks.Add(def);
            }

            doc.Entities.AddRange(Import(dxf));
            return doc;
        }

        public static List<CadEntity> Import(string filePath)
        {
            var doc = DxfDocument.Load(filePath);
            return doc == null ? new List<CadEntity>() : Import(doc);
        }

        private static List<CadEntity> Import(DxfDocument doc)
        {
            var result = new List<CadEntity>();

            foreach (var line in doc.Entities.Lines)
                result.Add(new LineEntity(
                    new Point2D(line.StartPoint.X, line.StartPoint.Y),
                    new Point2D(line.EndPoint.X, line.EndPoint.Y),
                    ToCadColor(line.Color), line.Layer.Name));
            foreach (var circle in doc.Entities.Circles)
                result.Add(new CircleEntity(
                    new Point2D(circle.Center.X, circle.Center.Y),
                    circle.Radius, ToCadColor(circle.Color), circle.Layer.Name));
            foreach (var arc in doc.Entities.Arcs)
            {
                double start = arc.StartAngle;
                double end = arc.EndAngle;
                double sweep = end - start;
                if (sweep < 0) sweep += 360;
                result.Add(new ArcEntity(
                    new Point2D(arc.Center.X, arc.Center.Y),
                    arc.Radius, start, sweep, ToCadColor(arc.Color), arc.Layer.Name));
            }
            foreach (var pl in doc.Entities.Polylines2D)
            {
                var pts = pl.Vertexes.Select(v => new Point2D(v.Position.X, v.Position.Y)).ToList();
                if (pts.Count >= 2)
                {
                    double w = pl.Vertexes.Count > 0 ? pl.Vertexes[0].StartWidth : 0;
                    result.Add(new PolylineEntity(pts, ToCadColor(pl.Color), pl.Layer.Name, pl.IsClosed, w));
                }
            }
            foreach (var pl3 in doc.Entities.Polylines3D)
            {
                var pts = pl3.Vertexes.Select(v => new Point2D(v.X, v.Y)).ToList();
                if (pts.Count >= 2)
                    result.Add(new PolylineEntity(pts, ToCadColor(pl3.Color), pl3.Layer.Name, pl3.IsClosed));
            }
            foreach (var text in doc.Entities.Texts)
                result.Add(new TextEntity(
                    new Point2D(text.Position.X, text.Position.Y),
                    text.Value, ToCadColor(text.Color), text.Layer.Name, text.Height));

            // Многострочный текст: \P в DXF — перенос строки.
            foreach (var mt in doc.Entities.MTexts)
                result.Add(new MTextEntity(
                    new Point2D(mt.Position.X, mt.Position.Y),
                    (mt.Value ?? "").Replace("\\P", "\n"),
                    ToCadColor(mt.Color), mt.Layer.Name, mt.Height, mt.RectangleWidth));

            // Эллипсы: центр, полуоси (MajorAxis/MinorAxis — длина полуоси), поворот
            foreach (var el in doc.Entities.Ellipses)
            {
                double major = el.MajorAxis;
                double minor = el.MinorAxis;
                double rotation = el.Rotation * Math.PI / 180.0;
                result.Add(new EllipseEntity(
                    new Point2D(el.Center.X, el.Center.Y), major, minor, rotation,
                    ToCadColor(el.Color), el.Layer.Name));
            }

            // Сплайны: контрольные точки (если есть) иначе fit-точки
            foreach (var sp in doc.Entities.Splines)
            {
                var cps = sp.ControlPoints.ToList();
                var pts = cps.Count > 0
                    ? cps.Select(p => new Point2D(p.X, p.Y)).ToList()
                    : sp.FitPoints.Select(p => new Point2D(p.X, p.Y)).ToList();
                if (pts.Count >= 2)
                    result.Add(new SplineEntity(pts, ToCadColor(sp.Color), sp.Layer.Name));
            }

            // Вставки блоков: имя блока, точка вставки, масштаб, поворот, атрибуты
            foreach (var ins in doc.Entities.Inserts)
            {
                if (ins.Block == null) continue;
                var br = new BlockReferenceEntity(
                    ins.Block.Name,
                    new Point2D(ins.Position.X, ins.Position.Y),
                    ins.Rotation * Math.PI / 180.0,
                    ins.Scale.X,
                    ToCadColor(ins.Color), ins.Layer.Name);
                // Атрибуты вставки (ATTREF)
                foreach (var attr in ins.Attributes)
                {
                    if (!string.IsNullOrEmpty(attr.Tag))
                        br.AttributeValues[attr.Tag] = attr.Value ?? "";
                }
                result.Add(br);
            }

            // Размеры: раньше экспортировались вообще молча терялись.
            foreach (var dim in doc.Entities.Dimensions)
            {
                var color = ToCadColor(dim.Color);
                var layer = dim.Layer.Name;
                if (dim is AlignedDimension ad)
                {
                    var p1 = new Point2D(ad.FirstReferencePoint.X, ad.FirstReferencePoint.Y);
                    var p2 = new Point2D(ad.SecondReferencePoint.X, ad.SecondReferencePoint.Y);
                    result.Add(new DimLinearEntity(p1, p2, DimLinePoint(ad), color, layer));
                }
                else if (dim is RadialDimension rd)
                {
                    var center = new Point2D(rd.CenterPoint.X, rd.CenterPoint.Y);
                    var refPt = new Point2D(rd.ReferencePoint.X, rd.ReferencePoint.Y);
                    double radius = Math.Sqrt(
                        Math.Pow(refPt.X - center.X, 2) + Math.Pow(refPt.Y - center.Y, 2));
                    result.Add(new DimRadiusEntity(center, radius, refPt, color, layer));
                }
                else if (dim is DiametricDimension dd)
                {
                    var center = new Point2D(dd.CenterPoint.X, dd.CenterPoint.Y);
                    var refPt = new Point2D(dd.ReferencePoint.X, dd.ReferencePoint.Y);
                    double radius = Math.Sqrt(
                        Math.Pow(refPt.X - center.X, 2) + Math.Pow(refPt.Y - center.Y, 2));
                    result.Add(new DimDiameterEntity(center, radius, refPt, color, layer));
                }
                else if (dim is Angular3PointDimension a3)
                {
                    var vertex = new Point2D(a3.CenterPoint.X, a3.CenterPoint.Y);
                    var p1 = new Point2D(a3.StartPoint.X, a3.StartPoint.Y);
                    var p2 = new Point2D(a3.EndPoint.X, a3.EndPoint.Y);
                    var arc = a3.ArcDefinitionPoint;
                    var label = new Point2D(arc.X, arc.Y);
                    if (vertex.DistanceTo(label) < 1e-6)
                    {
                        // Вырожденная дуга — берём середину между лучами на половине радиуса.
                        var mid = new Point2D((p1.X + p2.X) * 0.5, (p1.Y + p2.Y) * 0.5);
                        double r = Math.Min(vertex.DistanceTo(p1), vertex.DistanceTo(p2)) * 0.4;
                        double dx = mid.X - vertex.X, dy = mid.Y - vertex.Y;
                        double len = Math.Sqrt(dx * dx + dy * dy);
                        label = len < 1e-9
                            ? new Point2D(vertex.X + r, vertex.Y)
                            : new Point2D(vertex.X + dx / len * r, vertex.Y + dy / len * r);
                    }
                    result.Add(new DimAngularEntity(vertex, p1, p2, label, color, layer));
                }
            }
            return result;
        }

        /// <summary>Одна сущность DXF → CadEntity (для содержимого блоков).</summary>
        private static CadEntity? ImportEntity(EntityObject be)
        {
            switch (be)
            {
                case Line line:
                    return new LineEntity(
                        new Point2D(line.StartPoint.X, line.StartPoint.Y),
                        new Point2D(line.EndPoint.X, line.EndPoint.Y),
                        ToCadColor(line.Color), line.Layer.Name);
                case Circle circle:
                    return new CircleEntity(
                        new Point2D(circle.Center.X, circle.Center.Y),
                        circle.Radius, ToCadColor(circle.Color), circle.Layer.Name);
                case Arc arc:
                {
                    double start = arc.StartAngle;
                    double end = arc.EndAngle;
                    double sweep = end - start;
                    if (sweep < 0) sweep += 360;
                    return new ArcEntity(
                        new Point2D(arc.Center.X, arc.Center.Y),
                        arc.Radius, start, sweep, ToCadColor(arc.Color), arc.Layer.Name);
                }
                case Polyline2D pl:
                {
                    var pts = pl.Vertexes.Select(v => new Point2D(v.Position.X, v.Position.Y)).ToList();
                    if (pts.Count < 2) return null;
                    double w = pl.Vertexes.Count > 0 ? pl.Vertexes[0].StartWidth : 0;
                    return new PolylineEntity(pts, ToCadColor(pl.Color), pl.Layer.Name, pl.IsClosed, w);
                }
                case Ellipse el:
                    return new EllipseEntity(
                        new Point2D(el.Center.X, el.Center.Y),
                        el.MajorAxis, el.MinorAxis,
                        el.Rotation * Math.PI / 180.0,
                        ToCadColor(el.Color), el.Layer.Name);
                case netDxf.Entities.Spline sp:
                {
                    var cps = sp.ControlPoints.ToList();
                    var pts = cps.Count > 0
                        ? cps.Select(p => new Point2D(p.X, p.Y)).ToList()
                        : sp.FitPoints.Select(p => new Point2D(p.X, p.Y)).ToList();
                    if (pts.Count < 2) return null;
                    return new SplineEntity(pts, ToCadColor(sp.Color), sp.Layer.Name);
                }
                case Text text:
                    return new TextEntity(
                        new Point2D(text.Position.X, text.Position.Y),
                        text.Value, ToCadColor(text.Color), text.Layer.Name, text.Height);
                case MText mt:
                    return new MTextEntity(
                        new Point2D(mt.Position.X, mt.Position.Y),
                        (mt.Value ?? "").Replace("\\P", "\n"),
                        ToCadColor(mt.Color), mt.Layer.Name, mt.Height, mt.RectangleWidth);
                default:
                    return null;
            }
        }

        /// <summary>
        /// Позиция линии линейного размера: середина базовой линии + нормаль на offset.
        /// </summary>
        private static Point2D DimLinePoint(AlignedDimension ad)
        {
            var p1 = ad.FirstReferencePoint;
            var p2 = ad.SecondReferencePoint;
            var mid = new Point2D((p1.X + p2.X) * 0.5, (p1.Y + p2.Y) * 0.5);
            double dx = p2.X - p1.X, dy = p2.Y - p1.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-9) return mid;
            // Левая нормаль к базовой линии; знак offset задаёт сторону.
            double nx = -dy / len, ny = dx / len;
            double off = ad.Offset;
            return new Point2D(mid.X + nx * off, mid.Y + ny * off);
        }

        public static void Export(string filePath, IEnumerable<CadEntity> entities, LayerManager? layers = null,
            IEnumerable<CadBlockDefinition>? blocks = null)
        {
            var doc = new DxfDocument();

            // Слои документа — в таблицу слоёв DXF: имя, цвет, видимость,
            // заморозка, блокировка, тип линии, толщина. Слой «0» есть всегда.
            if (layers != null)
            {
                foreach (var layer in layers)
                {
                    var dxfLayer = doc.Layers.TryGetValue(layer.Name, out var existing)
                        ? existing
                        : CreateLayer(doc, layer);
                    dxfLayer.Color = ToAci(layer.Color);
                    dxfLayer.IsVisible = layer.Visible;
                    dxfLayer.IsFrozen = layer.Frozen;
                    dxfLayer.IsLocked = layer.Locked;
                    dxfLayer.Linetype = EnsureLinetype(doc, layer.Linetype);
                    dxfLayer.Lineweight = NearestLineweight(layer.Lineweight);
                }
            }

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
                        doc.Entities.Add(new Circle(V2(c.Center.X, c.Center.Y), (float)c.Radius)
                        { Color = color, Layer = LayerOf(doc, ent.Layer) });
                        break;
                    case ArcEntity a:
                        // DXF-дуга всегда идёт против часовой от StartAngle к EndAngle,
                        // поэтому приводим (start, sweep) к CCW-интервалу — иначе
                        // дуга по часовой записывалась бы как дополняющая её.
                        double s = a.StartAngle, e = a.StartAngle + a.SweepAngle;
                        double lo = Math.Min(s, e), hi = Math.Max(s, e);
                        doc.Entities.Add(new Arc(V2(a.Center.X, a.Center.Y), (float)a.Radius, (float)lo, (float)hi)
                        { Color = color, Layer = LayerOf(doc, ent.Layer) });
                        break;
                    case PolylineEntity pl when pl.Points.Count >= 2:
                        AddPolyline(doc, ent, pl.Points, pl.IsClosed, pl.Width);
                        break;
                    case RectangleEntity r:
                        // Прямоугольник — замкнутая полилиния (как RECTANG в AutoCAD),
                        // иначе при чтении обратно он распадался на 4 отдельных отрезка.
                        AddPolyline(doc, ent, new List<Point2D>
                        {
                            new(r.X0, r.Y0), new(r.X1, r.Y0), new(r.X1, r.Y1), new(r.X0, r.Y1)
                        }, true);
                        break;
                    case TextEntity t:
                        doc.Entities.Add(new Text(t.Text, V2(t.Position.X, t.Position.Y), (float)t.Height)
                        { Color = color, Layer = LayerOf(doc, ent.Layer) });
                        break;
                    case MTextEntity mt:
                    {
                        // DXF: перенос строки — \P; ширина блока — RectangleWidth.
                        var dxfMText = new MText(mt.Text.Replace("\n", "\\P"),
                            V2(mt.Position.X, mt.Position.Y), (float)mt.Height)
                        { Color = color, Layer = LayerOf(doc, ent.Layer) };
                        if (mt.Width > 0) dxfMText.RectangleWidth = (float)mt.Width;
                        doc.Entities.Add(dxfMText);
                        break;
                    }
                    case DimLinearEntity d:
                        AddAlignedDimension(doc, ent, d);
                        break;
                    case DimRadiusEntity dr:
                        AddRadialDimension(doc, ent, dr);
                        break;
                    case DimDiameterEntity dd:
                        AddDiametricDimension(doc, ent, dd);
                        break;
                    case DimAngularEntity da:
                        AddAngularDimension(doc, ent, da);
                        break;
                    case EllipseEntity el:
                        // DXF: эллипс — центр, большая полуось, малая полуось
                        var dxfEllipse = new Ellipse(V2(el.Center.X, el.Center.Y), (float)el.MajorRadius, (float)el.MinorRadius);
                        dxfEllipse.Color = color;
                        dxfEllipse.Layer = LayerOf(doc, ent.Layer);
                        doc.Entities.Add(dxfEllipse);
                        break;
                    case SplineEntity sp:
                        // DXF: сплайн — контрольные точки (кубическая кривая Безье)
                        if (sp.ControlPoints.Count >= 2)
                        {
                            var spline = new netDxf.Entities.Spline(
                                sp.ControlPoints.Select(p => new netDxf.Vector3((float)p.X, (float)p.Y, 0)).ToList());
                            spline.Color = color;
                            spline.Layer = LayerOf(doc, ent.Layer);
                            doc.Entities.Add(spline);
                        }
                        break;
                    case HatchEntity h:
                        // DXF: штриховка — граница + линии штриховки (упрощённо)
                        AddPolyline(doc, ent, h.Boundary.Points, h.Boundary.IsClosed);
                        foreach (var (start, end) in h.GetHatchLines())
                            doc.Entities.Add(new DxfLine(
                                V2(start.X, start.Y), V2(end.X, end.Y))
                            { Color = color, Layer = LayerOf(doc, ent.Layer) });
                        break;
                    case BlockReferenceEntity br:
                    {
                        // Вставка блока: создаём/переиспользуем Block + Insert с атрибутами.
                        netDxf.Blocks.Block? blk = null;
                        if (blocks != null)
                        {
                            var def = blocks.FirstOrDefault(b => b.Name == br.BlockName);
                            if (def != null)
                            {
                                // Переиспользуем блок, если он уже добавлен (несколько вставок одного блока).
                                blk = doc.Blocks.FirstOrDefault(b => b.Name == br.BlockName);
                                if (blk == null)
                                {
                                    blk = new netDxf.Blocks.Block(br.BlockName);
                                    foreach (var be in def.Entities)
                                    {
                                        var dxEnt = ExportEntity(be, color);
                                        if (dxEnt != null) blk.Entities.Add(dxEnt);
                                    }
                                    // Атрибуты блока (ATTDEF)
                                    foreach (var attr in def.Attributes)
                                    {
                                        var ad = new netDxf.Entities.AttributeDefinition(attr.Tag)
                                        {
                                            Value = attr.DefaultValue,
                                            Position = new netDxf.Vector3((float)attr.Position.X, (float)attr.Position.Y, 0),
                                            Height = (float)attr.Height
                                        };
                                        blk.AttributeDefinitions.Add(ad);
                                    }
                                    doc.Blocks.Add(blk);
                                }
                            }
                        }

                        // Insert с атрибутами вставки (ATTREF)
                        if (blk != null)
                        {
                            var insert = new Insert(blk, V2(br.InsertPoint.X, br.InsertPoint.Y))
                            {
                                Color = color,
                                Layer = LayerOf(doc, br.Layer),
                                Scale = new netDxf.Vector3((float)br.Scale, (float)br.Scale, 1),
                                Rotation = br.RotationRad * 180.0 / Math.PI
                            };
                            // Атрибуты: netDxf сам создаёт Attribute из определений блока.
                            // Значение для конкретной вставки задаём через AttributeWithTag.
                            if (blocks != null)
                            {
                                var bdef = blocks.FirstOrDefault(b => b.Name == br.BlockName);
                                if (bdef != null)
                                {
                                    foreach (var attrDef in bdef.Attributes)
                                    {
                                        string value = br.AttributeValues.TryGetValue(attrDef.Tag, out var v) ? v : attrDef.DefaultValue;
                                        var att = insert.Attributes.AttributeWithTag(attrDef.Tag);
                                        if (att != null) att.Value = value;
                                    }
                                }
                            }
                            doc.Entities.Add(insert);
                        }
                        break;
                    }
                }
            }
            doc.Save(filePath);
        }

        /// <summary>Одна сущность документа → DXF-сущность (для содержимого блока).</summary>
        private static EntityObject? ExportEntity(CadEntity ent, AciColor color)
        {
            switch (ent)
            {
                case LineEntity l:
                    return new DxfLine(V2(l.Start.X, l.Start.Y), V2(l.End.X, l.End.Y)) { Color = color };
                case CircleEntity c:
                    return new Circle(V2(c.Center.X, c.Center.Y), (float)c.Radius) { Color = color };
                case ArcEntity a:
                {
                    double s = a.StartAngle, e = a.StartAngle + a.SweepAngle;
                    double lo = Math.Min(s, e), hi = Math.Max(s, e);
                    return new Arc(V2(a.Center.X, a.Center.Y), (float)a.Radius, (float)lo, (float)hi) { Color = color };
                }
                case PolylineEntity pl when pl.Points.Count >= 2:
                    return new Polyline2D(pl.Points.Select(p => new Polyline2DVertex((float)p.X, (float)p.Y)).ToList(), pl.IsClosed) { Color = color };
                case EllipseEntity el:
                    return new Ellipse(V2(el.Center.X, el.Center.Y), (float)el.MajorRadius, (float)el.MinorRadius) { Color = color };
                case SplineEntity sp when sp.ControlPoints.Count >= 2:
                    return new netDxf.Entities.Spline(
                        sp.ControlPoints.Select(p => new netDxf.Vector3((float)p.X, (float)p.Y, 0)).ToList()) { Color = color };
                case TextEntity t:
                    return new Text(t.Text, V2(t.Position.X, t.Position.Y), (float)t.Height) { Color = color };
                default:
                    return null;
            }
        }

        private static void AddPolyline(DxfDocument doc, CadEntity ent, List<Point2D> points, bool closed, double width = 0)
        {
            var vertes = points.Select(p => new Polyline2DVertex((float)p.X, (float)p.Y)).ToList();
            if (width > 0)
                foreach (var v in vertes) { v.StartWidth = (float)width; v.EndWidth = (float)width; }
            var poly = new Polyline2D(vertes, closed);
            poly.Color = ToAci(ent.Color);
            poly.Layer = LayerOf(doc, ent.Layer);
            doc.Entities.Add(poly);
        }

        /// <summary>Создать слой в таблице DXF (имя уже нормализовано LayerManager).</summary>
        private static netDxf.Tables.Layer CreateLayer(DxfDocument doc, CadLayer layer)
        {
            var dxfLayer = new netDxf.Tables.Layer(layer.Name);
            doc.Layers.Add(dxfLayer);
            return dxfLayer;
        }

        /// <summary>Тип линии: «Continuous» есть всегда; прочие имена добавляются в таблицу.</summary>
        private static netDxf.Tables.Linetype EnsureLinetype(DxfDocument doc, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) name = "Continuous";
            if (doc.Linetypes.TryGetValue(name, out var existing)) return existing;
            var created = new netDxf.Tables.Linetype(name);
            doc.Linetypes.Add(created);
            return created;
        }

        /// <summary>Толщина (мм) → ближайшее стандартное значение DXF (сотые мм).</summary>
        private static netDxf.Lineweight NearestLineweight(double millimeters)
        {
            var allowed = new[] { 0.0, 0.05, 0.09, 0.13, 0.15, 0.18, 0.20, 0.25, 0.30, 0.35,
                                  0.40, 0.50, 0.53, 0.60, 0.70, 0.80, 0.90, 1.00, 1.06, 1.20,
                                  1.40, 1.58, 2.00, 2.11 };
            double best = allowed[0];
            foreach (var value in allowed)
                if (Math.Abs(value - millimeters) < Math.Abs(best - millimeters))
                    best = value;
            return (netDxf.Lineweight)Math.Round(best * 100);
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

        private static void AddDiametricDimension(DxfDocument doc, CadEntity ent, DimDiameterEntity dd)
        {
            // ReferencePoint — точка на окружности в направлении выноски.
            var dim = new DiametricDimension(
                V2(dd.Center.X, dd.Center.Y),
                V2(dd.Edge.X, dd.Edge.Y));
            dim.Color = ToAci(ent.Color);
            dim.Layer = LayerOf(doc, ent.Layer);
            doc.Entities.Add(dim);
        }

        private static void AddAngularDimension(DxfDocument doc, CadEntity ent, DimAngularEntity da)
        {
            // Offset — расстояние от вершины до дуги размера (положительное = дуга между лучами).
            double offset = da.Vertex.DistanceTo(da.LabelPoint);
            if (offset < 1e-6) offset = 10;
            var dim = new Angular3PointDimension(
                V2(da.Vertex.X, da.Vertex.Y),
                V2(da.P1.X, da.P1.Y),
                V2(da.P2.X, da.P2.Y),
                offset);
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

        /// <summary>TrueColor: цвет документа → AciColor без потери RGB.</summary>
        private static AciColor ToAci(CadColor c) => new(c.R, c.G, c.B);

        private static CadColor ToCadColor(netDxf.AciColor color)
        {
            var c = color.ToColor();
            return CadColor.FromRgb(c.R, c.G, c.B);
        }
    }
}