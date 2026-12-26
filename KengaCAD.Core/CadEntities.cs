using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD.Core;

/// <summary>
/// Стабильный идентификатор сущности документа. Нужен, чтобы команды отмены,
/// выбор и сериализация ссылались на сущность, а не на позицию в списке:
/// позиция меняется при вставке/удалении, идентификатор — нет.
/// </summary>
public readonly struct EntityId : IEquatable<EntityId>
{
    public long Value { get; }

    public EntityId(long value) => Value = value;

    /// <summary>Новый идентификатор. Счётчик + случайная составляющая: документы,
    /// собранные в разных сессиях, не должны случайно пересекаться.</summary>
    public static EntityId NewId()
    {
        long seq = System.Threading.Interlocked.Increment(ref _counter);
        long rnd = Guid.NewGuid().GetHashCode();
        return new EntityId(unchecked((seq << 32) ^ rnd));
    }

    private static long _counter;

    public bool Equals(EntityId other) => Value == other.Value;
    public override bool Equals(object? obj) => obj is EntityId id && Equals(id);
    public override int GetHashCode() => Value.GetHashCode();
    public static bool operator ==(EntityId a, EntityId b) => a.Value == b.Value;
    public static bool operator !=(EntityId a, EntityId b) => a.Value != b.Value;
    public override string ToString() => Value.ToString("X");
}

/// <summary>
/// Цвет сущности как ARGB (int). В ядре нет WPF, поэтому цвет хранится числом,
/// а UI приводит его к своей кисти.
/// </summary>
public readonly struct CadColor : IEquatable<CadColor>
{
    public int Argb { get; }

    public CadColor(int argb) => Argb = argb;

    public static CadColor FromArgb(int a, int r, int g, int b) =>
        new((a << 24) | (r << 16) | (g << 8) | b);

    public static CadColor FromRgb(int r, int g, int b) => FromArgb(255, r, g, b);

    public byte A => (byte)(Argb >> 24);
    public byte R => (byte)(Argb >> 16);
    public byte G => (byte)(Argb >> 8);
    public byte B => (byte)Argb;

    public bool Equals(CadColor other) => Argb == other.Argb;
    public override bool Equals(object? obj) => obj is CadColor c && Equals(c);
    public override int GetHashCode() => Argb;
    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>
    /// Разбор цвета из файла/настройки: «#RRGGBB», «#AARRGGBB» или имя.
    /// Имена — те, что предлагает палитра UI; неизвестное имя даёт белый, а не бросает,
    /// потому что битый цвет не должен ронять загрузку документа.
    /// </summary>
    public static CadColor Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return FromRgb(230, 230, 230);
        string s = text.Trim();
        if (s[0] == '#')
        {
            string hex = s[1..];
            if (hex.Length == 6 && long.TryParse(hex, System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture, out var rgb6))
                return FromRgb((int)(rgb6 >> 16), (int)((rgb6 >> 8) & 0xFF), (int)(rgb6 & 0xFF));
            if (hex.Length == 8 && long.TryParse(hex, System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture, out var argb8))
                return new CadColor(unchecked((int)argb8));
        }
        return Named.TryGetValue(s.ToLowerInvariant(), out var named) ? named : FromRgb(230, 230, 230);
    }

    /// <summary>Имя цвета для файла: палитра UI знает эти восемь.</summary>
    public string NameOrHex()
    {
        foreach (var (name, value) in Named)
            if (value.Argb == Argb) return name;
        return ToString();
    }

    private static readonly Dictionary<string, CadColor> Named = new()
    {
        ["white"] = FromRgb(255, 255, 255),
        ["black"] = FromRgb(0, 0, 0),
        ["red"] = FromRgb(255, 0, 0),
        ["yellow"] = FromRgb(255, 255, 0),
        ["green"] = FromRgb(0, 255, 0),
        ["cyan"] = FromRgb(0, 255, 255),
        ["blue"] = FromRgb(0, 0, 255),
        ["magenta"] = FromRgb(255, 0, 255),
        ["gray"] = FromRgb(128, 128, 128),
        ["orange"] = FromRgb(255, 165, 0),
    };
}

/// <summary>Ограничивающий прямоугольник в мировых координатах.</summary>
public readonly struct CadBounds
{
    public double MinX { get; }
    public double MinY { get; }
    public double MaxX { get; }
    public double MaxY { get; }

    public CadBounds(double minX, double minY, double maxX, double maxY)
    {
        MinX = minX; MinY = minY; MaxX = maxX; MaxY = maxY;
    }

    public bool IsEmpty => MaxX < MinX || MaxY < MinY;

    public double Width => Math.Max(0, MaxX - MinX);
    public double Height => Math.Max(0, MaxY - MinY);

    public static CadBounds Empty => new(double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);

    public CadBounds Union(CadBounds other)
    {
        if (IsEmpty) return other;
        if (other.IsEmpty) return this;
        return new CadBounds(
            Math.Min(MinX, other.MinX), Math.Min(MinY, other.MinY),
            Math.Max(MaxX, other.MaxX), Math.Max(MaxY, other.MaxY));
    }
}

/// <summary>
/// Сущность 2D-чертежа. Живёт в ядре: ни SkiaSharp, ни WPF здесь нет — только
/// данные и геометрия (границы, попадание). Рендер и попадание по экрану делает UI.
/// </summary>
public abstract class CadEntity
{
    public EntityId Id { get; set; } = EntityId.NewId();
    public string Layer { get; set; } = "0";
    public CadColor Color { get; set; } = CadColor.FromRgb(230, 230, 230);

    /// <summary>Тип линии сущности. Пустая строка — стиль берётся из слоя.</summary>
    public string Linetype { get; set; } = "";

    /// <summary>Толщина линии в мм. Ноль — стиль берётся из слоя.</summary>
    public double Lineweight { get; set; }

    /// <summary>Выделение — состояние просмотра, в сериализации не участвует.</summary>
    public bool IsSelected { get; set; }

    /// <summary>Глубокая копия данных. Идентификатор сохраняется: копия — то же
    /// объект-значение, а не новая сущность (так работает отмена вставок).</summary>
    public abstract CadEntity CloneCore();

    public CadEntity Clone()
    {
        var copy = CloneCore();
        copy.Id = Id;
        copy.Layer = Layer;
        copy.Color = Color;
        copy.Linetype = Linetype;
        copy.Lineweight = Lineweight;
        copy.IsSelected = IsSelected;
        return copy;
    }

    public abstract CadBounds GetBounds();

    /// <summary>Попадание точки в допуск <paramref name="tol"/> (мировые единицы;
    /// UI передаёт размер кисти в мировых координатах).</summary>
    public abstract bool HitTest(Point2D point, double tol);

    public override string ToString() => $"{GetType().Name}#{Id}";
}

public class LineEntity : CadEntity
{
    public Point2D Start { get; set; }
    public Point2D End { get; set; }

    public LineEntity(Point2D start, Point2D end, CadColor? color = null, string layer = "0")
    {
        Start = start;
        End = end;
        if (color.HasValue) Color = color.Value;
        Layer = layer;
    }

    public override CadEntity CloneCore() => new LineEntity(Start, End, Color, Layer);

    public override CadBounds GetBounds() => new(
        Math.Min(Start.X, End.X), Math.Min(Start.Y, End.Y),
        Math.Max(Start.X, End.X), Math.Max(Start.Y, End.Y));

    public override bool HitTest(Point2D point, double tol) =>
        CadGeometry.DistancePointToSegment(point, Start, End) <= tol;
}

public class CircleEntity : CadEntity
{
    public Point2D Center { get; set; }
    public double Radius { get; set; }

    public CircleEntity(Point2D center, double radius, CadColor? color = null, string layer = "0")
    {
        Center = center;
        Radius = radius;
        if (color.HasValue) Color = color.Value;
        Layer = layer;
    }

    public override CadEntity CloneCore() => new CircleEntity(Center, Radius, Color, Layer);

    public override CadBounds GetBounds() => new(
        Center.X - Radius, Center.Y - Radius, Center.X + Radius, Center.Y + Radius);

    public override bool HitTest(Point2D point, double tol) =>
        Math.Abs(point.DistanceTo(Center) - Radius) <= tol;
}

public class RectangleEntity : CadEntity
{
    public double X0 { get; set; }
    public double Y0 { get; set; }
    public double X1 { get; set; }
    public double Y1 { get; set; }

    public RectangleEntity(Point2D a, Point2D b, CadColor? color = null, string layer = "0")
    {
        X0 = Math.Min(a.X, b.X);
        Y0 = Math.Min(a.Y, b.Y);
        X1 = Math.Max(a.X, b.X);
        Y1 = Math.Max(a.Y, b.Y);
        if (color.HasValue) Color = color.Value;
        Layer = layer;
    }

    public override CadEntity CloneCore() =>
        new RectangleEntity(new Point2D(X0, Y0), new Point2D(X1, Y1), Color, Layer);

    public override CadBounds GetBounds() => new(X0, Y0, X1, Y1);

    public override bool HitTest(Point2D point, double tol)
    {
        if (point.X < X0 - tol || point.X > X1 + tol || point.Y < Y0 - tol || point.Y > Y1 + tol)
            return false;
        // Только рамки: точка внутри прямоугольника «промахом» не считается его частью.
        return point.X <= X0 + tol || point.X >= X1 - tol || point.Y <= Y0 + tol || point.Y >= Y1 - tol;
    }
}

public class PolylineEntity : CadEntity
{
    public List<Point2D> Points { get; }

    /// <summary>Замкнута ли полилиния (последняя точка соединена с первой).</summary>
    public bool IsClosed { get; set; }

    /// <summary>Глобальная ширина полилинии (PEDIT Width), мм. 0 — тонкая.</summary>
    public double Width { get; set; }

    /// <summary>
    /// Выпуклость сегментов (DXF bulge = tan(включённого угла/4)). Элемент i —
    /// сегмент Points[i] → Points[i+1] (у замкнутой полилинии последний сегмент —
    /// Points[^1] → Points[0]). Ноль — прямой отрезок; 1 — полуокружность против
    /// часовой, −1 — по часовой. Список всегда той же длины, что и Points.
    /// </summary>
    public List<double> Bulges { get; }

    public PolylineEntity(IEnumerable<Point2D> points, CadColor? color = null, string layer = "0",
        bool isClosed = false, double width = 0, IEnumerable<double>? bulges = null)
    {
        Points = new List<Point2D>(points);
        if (color.HasValue) Color = color.Value;
        Layer = layer;
        IsClosed = isClosed;
        Width = width;
        Bulges = new List<double>(Points.Count);
        for (int i = 0; i < Points.Count; i++) Bulges.Add(0);
        if (bulges != null)
        {
            int i = 0;
            foreach (var b in bulges)
            {
                if (i >= Bulges.Count) break;
                Bulges[i++] = b;
            }
        }
    }

    public override CadEntity CloneCore() =>
        new PolylineEntity(Points, Color, Layer, IsClosed, Width, Bulges);

    /// <summary>Есть ли у полилинии хотя бы одна дуга.</summary>
    public bool HasBulges
    {
        get
        {
            foreach (var b in Bulges)
                if (Math.Abs(b) > 1e-12) return true;
            return false;
        }
    }

    /// <summary>Выпуклость сегмента i; вне диапазона — 0 (прямой).</summary>
    public double BulgeAt(int index) =>
        index >= 0 && index < Bulges.Count ? Bulges[index] : 0;

    /// <summary>Задать выпуклость сегмента i (PEDIT, число при выбранной вершине).</summary>
    public void SetBulge(int index, double value)
    {
        if (index < 0 || index >= Points.Count) return;
        Bulges[index] = Math.Abs(value) < 1e-12 ? 0 : value;
    }

    /// <summary>
    /// Удалить вершину (PEDIT, Enter при выбранной вершине). Смежные сегменты
    /// сливаются в один прямой. Нельзя удалить, если останется меньше двух точек
    /// (у замкнутой — меньше трёх). Возвращает false, если удаление невозможно.
    /// </summary>
    public bool RemoveVertex(int index)
    {
        if (index < 0 || index >= Points.Count) return false;
        int minPoints = IsClosed ? 3 : 2;
        if (Points.Count - 1 < minPoints) return false;

        Points.RemoveAt(index);
        Bulges.RemoveAt(index);
        // Смежные сегменты (i−1 и i) сливаются в один прямой.
        if (index > 0) Bulges[index - 1] = 0;
        else if (IsClosed && Bulges.Count > 0) Bulges[^1] = 0;
        // Хвостовой bulge открытой полилинии после последней точки не нужен.
        if (!IsClosed && Bulges.Count > 0) Bulges[^1] = 0;
        return true;
    }

    /// <summary>
    /// Полилиния, разложенная точками: дуговые сегменты заменены хордами.
    /// Нужен там, где дуга не различима (смещение, растяжка траектории,
    /// выдавливание). IsClosed сохраняется.
    /// </summary>
    public List<Point2D> Flatten(int maxStepDeg = 15.0)
    {
        var result = new List<Point2D>();
        int segCount = IsClosed ? Points.Count : Points.Count - 1;
        for (int i = 0; i < segCount; i++)
        {
            double bulge = BulgeAt(i);
            if (Math.Abs(bulge) > 1e-12 &&
                PolylineArc.TryFromSegment(Points[i], Points[(i + 1) % Points.Count], bulge, out var arc))
            {
                int n = arc.SegmentCount(maxStepDeg);
                for (int k = 0; k < n; k++)
                    result.Add(arc.PointAt((double)k / n));
            }
            else
            {
                result.Add(Points[i]);
            }
        }
        if (!IsClosed && Points.Count > 0) result.Add(Points[^1]);
        return result;
    }

    public override CadBounds GetBounds()
    {
        if (Points.Count == 0) return new CadBounds(0, 0, 0, 0);
        var b = CadBounds.Empty;
        foreach (var p in Points)
            b = b.Union(new CadBounds(p.X, p.Y, p.X, p.Y));
        // Дуги: габарит по фактической дуге, а не по хорде.
        int segCount = IsClosed ? Points.Count : Points.Count - 1;
        for (int i = 0; i < segCount; i++)
        {
            double bulge = BulgeAt(i);
            if (Math.Abs(bulge) <= 1e-12) continue;
            if (PolylineArc.TryFromSegment(Points[i], Points[(i + 1) % Points.Count], bulge, out var arc))
                b = b.Union(arc.GetBounds());
        }
        return b;
    }

    public override bool HitTest(Point2D point, double tol)
    {
        int segCount = IsClosed ? Points.Count : Points.Count - 1;
        for (int i = 0; i < segCount; i++)
        {
            var a = Points[i];
            var b = Points[(i + 1) % Points.Count];
            double bulge = BulgeAt(i);
            if (Math.Abs(bulge) > 1e-12 && PolylineArc.TryFromSegment(a, b, bulge, out var arc))
            {
                if (arc.DistanceTo(point) <= tol) return true;
            }
            else if (CadGeometry.DistancePointToSegment(point, a, b) <= tol)
                return true;
        }
        return false;
    }
}

public class ArcEntity : CadEntity
{
    public Point2D Center { get; set; }
    public double Radius { get; set; }
    public double StartAngle { get; set; }
    public double SweepAngle { get; set; }

    public ArcEntity(Point2D center, double radius, double startAngle, double sweepAngle,
        CadColor? color = null, string layer = "0")
    {
        Center = center;
        Radius = radius;
        StartAngle = startAngle;
        SweepAngle = sweepAngle;
        if (color.HasValue) Color = color.Value;
        Layer = layer;
    }

    public override CadEntity CloneCore() =>
        new ArcEntity(Center, Radius, StartAngle, SweepAngle, Color, Layer);

    public override CadBounds GetBounds() => new(
        Center.X - Radius, Center.Y - Radius, Center.X + Radius, Center.Y + Radius);

    /// <summary>Дуга по трём точкам: первой, средней (на дуге) и последней.</summary>
    public static ArcEntity? From3Points(Point2D p1, Point2D p2, Point2D p3,
        CadColor? color = null, string layer = "0")
    {
        double ax = p1.X, ay = p1.Y;
        double bx = p2.X, by = p2.Y;
        double cx = p3.X, cy = p3.Y;
        double D = 2 * (ax * (by - cy) + bx * (cy - ay) + cx * (ay - by));
        if (Math.Abs(D) < 1e-9) return null;

        double ux = ((ax * ax + ay * ay) * (by - cy) + (bx * bx + by * by) * (cy - ay)
                   + (cx * cx + cy * cy) * (ay - by)) / D;
        double uy = ((ax * ax + ay * ay) * (cx - bx) + (bx * bx + by * by) * (ax - cx)
                   + (cx * cx + cy * cy) * (bx - ax)) / D;
        var center = new Point2D(ux, uy);
        double radius = center.DistanceTo(p1);

        double a1 = Math.Atan2(ay - uy, ax - ux) * 180.0 / Math.PI;
        double a2 = Math.Atan2(by - uy, bx - ux) * 180.0 / Math.PI;
        double a3 = Math.Atan2(cy - uy, cx - ux) * 180.0 / Math.PI;
        double sweep = SweepThrough(a1, a2, a3);
        return new ArcEntity(center, radius, a1, sweep, color, layer);
    }

    public static double NormAngle(double a)
    {
        a %= 360;
        if (a < 0) a += 360;
        return a;
    }

    public static double SweepThrough(double startDeg, double midDeg, double endDeg)
    {
        double s = NormAngle(startDeg);
        double m = NormAngle(midDeg);
        double e = NormAngle(endDeg);
        double ccw = NormAngle(e - s);
        double cw = -(360 - ccw);
        double midCcw = NormAngle(m - s);
        return midCcw <= ccw ? ccw : cw;
    }

    public override bool HitTest(Point2D point, double tol)
    {
        double dist = point.DistanceTo(Center);
        if (Math.Abs(dist - Radius) > tol) return false;
        double angle = NormAngle(Math.Atan2(point.Y - Center.Y, point.X - Center.X) * 180.0 / Math.PI);
        double s = NormAngle(StartAngle);
        double sweep = SweepAngle;
        return sweep >= 0
            ? NormAngle(angle - s) <= sweep
            : NormAngle(s - angle) <= -sweep;
    }
}

public class TextEntity : CadEntity
{
    public Point2D Position { get; set; }
    public string Text { get; set; }
    public double Height { get; set; } = 24;

    public TextEntity(Point2D position, string text, CadColor? color = null, string layer = "0", double height = 24)
    {
        Position = position;
        Text = text;
        Height = height;
        if (color.HasValue) Color = color.Value;
        Layer = layer;
    }

    public override CadEntity CloneCore() => new TextEntity(Position, Text, Color, Layer, Height);

    public override CadBounds GetBounds() => new(
        Position.X,
        Position.Y - Height,
        Position.X + Text.Length * Height * 0.6,
        Position.Y);

    public override bool HitTest(Point2D point, double tol)
    {
        var b = GetBounds();
        return point.X >= b.MinX - tol && point.X <= b.MaxX + tol &&
               point.Y >= b.MinY - tol && point.Y <= b.MaxY + tol;
    }
}

public class DimLinearEntity : CadEntity
{
    public Point2D P1 { get; set; }
    public Point2D P2 { get; set; }
    public Point2D DimLinePoint { get; set; }

    public DimLinearEntity(Point2D p1, Point2D p2, Point2D dimLinePoint,
        CadColor? color = null, string layer = "0")
    {
        P1 = p1; P2 = p2; DimLinePoint = dimLinePoint;
        if (color.HasValue) Color = color.Value;
        Layer = layer;
    }

    public Point2D Mid => new((P1.X + P2.X) * 0.5, (P1.Y + P2.Y) * 0.5);

    /// <summary>Измеренное расстояние — то, что показывает размер.</summary>
    public double Distance => P1.DistanceTo(P2);

    public override CadEntity CloneCore() =>
        new DimLinearEntity(P1, P2, DimLinePoint, Color, Layer);

    public override CadBounds GetBounds()
    {
        var b = new CadBounds(
            Math.Min(Math.Min(P1.X, P2.X), DimLinePoint.X),
            Math.Min(Math.Min(P1.Y, P2.Y), DimLinePoint.Y),
            Math.Max(Math.Max(P1.X, P2.X), DimLinePoint.X),
            Math.Max(Math.Max(P1.Y, P2.Y), DimLinePoint.Y));
        return b;
    }

    public override bool HitTest(Point2D point, double tol) =>
        CadGeometry.DistancePointToSegment(point, P1, P2) <= tol ||
        CadGeometry.DistancePointToSegment(point, Mid, DimLinePoint) <= tol;
}

public class DimRadiusEntity : CadEntity
{
    public Point2D Center { get; set; }
    public double Radius { get; set; }
    public Point2D LabelPoint { get; set; }

    public DimRadiusEntity(Point2D center, double radius, Point2D labelPoint,
        CadColor? color = null, string layer = "0")
    {
        Center = center; Radius = radius; LabelPoint = labelPoint;
        if (color.HasValue) Color = color.Value;
        Layer = layer;
    }

    public Point2D Edge => new(Center.X + Radius, Center.Y);

    public override CadEntity CloneCore() =>
        new DimRadiusEntity(Center, Radius, LabelPoint, Color, Layer);

    public override CadBounds GetBounds() => new(
        Math.Min(Center.X - Radius, LabelPoint.X),
        Math.Min(Center.Y - Radius, LabelPoint.Y),
        Math.Max(Center.X + Radius, LabelPoint.X),
        Math.Max(Center.Y + Radius, LabelPoint.Y));

    public override bool HitTest(Point2D point, double tol) =>
        CadGeometry.DistancePointToSegment(point, Center, Edge) <= tol;
}

/// <summary>Определение блока: имя, базовая точка, список сущностей и атрибутов.</summary>
public class CadBlockDefinition
{
    public string Name { get; set; } = "";
    public List<CadEntity> Entities { get; set; } = new();
    public Point2D BasePoint { get; set; }

    /// <summary>Определения атрибутов блока (ATTDEF): Tag, значение по умолчанию, позиция, высота.</summary>
    public List<BlockAttributeDefinition> Attributes { get; set; } = new();
}

/// <summary>Определение атрибута блока (аналог ATTDEF в DXF).</summary>
public class BlockAttributeDefinition
{
    /// <summary>Метка атрибута (TAG), например «NAME», «QTY».</summary>
    public string Tag { get; set; } = "";

    /// <summary>Значение по умолчанию.</summary>
    public string DefaultValue { get; set; } = "";

    /// <summary>Относительная позиция внутри блока (от BasePoint).</summary>
    public Point2D Position { get; set; }

    /// <summary>Высота текста атрибута.</summary>
    public double Height { get; set; } = 12;

    public BlockAttributeDefinition Clone() => new()
    {
        Tag = Tag,
        DefaultValue = DefaultValue,
        Position = Position,
        Height = Height
    };
}

/// <summary>Многострочный текст: строки (разделитель \n), высота, ширина блока (0 = без ограничения).</summary>
public class MTextEntity : CadEntity
{
    public Point2D Position { get; set; }
    public string Text { get; set; } = "";
    public double Height { get; set; } = 24;

    /// <summary>Ширина блока переноса строк; 0 = без ограничения.</summary>
    public double Width { get; set; }

    public MTextEntity(Point2D position, string text, CadColor? color = null, string layer = "0",
        double height = 24, double width = 0)
    {
        Position = position;
        Text = text;
        Height = height;
        Width = width;
        if (color.HasValue) Color = color.Value;
        Layer = layer;
    }

    public IReadOnlyList<string> Lines => Text.Replace("\r\n", "\n").Split('\n');

    public override CadEntity CloneCore() => new MTextEntity(Position, Text, Color, Layer, Height, Width);

    public override CadBounds GetBounds()
    {
        var lines = Lines;
        double maxLen = 0;
        foreach (var l in lines) maxLen = Math.Max(maxLen, l.Length);
        double w = Width > 0 ? Width : maxLen * Height * 0.6;
        double h = lines.Count * Height * 1.2;
        return new CadBounds(Position.X, Position.Y - h, Position.X + w, Position.Y);
    }

    public override bool HitTest(Point2D point, double tol)
    {
        var b = GetBounds();
        return point.X >= b.MinX - tol && point.X <= b.MaxX + tol &&
               point.Y >= b.MinY - tol && point.Y <= b.MaxY + tol;
    }
}

/// <summary>Диаметральный размер: центр, радиус, точка выноски. Текст «Ø{d}».</summary>
public class DimDiameterEntity : CadEntity
{
    public Point2D Center { get; set; }
    public double Radius { get; set; }
    public Point2D LabelPoint { get; set; }

    public DimDiameterEntity(Point2D center, double radius, Point2D labelPoint,
        CadColor? color = null, string layer = "0")
    {
        Center = center;
        Radius = radius;
        LabelPoint = labelPoint;
        if (color.HasValue) Color = color.Value;
        Layer = layer;
    }

    public double Diameter => Radius * 2;

    /// <summary>Точка на окружности в направлении выноски.</summary>
    public Point2D Edge
    {
        get
        {
            double dx = LabelPoint.X - Center.X, dy = LabelPoint.Y - Center.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-9) return new Point2D(Center.X + Radius, Center.Y);
            return new Point2D(Center.X + dx / len * Radius, Center.Y + dy / len * Radius);
        }
    }

    public override CadEntity CloneCore() => new DimDiameterEntity(Center, Radius, LabelPoint, Color, Layer);

    public override CadBounds GetBounds() => new(
        Math.Min(Center.X - Radius, LabelPoint.X),
        Math.Min(Center.Y - Radius, LabelPoint.Y),
        Math.Max(Center.X + Radius, LabelPoint.X),
        Math.Max(Center.Y + Radius, LabelPoint.Y));

    public override bool HitTest(Point2D point, double tol) =>
        CadGeometry.DistancePointToSegment(point, Center, Edge) <= tol;
}

/// <summary>Угловой размер: вершина угла, две точки на лучах, точка выноски.</summary>
public class DimAngularEntity : CadEntity
{
    public Point2D Vertex { get; set; }
    public Point2D P1 { get; set; }
    public Point2D P2 { get; set; }
    public Point2D LabelPoint { get; set; }

    public DimAngularEntity(Point2D vertex, Point2D p1, Point2D p2, Point2D labelPoint,
        CadColor? color = null, string layer = "0")
    {
        Vertex = vertex;
        P1 = p1;
        P2 = p2;
        LabelPoint = labelPoint;
        if (color.HasValue) Color = color.Value;
        Layer = layer;
    }

    /// <summary>Угол между лучами (градусы, 0..360, против часовой от P1 к P2).</summary>
    public double AngleDeg
    {
        get
        {
            double a1 = Math.Atan2(P1.Y - Vertex.Y, P1.X - Vertex.X);
            double a2 = Math.Atan2(P2.Y - Vertex.Y, P2.X - Vertex.X);
            double d = (a2 - a1) * 180.0 / Math.PI;
            while (d < 0) d += 360;
            while (d >= 360) d -= 360;
            return d;
        }
    }

    public override CadEntity CloneCore() => new DimAngularEntity(Vertex, P1, P2, LabelPoint, Color, Layer);

    public override CadBounds GetBounds() => new(
        Math.Min(Math.Min(Vertex.X, P1.X), Math.Min(P2.X, LabelPoint.X)),
        Math.Min(Math.Min(Vertex.Y, P1.Y), Math.Min(P2.Y, LabelPoint.Y)),
        Math.Max(Math.Max(Vertex.X, P1.X), Math.Max(P2.X, LabelPoint.X)),
        Math.Max(Math.Max(Vertex.Y, P1.Y), Math.Max(P2.Y, LabelPoint.Y)));

    public override bool HitTest(Point2D point, double tol) =>
        CadGeometry.DistancePointToSegment(point, Vertex, P1) <= tol ||
        CadGeometry.DistancePointToSegment(point, Vertex, P2) <= tol;
}

/// <summary>Эллипс: центр, полуоси, поворот. Поворот — против часовой, радианы.</summary>
public class EllipseEntity : CadEntity
{
    public Point2D Center { get; set; }
    public double MajorRadius { get; set; }
    public double MinorRadius { get; set; }
    public double RotationRad { get; set; }

    public EllipseEntity(Point2D center, double majorRadius, double minorRadius,
        double rotationRad = 0, CadColor? color = null, string layer = "0")
    {
        Center = center;
        MajorRadius = majorRadius;
        MinorRadius = minorRadius;
        RotationRad = rotationRad;
        if (color.HasValue) Color = color.Value;
        Layer = layer;
    }

    public override CadEntity CloneCore() =>
        new EllipseEntity(Center, MajorRadius, MinorRadius, RotationRad, Color, Layer);

    public override CadBounds GetBounds()
    {
        // Габарит повёрнутого эллипса: a²cos²θ + b²sin²θ (макс) и обратное (мин)
        double c = Math.Cos(RotationRad), s = Math.Sin(RotationRad);
        double a = MajorRadius, b = MinorRadius;
        double ex = Math.Sqrt(a * a * c * c + b * b * s * s);
        double ey = Math.Sqrt(a * a * s * s + b * b * c * c);
        return new CadBounds(Center.X - ex, Center.Y - ey, Center.X + ex, Center.Y + ey);
    }

    public override bool HitTest(Point2D point, double tol)
    {
        // В локальной системе (без поворота): (x/a)² + (y/b)² = 1
        double dx = point.X - Center.X, dy = point.Y - Center.Y;
        double lx = dx * Math.Cos(RotationRad) + dy * Math.Sin(RotationRad);
        double ly = -dx * Math.Sin(RotationRad) + dy * Math.Cos(RotationRad);
        double v = (lx / MajorRadius) * (lx / MajorRadius) + (ly / MinorRadius) * (ly / MinorRadius);
        // Приближение: |v-1| в безразмерных единицах × локальный радиус ≈ расстояние
        double localR = Math.Min(MajorRadius, MinorRadius);
        return Math.Abs(v - 1) * localR <= tol;
    }

    /// <summary>Точки эллипса (n сегментов) — для рендера и DXF.</summary>
    public List<Point2D> GetPoints(int segments = 64)
    {
        var pts = new List<Point2D>(segments);
        for (int i = 0; i < segments; i++)
        {
            double t = 2 * Math.PI * i / segments;
            double x = MajorRadius * Math.Cos(t);
            double y = MinorRadius * Math.Sin(t);
            double rx = x * Math.Cos(RotationRad) - y * Math.Sin(RotationRad);
            double ry = x * Math.Sin(RotationRad) + y * Math.Cos(RotationRad);
            pts.Add(new Point2D(Center.X + rx, Center.Y + ry));
        }
        return pts;
    }
}

/// <summary>Сплайн (кривая Безье по контрольным точкам, кубическая).</summary>
public class SplineEntity : CadEntity
{
    public List<Point2D> ControlPoints { get; }
    public bool IsClosed { get; set; }
    public bool IsPolynomial { get; set; }

    /// <summary>Степень: 3 — кубический Безье (по умолчанию), 2 — квадратичный.</summary>
    public int Degree { get; set; } = 3;

    public SplineEntity(IEnumerable<Point2D> controlPoints, CadColor? color = null,
        string layer = "0", bool isClosed = false, int degree = 3)
    {
        ControlPoints = new List<Point2D>(controlPoints);
        if (color.HasValue) Color = color.Value;
        Layer = layer;
        IsClosed = isClosed;
        Degree = degree;
    }

    public override CadEntity CloneCore() =>
        new SplineEntity(ControlPoints, Color, Layer, IsClosed, Degree);

    public override CadBounds GetBounds()
    {
        if (ControlPoints.Count == 0) return new CadBounds(0, 0, 0, 0);
        var b = CadBounds.Empty;
        foreach (var p in ControlPoints)
            b = b.Union(new CadBounds(p.X, p.Y, p.X, p.Y));
        return b;
    }

    public override bool HitTest(Point2D point, double tol)
    {
        foreach (var p in Sample(16))
        {
            if (point.DistanceTo(p) <= tol) return true;
        }
        return false;
    }

    /// <summary>Аппроксимация кривой точками (r ≤ 16 на сегмент).</summary>
    public List<Point2D> Sample(int perSegment = 16)
    {
        var pts = new List<Point2D>();
        if (ControlPoints.Count == 0) return pts;
        if (ControlPoints.Count == 1) { pts.Add(ControlPoints[0]); return pts; }

        int segments = IsClosed ? ControlPoints.Count : ControlPoints.Count - 1;
        for (int s = 0; s < segments; s++)
        {
            var p0 = ControlPoints[s];
            var p1 = ControlPoints[(s + 1) % ControlPoints.Count];
            // Для кубического Безье нужны 4 точки: берём p0,p1 и соседние для направления
            var pPrev = ControlPoints[(s - 1 + ControlPoints.Count) % ControlPoints.Count];
            var pNext = ControlPoints[(s + 2) % ControlPoints.Count];
            var c0 = s == 0 ? p0 : ControlPoints[s];
            var c1 = Degree == 3
                ? new Point2D(p0.X + (p1.X - pPrev.X) / 6.0, p0.Y + (p1.Y - pPrev.Y) / 6.0)
                : p0;
            var c2 = Degree == 3
                ? new Point2D(p1.X - (pNext.X - p0.X) / 6.0, p1.Y - (pNext.Y - p0.Y) / 6.0)
                : p1;
            var c3 = p1;
            for (int i = 0; i <= perSegment; i++)
            {
                double t = (double)i / perSegment;
                pts.Add(BezierPoint(c0, c1, c2, c3, t));
            }
        }
        return pts;
    }

    private static Point2D BezierPoint(Point2D p0, Point2D p1, Point2D p2, Point2D p3, double t)
    {
        double u = 1 - t;
        double b0 = u * u * u, b1 = 3 * u * u * t, b2 = 3 * u * t * t, b3 = t * t * t;
        return new Point2D(
            b0 * p0.X + b1 * p1.X + b2 * p2.X + b3 * p3.X,
            b0 * p0.Y + b1 * p1.Y + b2 * p2.Y + b3 * p3.Y);
    }
}

/// <summary>Вставленный блок: имя блока, точка вставки, поворот, масштаб, значения атрибутов.</summary>
public class BlockReferenceEntity : CadEntity
{
    public string BlockName { get; set; }
    public Point2D InsertPoint { get; set; }
    public double RotationRad { get; set; }
    public double Scale { get; set; } = 1.0;

    /// <summary>Значения атрибутов вставки (TAG → значение). Пустой словарь = атрибуты не заданы.</summary>
    public Dictionary<string, string> AttributeValues { get; set; } = new();

    public BlockReferenceEntity(string blockName, Point2D insertPoint,
        double rotationRad = 0, double scale = 1.0, CadColor? color = null, string layer = "0")
    {
        BlockName = blockName;
        InsertPoint = insertPoint;
        RotationRad = rotationRad;
        Scale = scale;
        if (color.HasValue) Color = color.Value;
        Layer = layer;
    }

    public override CadEntity CloneCore()
    {
        var copy = new BlockReferenceEntity(BlockName, InsertPoint, RotationRad, Scale, Color, Layer);
        foreach (var kv in AttributeValues) copy.AttributeValues[kv.Key] = kv.Value;
        return copy;
    }

    public override CadBounds GetBounds()
    {
        // Приблизительный габарит: квадрат вокруг точки вставки (реальный — после резолва блока)
        double r = 50 * Scale; // условный радиус, уточняется при резолве
        return new CadBounds(InsertPoint.X - r, InsertPoint.Y - r, InsertPoint.X + r, InsertPoint.Y + r);
    }

    public override bool HitTest(Point2D point, double tol)
    {
        double r = 50 * Scale;
        return Math.Abs(point.X - InsertPoint.X) <= r + tol &&
               Math.Abs(point.Y - InsertPoint.Y) <= r + tol;
    }
}

/// <summary>Штриховка: граница (полилиния) и параметры штриховки.</summary>
public class HatchEntity : CadEntity
{
    public PolylineEntity Boundary { get; set; }
    public double AngleDeg { get; set; } = 45.0;
    public double Spacing { get; set; } = 5.0;
    public HatchPattern Pattern { get; set; } = HatchPattern.Lines;

    public HatchEntity(PolylineEntity boundary, double angleDeg = 45.0, double spacing = 5.0,
        HatchPattern pattern = HatchPattern.Lines, CadColor? color = null, string layer = "0")
    {
        Boundary = boundary;
        AngleDeg = angleDeg;
        Spacing = spacing;
        Pattern = pattern;
        if (color.HasValue) Color = color.Value;
        Layer = layer;
    }

    public override CadEntity CloneCore() =>
        new HatchEntity((PolylineEntity)Boundary.Clone(), AngleDeg, Spacing, Pattern, Color, Layer);

    public override CadBounds GetBounds() => Boundary.GetBounds();

    public override bool HitTest(Point2D point, double tol) => Boundary.HitTest(point, tol);

    /// <summary>Линии штриховки в глобальных координатах (для рендера).</summary>
    public List<(Point2D Start, Point2D End)> GetHatchLines()
    {
        var lines = new List<(Point2D, Point2D)>();
        var bounds = Boundary.GetBounds();
        double rad = AngleDeg * Math.PI / 180.0;
        double cos = Math.Cos(rad), sin = Math.Sin(rad);
        double diag = Math.Sqrt((bounds.MaxX - bounds.MinX) * (bounds.MaxX - bounds.MinX) +
                                (bounds.MaxY - bounds.MinY) * (bounds.MaxY - bounds.MinY));
        double cx = (bounds.MinX + bounds.MaxX) / 2, cy = (bounds.MinY + bounds.MaxY) / 2;
        int count = (int)(diag / Spacing) + 2;
        for (int i = -count; i <= count; i++)
        {
            double offset = i * Spacing;
            // Перпендикулярная линия через (cx + offset*cos, cy + offset*sin)
            Point2D p1 = new(cx + offset * cos - diag * sin, cy + offset * sin + diag * cos);
            Point2D p2 = new(cx + offset * cos + diag * sin, cy + offset * sin - diag * cos);
            lines.Add((p1, p2));
        }
        return lines;
    }
}

public enum HatchPattern { Lines, Cross, Diagonal }
