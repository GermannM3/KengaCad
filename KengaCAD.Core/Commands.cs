using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KengaCAD.Core;

/// <summary>
/// Всё, что нужно команде для работы: сам документ, история и настройки черчения
/// (слой, цвет). Команда не знает про окно — её можно прогнать в тесте.
/// </summary>
public class CommandContext
{
    public CommandContext(CadDocument document, UndoRedoManager history)
    {
        Document = document ?? throw new ArgumentNullException(nameof(document));
        History = history ?? throw new ArgumentNullException(nameof(history));
    }

    public CadDocument Document { get; }

    public UndoRedoManager History { get; }

    /// <summary>Слой, на котором рисуют новые сущности.</summary>
    public string Layer { get; set; } = "0";

    /// <summary>Цвет новых сущностей.</summary>
    public CadColor Color { get; set; } = CadColor.FromRgb(255, 255, 255);

    /// <summary>Выделенные сущности — цель команд редактирования.</summary>
    public List<CadEntity> Selected => Document.Entities.Where(e => e.IsSelected).ToList();

    /// <summary>
    /// Поиск сущности под точкой на холсте. Ставит UI (в тестах — null или
    /// простая функция по списку сущностей). Нужен TRIM/EXTEND/FILLET.
    /// </summary>
    public Func<Point2D, CadEntity?>? HitTest { get; set; }

    /// <summary>Выполнить команду и положить её в историю.</summary>
    public void Execute(DocumentCommand command) => History.Execute(command);

    public void AddEntity(CadEntity entity, string? name = null) =>
        History.Execute(new AddEntityCommand(Document, entity, name));
}

/// <summary>
/// Интерактивная команда — конечный автомат: принимает точки, ждёт Enter/Esc.
/// Пример: LINE → точка 1 → точка 2 → Enter (готово).
/// </summary>
public abstract class InteractiveCommand
{
    protected InteractiveCommand(CommandContext context, string name)
    {
        Context = context;
        Name = name;
    }

    protected CommandContext Context { get; }

    /// <summary>Имя для статусной строки.</summary>
    public string Name { get; }

    /// <summary>Команда закончена (создала объект или отменена) — можно брать следующую.</summary>
    public bool IsFinished { get; protected set; }

    /// <summary>
    /// Сообщение о результате (для статусной строки): «Поворот выполнен (45°)»,
    /// «Обрезка не выполнена» и т.п. Пусто — показать Prompt или «Готово».
    /// </summary>
    public string? LastMessage { get; protected set; }

    /// <summary>Точки, уже поставленные в этой команде. Нужно для превью на холсте.</summary>
    public virtual IReadOnlyList<Point2D> Points => _points;

    /// <summary>Что спросить у оператора сейчас. Пустая строка — ничего не спрашивать.</summary>
    public virtual string Prompt => "";

    /// <summary>Точка на холсте. Возвращает false, если точка не принята.</summary>
    public virtual bool OnPoint(Point2D point) { IsFinished = true; return false; }

    /// <summary>Enter. По умолчанию — завершить команду.</summary>
    public virtual bool OnEnter() { IsFinished = true; return true; }

    /// <summary>Esc: сбросить незавершённое, ничего не создав.</summary>
    public virtual void OnCancel()
    {
        _points.Clear();
        IsFinished = true;
    }

    /// <summary>Число из командной строки (например радиус FILLET).</summary>
    public virtual bool OnNumber(double value) => false;

    /// <summary>
    /// Команда принимает числа, а не точки (ARRAY: строки, столбцы, шаг X, шаг Y).
    /// Тогда <see cref="CommandProcessor"/> подаёт аргументы через <see cref="OnNumber"/>.
    /// </summary>
    public virtual bool AcceptsNumbers => false;

    /// <summary>Точки, поставленные в этой команде (для превью).</summary>
    protected readonly List<Point2D> _points = new();
}

/// <summary>Линия: две точки.</summary>
public class LineCommand : InteractiveCommand
{
    public LineCommand(CommandContext ctx) : base(ctx, "LINE") { }

    public override string Prompt => _points.Count == 0
        ? "LINE: укажите первую точку"
        : "LINE: укажите вторую точку";

    public override bool OnPoint(Point2D point)
    {
        _points.Add(point);
        if (_points.Count < 2) return true;
        Context.AddEntity(new LineEntity(_points[0], _points[1], Context.Color, Context.Layer), "Линия");
        _points.Clear();
        IsFinished = true;
        return true;
    }
}

/// <summary>Окружность: центр и точка на окружности.</summary>
public class CircleCommand : InteractiveCommand
{
    public CircleCommand(CommandContext ctx) : base(ctx, "CIRCLE") { }

    public override string Prompt => _points.Count == 0
        ? "CIRCLE: укажите центр"
        : "CIRCLE: укажите точку на окружности";

    public override bool OnPoint(Point2D point)
    {
        if (_points.Count > 0)
        {
            double radius = _points[0].DistanceTo(point);
            if (radius <= 1e-9) return false;
            Context.AddEntity(new CircleEntity(_points[0], radius, Context.Color, Context.Layer), "Окружность");
            _points.Clear();
            IsFinished = true;
            return true;
        }
        _points.Add(point);
        return true;
    }
}

/// <summary>Эллипс: центр, полуось X, полуось Y, поворот (радианы).</summary>
public class EllipseCommand : InteractiveCommand
{
    private readonly List<double> _numbers = new();
    private bool _centerSet;

    public EllipseCommand(CommandContext ctx) : base(ctx, "ELLIPSE") { }

    public override bool AcceptsNumbers => true;

    public override string Prompt => _centerSet
        ? "ELLIPSE: укажите центр, полуось X, полуось Y и поворот (числа)"
        : "ELLIPSE: укажите центр";

    public override bool OnPoint(Point2D point)
    {
        if (_centerSet) return false;
        _center = point;
        _centerSet = true;
        return true;
    }

    private Point2D _center;

    public override bool OnNumber(double value)
    {
        // Числа: полуось X, полуось Y, поворот (радианы). Центр — первой точкой.
        if (!_centerSet) return false;
        _numbers.Add(value);
        if (_numbers.Count == 1)
        {
            if (value <= 1e-9) return false;
            return true;
        }
        if (_numbers.Count == 2)
        {
            if (value <= 1e-9) return false;
            return true;
        }
        if (_numbers.Count == 3)
        {
            Context.AddEntity(new EllipseEntity(_center, _numbers[0], _numbers[1], value,
                Context.Color, Context.Layer), "Эллипс");
            _numbers.Clear();
            _centerSet = false;
            IsFinished = true;
            return true;
        }
        return false;
    }
}

/// <summary>Сплайн: точки до Enter, замыкание первой точки — замкнутый.</summary>
public class SplineCommand : InteractiveCommand
{
    public SplineCommand(CommandContext ctx) : base(ctx, "SPLINE") { }

    public override string Prompt => _points.Count == 0
        ? "SPLINE: укажите первую контрольную точку"
        : $"SPLINE: точек {_points.Count}, Enter — закончить";

    public override bool OnPoint(Point2D point)
    {
        if (_points.Count > 2 && _points[0].DistanceTo(point) <= 1e-9)
        {
            var closed = new SplineEntity(_points, Context.Color, Context.Layer, true);
            Context.AddEntity(closed, "Сплайн");
            _points.Clear();
            IsFinished = true;
            return true;
        }
        _points.Add(point);
        return true;
    }

    public override bool OnEnter()
    {
        if (_points.Count < 2) { IsFinished = true; return false; }
        var spline = new SplineEntity(_points, Context.Color, Context.Layer);
        Context.AddEntity(spline, "Сплайн");
        _points.Clear();
        IsFinished = true;
        return true;
    }
}

/// <summary>Штриховка: граница — полилиния, потом угол и шаг.</summary>
public class HatchCommand : InteractiveCommand
{
    private readonly List<double> _numbers = new();
    private PolylineEntity? _boundary;

    public HatchCommand(CommandContext ctx) : base(ctx, "HATCH") { }

    public override bool AcceptsNumbers => true;

    public override string Prompt => _boundary == null
        ? "HATCH: укажите точки границы (полилиния), Enter — закончить"
        : "HATCH: укажите угол (град) и шаг";

    public override bool OnPoint(Point2D point)
    {
        if (_boundary != null) return false;
        _points.Add(point);
        return true;
    }

    public override bool OnEnter()
    {
        if (_boundary != null) return false;
        if (_points.Count < 3) { IsFinished = true; return false; }
        _boundary = new PolylineEntity(_points, Context.Color, Context.Layer, true);
        _points.Clear();
        return true;
    }

    public override bool OnNumber(double value)
    {
        // Первый числовой параметр = конец полилинии (как Enter)
        if (_boundary == null)
        {
            if (_points.Count < 3) return false;
            _boundary = new PolylineEntity(_points, Context.Color, Context.Layer, true);
            _points.Clear();
        }
        _numbers.Add(value);
        if (_numbers.Count == 2)
        {
            var hatch = new HatchEntity(_boundary, _numbers[0], _numbers[1],
                HatchPattern.Lines, Context.Color, Context.Layer);
            Context.AddEntity(hatch, "Штриховка");
            _numbers.Clear();
            _boundary = null;
            IsFinished = true;
            return true;
        }
        return true;
    }
}

/// <summary>Прямоугольник: два угловых пункта.</summary>
public class RectangleCommand : InteractiveCommand
{
    public RectangleCommand(CommandContext ctx) : base(ctx, "RECTANGLE") { }

    public override string Prompt => _points.Count == 0
        ? "RECTANGLE: укажите первый угол"
        : "RECTANGLE: укажите противоположный угол";

    public override bool OnPoint(Point2D point)
    {
        if (_points.Count > 0)
        {
            var first = _points[0];
            if (Math.Abs(point.X - first.X) < 1e-9 || Math.Abs(point.Y - first.Y) < 1e-9) return false;
            Context.AddEntity(new RectangleEntity(first, point, Context.Color, Context.Layer), "Прямоугольник");
            _points.Clear();
            IsFinished = true;
            return true;
        }
        _points.Add(point);
        return true;
    }
}

/// <summary>Полилиния: точки до Enter, замкнутая — по замыканию первой точки.</summary>
public class PolylineCommand : InteractiveCommand
{
    public PolylineCommand(CommandContext ctx) : base(ctx, "POLYLINE") { }

    public override string Prompt => _points.Count == 0
        ? "POLYLINE: укажите первую точку"
        : $"POLYLINE: точек {_points.Count}, Enter — закончить";

    public override bool OnPoint(Point2D point)
    {
        if (_points.Count > 0 && _points[0].DistanceTo(point) <= 1e-9)
        {
            // Замкнули вручную — завершаем замкнутой.
            Finish(isClosed: true);
            return true;
        }
        _points.Add(point);
        return true;
    }

    public override bool OnEnter()
    {
        if (_points.Count < 2) { IsFinished = true; return false; }
        Finish(isClosed: false);
        return true;
    }

    private void Finish(bool isClosed)
    {
        if (_points.Count >= 2)
            Context.AddEntity(new PolylineEntity(_points, Context.Color, Context.Layer, isClosed), "Полилиния");
        _points.Clear();
        IsFinished = true;
    }
}

/// <summary>Дуга по трём точкам.</summary>
public class ArcCommand : InteractiveCommand
{
    public ArcCommand(CommandContext ctx) : base(ctx, "ARC") { }

    public override string Prompt => $"ARC: точка {Math.Min(_points.Count + 1, 3)} из 3";

    public override bool OnPoint(Point2D point)
    {
        _points.Add(point);
        if (_points.Count < 3) return true;
        var arc = ArcEntity.From3Points(_points[0], _points[1], _points[2], Context.Color, Context.Layer);
        if (arc != null) Context.AddEntity(arc, "Дуга");
        _points.Clear();
        IsFinished = true;
        return arc != null;
    }
}

/// <summary>Текст: точка вставки, затем строка.</summary>
public class TextCommand : InteractiveCommand
{
    public TextCommand(CommandContext ctx) : base(ctx, "TEXT") { }

    public override string Prompt => _points.Count == 0 ? "TEXT: укажите точку вставки" : "TEXT: введите текст";

    public override bool OnPoint(Point2D point)
    {
        _points.Add(point);
        return true;
    }

    /// <summary>Ввод текста: точка уже указана, строка получена.</summary>
    public bool OnText(string? text)
    {
        if (_points.Count == 0 || string.IsNullOrWhiteSpace(text)) { IsFinished = true; return false; }
        Context.AddEntity(new TextEntity(_points[0], text.Trim(), Context.Color, Context.Layer), "Текст");
        _points.Clear();
        IsFinished = true;
        return true;
    }
}

/// <summary>Многострочный текст: точка вставки, затем строки (разделитель «|» или \n).</summary>
public class MTextCommand : InteractiveCommand
{
    public MTextCommand(CommandContext ctx) : base(ctx, "MTEXT") { }

    public override string Prompt => _points.Count == 0
        ? "MTEXT: укажите точку вставки"
        : "MTEXT: введите текст (строки через |)";

    public override bool OnPoint(Point2D point)
    {
        if (_points.Count > 0) return false;
        _points.Add(point);
        return true;
    }

    /// <summary>Ввод текста: «|» или \n — перенос строки.</summary>
    public bool OnText(string? text)
    {
        if (_points.Count == 0 || string.IsNullOrWhiteSpace(text)) { IsFinished = true; return false; }
        string normalized = text.Trim().Replace("|", "\n");
        Context.AddEntity(new MTextEntity(_points[0], normalized, Context.Color, Context.Layer), "Многострочный текст");
        _points.Clear();
        IsFinished = true;
        return true;
    }
}

/// <summary>
/// Перемещение выделенного: базовая точка, затем смещение.
/// Работает как интерактивная команда и как однострочник `MOVE 0,0 10,0`.
/// </summary>
public class MoveCommand : InteractiveCommand
{
    public MoveCommand(CommandContext ctx) : base(ctx, "MOVE") { }

    public override string Prompt => _points.Count == 0
        ? "MOVE: укажите базовую точку"
        : "MOVE: укажите точку назначения";

    public override bool OnPoint(Point2D point)
    {
        _points.Add(point);
        if (_points.Count < 2) return true;
        bool moved = Apply(Delta);
        _points.Clear();
        IsFinished = true;
        return moved;
    }

    /// <summary>Вектор смещения: вторая точка минус базовая.</summary>
    private Point2D Delta => new(_points[1].X - _points[0].X, _points[1].Y - _points[0].Y);

    /// <summary>Переместить на вектор сразу (из командной строки).</summary>
    public bool Apply(Point2D delta)
    {
        var selected = Context.Selected;
        if (selected.Count == 0) { LastMessage = "Выделите объекты для перемещения"; return false; }
        var batch = new CompositeCommand(Context.Document, "Перемещение");
        foreach (var entity in selected)
            batch.Add(new EditEntityCommand(Context.Document, entity,
                e => CadGeometry.MoveEntity(e, delta), "Переместить"));
        Context.Execute(batch);
        LastMessage = "Перемещение завершено";
        return true;
    }
}

/// <summary>Копирование выделенного.</summary>
public class CopyCommand : InteractiveCommand
{
    public CopyCommand(CommandContext ctx) : base(ctx, "COPY") { }

    public override string Prompt => _points.Count == 0
        ? "COPY: укажите базовую точку"
        : "COPY: укажите точку вставки";

    public override bool OnPoint(Point2D point)
    {
        _points.Add(point);
        if (_points.Count < 2) return true;
        bool copied = Apply(Delta);
        _points.Clear();
        IsFinished = true;
        return copied;
    }

    private Point2D Delta => new(_points[1].X - _points[0].X, _points[1].Y - _points[0].Y);

    public bool Apply(Point2D delta)
    {
        var selected = Context.Selected;
        if (selected.Count == 0) { LastMessage = "Выделите объекты для копирования"; return false; }
        var batch = new CompositeCommand(Context.Document, "Копирование");
        foreach (var entity in selected)
        {
            var copy = CadGeometry.CloneEntity(entity, delta);
            if (copy != null) batch.Add(new AddEntityCommand(Context.Document, copy, "Копия"));
        }
        if (batch.Commands.Count == 0) { LastMessage = "Копирование не выполнено"; return false; }
        Context.Execute(batch);
        LastMessage = "Копирование завершено";
        return true;
    }
}

/// <summary>Поворот выделенного вокруг центра: центр, затем точка, задающая угол.</summary>
public class RotateCommand : InteractiveCommand
{
    public RotateCommand(CommandContext ctx) : base(ctx, "ROTATE") { }

    public override string Prompt => _points.Count == 0
        ? "ROTATE: укажите центр поворота"
        : "ROTATE: укажите точку, задающую угол";

    public override bool OnPoint(Point2D point)
    {
        _points.Add(point);
        if (_points.Count < 2) return true;

        var selected = Context.Selected;
        if (selected.Count == 0) { IsFinished = true; LastMessage = "Выделите объекты для поворота"; return false; }

        var center = _points[0];
        double angle = Math.Atan2(_points[1].Y - center.Y, _points[1].X - center.X);
        var batch = new CompositeCommand(Context.Document, "Поворот");
        foreach (var entity in selected)
            batch.Add(new EditEntityCommand(Context.Document, entity,
                e => CadGeometry.RotateEntity(e, center, angle), "Повернуть"));
        Context.Execute(batch);

        _points.Clear();
        IsFinished = true;
        LastMessage = $"Поворот выполнен ({(angle * 180 / Math.PI).ToString("F1", CultureInfo.InvariantCulture)}°)";
        return true;
    }
}

/// <summary>Масштаб выделенного: база, затем точка, задающая коэффициент (расстояние/100).</summary>
public class ScaleCommand : InteractiveCommand
{
    public ScaleCommand(CommandContext ctx) : base(ctx, "SCALE") { }

    public override string Prompt => _points.Count == 0
        ? "SCALE: укажите базу масштаба"
        : "SCALE: укажите точку, задающую коэффициент";

    public override bool OnPoint(Point2D point)
    {
        _points.Add(point);
        if (_points.Count < 2) return true;

        var selected = Context.Selected;
        if (selected.Count == 0) { IsFinished = true; LastMessage = "Выделите объекты для масштабирования"; return false; }

        var basePoint = _points[0];
        double factor = basePoint.DistanceTo(_points[1]) / 100.0;
        if (factor < 0.01) factor = 0.01;
        var batch = new CompositeCommand(Context.Document, "Масштаб");
        foreach (var entity in selected)
            batch.Add(new EditEntityCommand(Context.Document, entity,
                e => CadGeometry.ScaleEntity(e, basePoint, factor), "Масштабировать"));
        Context.Execute(batch);

        _points.Clear();
        IsFinished = true;
        LastMessage = $"Масштаб: x{factor.ToString("F2", CultureInfo.InvariantCulture)}";
        return true;
    }
}

/// <summary>Зеркальное отражение выделенного относительно двух точек оси.</summary>
public class MirrorCommand : InteractiveCommand
{
    public MirrorCommand(CommandContext ctx) : base(ctx, "MIRROR") { }

    public override string Prompt => _points.Count == 0
        ? "MIRROR: укажите первую точку оси"
        : "MIRROR: укажите вторую точку оси";

    public override bool OnPoint(Point2D point)
    {
        _points.Add(point);
        if (_points.Count < 2) return true;

        var selected = Context.Selected;
        if (selected.Count == 0) { IsFinished = true; LastMessage = "Выделите объекты для зеркала"; return false; }

        var a = _points[0];
        var b = _points[1];
        var batch = new CompositeCommand(Context.Document, "Зеркало");
        foreach (var entity in selected)
            batch.Add(new EditEntityCommand(Context.Document, entity,
                e => CadGeometry.MirrorEntity(e, a, b), "Отразить"));
        Context.Execute(batch);

        _points.Clear();
        IsFinished = true;
        LastMessage = "Зеркало выполнено";
        return true;
    }
}

/// <summary>
/// Смещение (OFFSET): сущность выбирается первой точкой, расстояние — второй
/// (расстояние до сущности, сторона — по положению точки).
/// </summary>
public class OffsetCommand : InteractiveCommand
{
    private CadEntity? _source;

    public OffsetCommand(CommandContext ctx) : base(ctx, "OFFSET") { }

    public override string Prompt => _source == null
        ? "OFFSET: выберите объект"
        : "OFFSET: укажите сторону и расстояние";

    public override bool OnPoint(Point2D point)
    {
        if (_source == null)
        {
            _source = Context.HitTest?.Invoke(point);
            if (_source == null) { LastMessage = "OFFSET: объект не найден"; return false; }
            return true;
        }

        double distance = DistanceTo(_source, point);
        var offset = CadGeometry.OffsetEntity(_source, distance, point);
        if (offset == null)
        {
            LastMessage = "OFFSET: смещение невозможно";
            return false;
        }

        offset.Id = EntityId.NewId();
        Context.AddEntity(offset, "Смещение");
        LastMessage = "Смещение выполнено";
        _source = null;
        IsFinished = true;
        return true;
    }

    public override void OnCancel()
    {
        _source = null;
        base.OnCancel();
    }

    /// <summary>Расстояние от точки до сущности (для линии — до отрезка).</summary>
    private static double DistanceTo(CadEntity entity, Point2D point) => entity switch
    {
        LineEntity l => CadGeometry.DistancePointToSegment(point, l.Start, l.End),
        CircleEntity c => Math.Abs(point.DistanceTo(c.Center) - c.Radius),
        ArcEntity a => Math.Abs(point.DistanceTo(a.Center) - a.Radius),
        PolylineEntity pl => MinDistanceToPolyline(pl, point),
        _ => 0
    };

    private static double MinDistanceToPolyline(PolylineEntity pl, Point2D point)
    {
        double best = double.MaxValue;
        int n = pl.Points.Count;
        int segs = pl.IsClosed ? n : n - 1;
        for (int i = 0; i < segs; i++)
            best = Math.Min(best, CadGeometry.DistancePointToSegment(point,
                pl.Points[i], pl.Points[(i + 1) % n]));
        return best;
    }
}

/// <summary>Удаление границ: граница через HitTest, затем цель.</summary>
public class TrimCommand : InteractiveCommand
{
    private CadEntity? _boundary;

    public TrimCommand(CommandContext ctx) : base(ctx, "TRIM") { }

    public override string Prompt => _boundary == null
        ? "TRIM: выберите границу"
        : "TRIM: выберите объект для обрезки";

    public override bool OnPoint(Point2D point)
    {
        if (_boundary == null)
        {
            _boundary = Context.HitTest?.Invoke(point);
            if (_boundary == null) { LastMessage = "TRIM: граница не найдена"; return false; }
            return true;
        }

        var target = Context.HitTest?.Invoke(point) as LineEntity;
        if (target != null && CadGeometry.TryTrimLine(target, _boundary, point, out var trimmed) && trimmed != null)
        {
            Context.Execute(new ReplaceEntityCommand(Context.Document, target, trimmed, "Обрезать"));
            LastMessage = "Обрезка выполнена";
        }
        else
        {
            LastMessage = "Обрезка не выполнена";
        }

        _boundary = null;
        IsFinished = true;
        return target != null;
    }

    public override void OnCancel()
    {
        _boundary = null;
        base.OnCancel();
    }
}

/// <summary>Удлинение линии до границы: граница, затем удлиняемая линия.</summary>
public class ExtendCommand : InteractiveCommand
{
    private CadEntity? _boundary;

    public ExtendCommand(CommandContext ctx) : base(ctx, "EXTEND") { }

    public override string Prompt => _boundary == null
        ? "EXTEND: выберите границу"
        : "EXTEND: выберите линию для удлинения";

    public override bool OnPoint(Point2D point)
    {
        if (_boundary == null)
        {
            _boundary = Context.HitTest?.Invoke(point);
            if (_boundary == null) { LastMessage = "EXTEND: граница не найдена"; return false; }
            return true;
        }

        var line = Context.HitTest?.Invoke(point) as LineEntity;
        if (line != null && CadGeometry.TryExtendLine(line, _boundary, point, out var extended) && extended != null)
        {
            Context.Execute(new ReplaceEntityCommand(Context.Document, line, extended, "Удлинить"));
            LastMessage = "Удлинение выполнено";
        }
        else
        {
            LastMessage = "Удлинение не выполнено";
        }

        _boundary = null;
        IsFinished = true;
        return line != null;
    }

    public override void OnCancel()
    {
        _boundary = null;
        base.OnCancel();
    }
}

/// <summary>Линейный размер: первая точка, вторая точка, положение размерной линии.</summary>
public class DimLinearCommand : InteractiveCommand
{
    public DimLinearCommand(CommandContext ctx) : base(ctx, "DIMLINEAR") { }

    public override string Prompt => _points.Count switch
    {
        0 => "DIMLINEAR: укажите первую точку",
        1 => "DIMLINEAR: укажите вторую точку",
        _ => "DIMLINEAR: укажите положение размерной линии"
    };

    public override bool OnPoint(Point2D point)
    {
        _points.Add(point);
        if (_points.Count < 3) return true;

        Context.AddEntity(new DimLinearEntity(_points[0], _points[1], _points[2],
            Context.Color, Context.Layer), "Линейный размер");
        _points.Clear();
        IsFinished = true;
        LastMessage = "Линейный размер добавлен";
        return true;
    }
}

/// <summary>Радиальный размер: окружность, затем положение выноски.</summary>
public class DimRadiusCommand : InteractiveCommand
{
    private CircleEntity? _circle;

    public DimRadiusCommand(CommandContext ctx) : base(ctx, "DIMRADIUS") { }

    public override string Prompt => _circle == null
        ? "DIMRADIUS: выберите окружность"
        : "DIMRADIUS: укажите положение выноски";

    public override bool OnPoint(Point2D point)
    {
        if (_circle == null)
        {
            _circle = Context.HitTest?.Invoke(point) as CircleEntity;
            if (_circle == null) { LastMessage = "DIMRADIUS: выберите окружность"; return false; }
            return true;
        }

        Context.AddEntity(new DimRadiusEntity(_circle.Center, _circle.Radius, point,
            Context.Color, Context.Layer), "Радиальный размер");
        _circle = null;
        IsFinished = true;
        LastMessage = "Радиальный размер добавлен";
        return true;
    }

    public override void OnCancel()
    {
        _circle = null;
        base.OnCancel();
    }
}

/// <summary>Диаметральный размер: окружность, затем положение выноски. Текст «Ø{d}».</summary>
public class DimDiameterCommand : InteractiveCommand
{
    private CircleEntity? _circle;

    public DimDiameterCommand(CommandContext ctx) : base(ctx, "DIMDIAMETER") { }

    public override string Prompt => _circle == null
        ? "DIMDIAMETER: выберите окружность"
        : "DIMDIAMETER: укажите положение выноски";

    public override bool OnPoint(Point2D point)
    {
        if (_circle == null)
        {
            _circle = Context.HitTest?.Invoke(point) as CircleEntity;
            if (_circle == null) { LastMessage = "DIMDIAMETER: выберите окружность"; return false; }
            return true;
        }

        Context.AddEntity(new DimDiameterEntity(_circle.Center, _circle.Radius, point,
            Context.Color, Context.Layer), "Диаметральный размер");
        _circle = null;
        IsFinished = true;
        LastMessage = "Диаметральный размер добавлен";
        return true;
    }

    public override void OnCancel()
    {
        _circle = null;
        base.OnCancel();
    }
}

/// <summary>Угловой размер: вершина, точка на первом луче, точка на втором луче.</summary>
public class DimAngularCommand : InteractiveCommand
{
    public DimAngularCommand(CommandContext ctx) : base(ctx, "DIMANGULAR") { }

    public override string Prompt => _points.Count switch
    {
        0 => "DIMANGULAR: укажите вершину угла",
        1 => "DIMANGULAR: укажите точку на первом луче",
        _ => "DIMANGULAR: укажите точку на втором луче"
    };

    public override bool OnPoint(Point2D point)
    {
        _points.Add(point);
        if (_points.Count < 3) return true;

        var vertex = _points[0];
        var p1 = _points[1];
        var p2 = _points[2];
        // Выноска — середина дуги между лучами, чуть дальше точек лучей.
        double r = Math.Min(vertex.DistanceTo(p1), vertex.DistanceTo(p2));
        if (r < 1e-6) r = 10;
        var mid = new Point2D((p1.X + p2.X) * 0.5, (p1.Y + p2.Y) * 0.5);
        double dx = mid.X - vertex.X, dy = mid.Y - vertex.Y;
        double len = Math.Sqrt(dx * dx + dy * dy);
        var label = len < 1e-9
            ? new Point2D(vertex.X + r * 0.5, vertex.Y + r * 0.5)
            : new Point2D(vertex.X + dx / len * r * 0.6, vertex.Y + dy / len * r * 0.6);

        Context.AddEntity(new DimAngularEntity(vertex, p1, p2, label,
            Context.Color, Context.Layer), "Угловой размер");
        _points.Clear();
        IsFinished = true;
        LastMessage = "Угловой размер добавлен";
        return true;
    }
}

/// <summary>
/// Скругление двух линий: первая линия, вторая линия, точка радиуса
/// (радиус = расстояние от точки до угла пересечения линий).
/// </summary>
public class FilletCommand : InteractiveCommand
{
    private LineEntity? _line1;
    private LineEntity? _line2;

    public FilletCommand(CommandContext ctx) : base(ctx, "FILLET") { }

    public override string Prompt => _line1 == null
        ? "FILLET: выберите первую линию"
        : _line2 == null
            ? "FILLET: выберите вторую линию"
            : "FILLET: укажите точку радиуса";

    public override bool OnPoint(Point2D point)
    {
        if (_line1 == null)
        {
            _line1 = Context.HitTest?.Invoke(point) as LineEntity;
            if (_line1 == null) { LastMessage = "FILLET: первая линия не найдена"; return false; }
            return true;
        }
        if (_line2 == null)
        {
            _line2 = Context.HitTest?.Invoke(point) as LineEntity;
            if (_line2 == null) { LastMessage = "FILLET: вторая линия не найдена"; return false; }
            return true;
        }

        double radius = 10.0;
        if (CadGeometry.TryLineIntersectionInfinite(_line1, _line2, out var corner))
            radius = Math.Max(1.0, point.DistanceTo(corner));
        var arc = CadGeometry.TryFilletLines(_line1, _line2, radius);
        if (arc != null)
        {
            Context.Execute(new AddEntityCommand(Context.Document, arc, "Скругление"));
            LastMessage = $"Скругление R={radius.ToString("F1", CultureInfo.InvariantCulture)}";
        }
        else
        {
            LastMessage = "Скругление не выполнено";
        }

        _line1 = null;
        _line2 = null;
        IsFinished = true;
        return arc != null;
    }

    public override void OnCancel()
    {
        _line1 = null;
        _line2 = null;
        base.OnCancel();
    }
}

/// <summary>
/// Растягивание (STRETCH): рамка (два угла), базовая точка и точка назначения.
/// Вершины сущностей внутри рамки сдвигаются на вектор, остальные остаются.
/// </summary>
public class StretchCommand : InteractiveCommand
{
    public StretchCommand(CommandContext ctx) : base(ctx, "STRETCH") { }

    public override string Prompt => _points.Count switch
    {
        0 => "STRETCH: укажите первый угол рамки",
        1 => "STRETCH: укажите второй угол рамки",
        2 => "STRETCH: укажите базовую точку",
        _ => "STRETCH: укажите точку назначения"
    };

    public override bool OnPoint(Point2D point)
    {
        _points.Add(point);
        if (_points.Count < 4) return true;

        var window = new CadBounds(
            Math.Min(_points[0].X, _points[1].X), Math.Min(_points[0].Y, _points[1].Y),
            Math.Max(_points[0].X, _points[1].X), Math.Max(_points[0].Y, _points[1].Y));
        var delta = new Point2D(_points[3].X - _points[2].X, _points[3].Y - _points[2].Y);

        int moved = Apply(window, delta);
        LastMessage = moved > 0
            ? $"Растянуто объектов: {moved}"
            : "STRETCH: в рамке нет вершин";
        _points.Clear();
        IsFinished = true;
        return moved > 0;
    }

    /// <summary>Сдвинуть вершины всех сущностей в рамке. Возвращает число изменённых.</summary>
    public int Apply(CadBounds window, Point2D delta)
    {
        var batch = new CompositeCommand(Context.Document, "Растянуть");
        int moved = 0;
        foreach (var entity in Context.Document.Entities.ToList())
        {
            bool changed = false;
            var command = new EditEntityCommand(Context.Document, entity,
                e => changed = CadGeometry.StretchEntity(e, window, delta), "Растянуть");
            if (changed)
            {
                batch.Add(command);
                moved++;
            }
        }
        if (moved > 0) Context.Execute(batch);
        return moved;
    }
}

/// <summary>
/// Прямоугольный массив (ARRAY): выделенные объекты копируются по сетке.
/// Параметры — четыре числа: строки, столбцы, шаг X, шаг Y (в командной строке
/// `ARRAY 2 3 50 0`). Объект-источник можно также указать кликом, если ничего
/// не выделено.
/// </summary>
public class ArrayCommand : InteractiveCommand
{
    private int _rows;
    private int _columns;
    private double _dx;
    private double _dy;
    private int _stage;

    public ArrayCommand(CommandContext ctx) : base(ctx, "ARRAY") { }

    public override bool AcceptsNumbers => true;

    public override string Prompt => _stage switch
    {
        0 => "ARRAY: число строк",
        1 => "ARRAY: число столбцов",
        2 => "ARRAY: шаг по X",
        _ => "ARRAY: шаг по Y"
    };

    public override bool OnPoint(Point2D point)
    {
        // Клик по объекту, когда ничего не выделено, выбирает источник массива.
        if (Context.Selected.Count > 0)
        {
            LastMessage = "ARRAY: введите число строк";
            return true;
        }
        var hit = Context.HitTest?.Invoke(point);
        if (hit == null) { LastMessage = "ARRAY: объект не найден"; return false; }
        hit.IsSelected = true;
        LastMessage = "ARRAY: введите число строк";
        return true;
    }

    public override bool OnNumber(double value)
    {
        switch (_stage)
        {
            case 0:
                if (value < 1 || value > 1000) { LastMessage = "ARRAY: число строк от 1 до 1000"; return false; }
                _rows = (int)Math.Round(value);
                _stage++;
                return true;
            case 1:
                if (value < 1 || value > 1000) { LastMessage = "ARRAY: число столбцов от 1 до 1000"; return false; }
                _columns = (int)Math.Round(value);
                _stage++;
                return true;
            case 2:
                _dx = value;
                _stage++;
                return true;
            default:
                _dy = value;
                _stage++;
                return Apply();
        }
    }

    /// <summary>Создать копии по сетке для выделенных объектов.</summary>
    public bool Apply()
    {
        var targets = Context.Selected;
        if (targets.Count == 0)
        {
            LastMessage = "Выделите объекты для массива";
            IsFinished = true;
            return false;
        }
        if (_rows < 1 || _columns < 1 || _rows * _columns <= 1)
        {
            LastMessage = "ARRAY: массив из одного элемента не создаётся";
            IsFinished = true;
            return false;
        }

        var batch = new CompositeCommand(Context.Document, "Массив");
        int added = 0;
        foreach (var entity in targets)
        {
            foreach (var copy in CadGeometry.ArrayEntity(entity, _rows, _columns, _dx, _dy))
            {
                batch.Add(new AddEntityCommand(Context.Document, copy, "Массив"));
                added++;
            }
        }
        Context.Execute(batch);
        LastMessage = $"Массив {_rows}×{_columns}: добавлено объектов {added}";
        IsFinished = true;
        return added > 0;
    }

    public override void OnCancel()
    {
        _stage = 0;
        _rows = 0;
        _columns = 0;
        _dx = 0;
        _dy = 0;
        base.OnCancel();
    }
}

/// <summary>
/// Круговой массив (POLARARRAY): выделенные объекты копируются вокруг центра на дуге.
/// Порядок: клик по объекту-источнику (если ничего не выделено) → клик центра →
/// число элементов → угол заполнения (град, по умолчанию 360).
/// </summary>
public class PolarArrayCommand : InteractiveCommand
{
    private Point2D _center;
    private bool _centerSet;
    private int _count;
    private double _fillAngle = 360.0;
    private int _stage;   // 0=ожидает центр, 1=ожидает число, 2=ожидает угол

    public PolarArrayCommand(CommandContext ctx) : base(ctx, "POLARARRAY") { }

    public override bool AcceptsNumbers => true;

    public override string Prompt => _stage switch
    {
        0 => Context.Selected.Count > 0
            ? "POLARARRAY: укажите центр массива"
            : "POLARARRAY: кликните объект-источник, затем центр",
        1 => "POLARARRAY: число элементов",
        _ => "POLARARRAY: угол заполнения (град, 360 — полный круг)"
    };

    public override bool OnPoint(Point2D point)
    {
        if (_stage != 0) return false;
        // Первый клик: если ничего не выделено — выбираем источник.
        if (Context.Selected.Count == 0)
        {
            var hit = Context.HitTest?.Invoke(point);
            if (hit == null) { LastMessage = "POLARARRAY: объект не найден"; return false; }
            hit.IsSelected = true;
            LastMessage = "POLARARRAY: укажите центр массива";
            return true;
        }
        _center = point;
        _centerSet = true;
        _stage = 1;
        return true;
    }

    public override bool OnNumber(double value)
    {
        if (!_centerSet) return false;
        if (_stage == 1)
        {
            if (value < 2 || value > 1000) { LastMessage = "POLARARRAY: число элементов от 2 до 1000"; return false; }
            _count = (int)Math.Round(value);
            _stage = 2;
            return true;
        }
        // _stage == 2: угол заполнения.
        if (value <= 0 || value > 360) { LastMessage = "POLARARRAY: угол от 0 до 360 градусов"; return false; }
        _fillAngle = value;
        return Apply();
    }

    private bool Apply()
    {
        var targets = Context.Selected.ToList();
        if (targets.Count == 0) { LastMessage = "Выделите объекты для массива"; IsFinished = true; return false; }

        var batch = new CompositeCommand(Context.Document, "Круговой массив");
        int added = 0;
        foreach (var entity in targets)
        {
            foreach (var copy in CadGeometry.ArrayPolar(entity, _center, _count, _fillAngle))
            {
                batch.Add(new AddEntityCommand(Context.Document, copy, "Круговой массив"));
                added++;
            }
        }
        Context.Execute(batch);
        LastMessage = $"Круговой массив {_count} эл. ({_fillAngle:0.#}°): добавлено {added}";
        IsFinished = true;
        return added > 0;
    }

    public override void OnCancel()
    {
        _centerSet = false;
        _count = 0;
        _fillAngle = 360.0;
        _stage = 0;
        base.OnCancel();
    }
}

/// <summary>
/// Массив по траектории (PATHARRAY): выделенные объекты копируются вдоль ломаной
/// (полилинии), равномерно, с поворотом по касательной.
/// Порядок: клик по объекту-источнику (если ничего не выделено) → клик по полилинии-пути →
/// число копий.
/// </summary>
public class PathArrayCommand : InteractiveCommand
{
    private PolylineEntity? _path;
    private int _count;

    public PathArrayCommand(CommandContext ctx) : base(ctx, "PATHARRAY") { }

    public override bool AcceptsNumbers => true;

    public override string Prompt => _path == null
        ? (Context.Selected.Count > 0
            ? "PATHARRAY: кликните полилинию-путь"
            : "PATHARRAY: кликните объект-источник, затем полилинию-путь")
        : "PATHARRAY: число копий";

    public override bool OnPoint(Point2D point)
    {
        if (_path != null) return false;
        // Первый клик: если ничего не выделено — выбираем источник.
        if (Context.Selected.Count == 0)
        {
            var hit = Context.HitTest?.Invoke(point);
            if (hit == null) { LastMessage = "PATHARRAY: объект не найден"; return false; }
            hit.IsSelected = true;
            LastMessage = "PATHARRAY: кликните полилинию-путь";
            return true;
        }
        // Второй клик: путь — это полилиния.
        var hitPath = Context.HitTest?.Invoke(point);
        if (hitPath is not PolylineEntity poly || poly.Points.Count < 2)
        {
            LastMessage = "PATHARRAY: путь должен быть полилинией (минимум 2 точки)";
            return false;
        }
        _path = poly;
        return true;
    }

    public override bool OnNumber(double value)
    {
        if (_path == null) return false;
        if (value < 1 || value > 1000) { LastMessage = "PATHARRAY: число копий от 1 до 1000"; return false; }
        _count = (int)Math.Round(value);

        var targets = Context.Selected.ToList();
        if (targets.Count == 0) { LastMessage = "Выделите объекты для массива"; IsFinished = true; return false; }

        var batch = new CompositeCommand(Context.Document, "Массив по траектории");
        int added = 0;
        foreach (var entity in targets)
        {
            foreach (var copy in CadGeometry.ArrayAlongPath(entity, _path.Points, _count))
            {
                batch.Add(new AddEntityCommand(Context.Document, copy, "Массив по траектории"));
                added++;
            }
        }
        Context.Execute(batch);
        LastMessage = $"Массив по траектории: {_count} копий, добавлено {added}";
        IsFinished = true;
        return added > 0;
    }

    public override void OnCancel()
    {
        _path = null;
        _count = 0;
        base.OnCancel();
    }
}

/// <summary>
/// Редактирование полилинии (PEDIT/PE), полный набор:
/// — JOIN: собрать отрезки в одну ломаную (Enter при выбранных отрезках);
/// — CLOSE: замкнуть/разомкнуть полилинию (Enter при выбранной полилинии);
/// — WIDTH: задать ширину полилинии (число при выбранной полилинии);
/// — вершина: клик по вершине выбранной полилинии, затем число — дуга
///   сегмента (bulge), Enter — удалить вершину.
/// Объекты выбираются кликом или берутся из выделения; Enter применяет действие.
/// </summary>
public class PeditCommand : InteractiveCommand
{
    private readonly List<LineEntity> _lines = new();
    private readonly List<PolylineEntity> _polys = new();
    private double _tolerance = 1e-6;
    private PolylineEntity? _vertexPoly;
    private int _vertexIndex = -1;

    public PeditCommand(CommandContext ctx) : base(ctx, "PEDIT") { }

    public override bool AcceptsNumbers => true;

    public override string Prompt =>
        _vertexPoly != null && _vertexIndex >= 0
            ? $"PEDIT: вершина {_vertexIndex}; число — дуга сегмента (bulge), Enter — удалить вершину"
            : (_lines.Count, _polys.Count) switch
            {
                (0, 0) => "PEDIT: отрезки (Enter — объединить) или полилиния (Enter — замкнуть, число — ширина)",
                _ => $"PEDIT: отрезков {_lines.Count}, полилиний {_polys.Count}; Enter — объединить/замкнуть, число — ширина"
            };

    /// <summary>Допуск совпадения концов отрезков.</summary>
    public double Tolerance
    {
        get => _tolerance;
        set => _tolerance = value > 0 ? value : 1e-6;
    }

    /// <summary>Допуск клика по вершине полилинии, мм.</summary>
    public double VertexTolerance { get; set; } = 10.0;

    public override bool OnPoint(Point2D point)
    {
        // Точка попадает и в Points — по ним UI решает, что команда идёт.
        _points.Add(point);
        var hit = Context.HitTest?.Invoke(point);
        if (hit is LineEntity line)
        {
            if (!_lines.Contains(line)) _lines.Add(line);
            LastMessage = $"PEDIT: отрезков {_lines.Count}";
            return true;   // команда продолжается
        }
        if (hit is PolylineEntity poly)
        {
            // Клик по вершине уже выбранной полилинии выбирает вершину:
            // дальше число задаёт дугу сегмента, Enter — удаляет вершину.
            if ((_polys.Contains(poly) || Context.Selected.Contains(poly)) &&
                TrySelectVertex(poly, point))
                return true;
            if (!_polys.Contains(poly)) _polys.Add(poly);
            LastMessage = $"PEDIT: полилиний {_polys.Count}";
            return true;
        }
        LastMessage = "PEDIT: нужен отрезок или полилиния";
        return true;
    }

    /// <summary>Выбрать вершину полилинии, если клик попал рядом с ней.</summary>
    private bool TrySelectVertex(PolylineEntity poly, Point2D point)
    {
        int best = -1;
        double bestDist = VertexTolerance;
        for (int i = 0; i < poly.Points.Count; i++)
        {
            double d = point.DistanceTo(poly.Points[i]);
            if (d <= bestDist) { bestDist = d; best = i; }
        }
        if (best < 0) return false;
        _vertexPoly = poly;
        _vertexIndex = best;
        LastMessage = $"PEDIT: вершина {best} (всего точек {poly.Points.Count}); число — дуга, Enter — удалить";
        return true;
    }

    /// <summary>WIDTH: задать ширину выбранным полилиниям. Выбранная вершина — дуга сегмента.</summary>
    public override bool OnNumber(double value)
    {
        // Выбрана вершина — число задаёт выпуклость сегмента от неё к следующей
        // точке (0 — выпрямить, 1 — полуокружность против часовой).
        if (_vertexPoly != null && _vertexIndex >= 0)
        {
            var poly = _vertexPoly;
            int index = _vertexIndex;
            var batch = new CompositeCommand(Context.Document, "Дуга полилинии");
            batch.Add(new EditEntityCommand(Context.Document, poly,
                e => ((PolylineEntity)e).SetBulge(index, value), "PEDIT: дуга"));
            Context.Execute(batch);
            double angleDeg = 4.0 * Math.Atan(value) * 180.0 / Math.PI;
            LastMessage = Math.Abs(value) < 1e-12
                ? "PEDIT: сегмент выпрямлен"
                : $"PEDIT: дуга bulge={value:0.####} (угол {angleDeg:0.#}°)";
            IsFinished = true;
            return true;
        }

        var polys = _polys.Count > 0
            ? _polys.ToList()
            : Context.Selected.OfType<PolylineEntity>().ToList();
        if (polys.Count == 0) { LastMessage = "PEDIT: ширина — выберите полилинию"; return false; }
        if (value < 0) { LastMessage = "PEDIT: ширина >= 0"; return false; }

        var batch = new CompositeCommand(Context.Document, "Ширина полилинии");
        foreach (var poly in polys)
            batch.Add(new EditEntityCommand(Context.Document, poly,
                e => ((PolylineEntity)e).Width = value, "PEDIT: ширина"));
        Context.Execute(batch);
        LastMessage = $"PEDIT: ширина {value:0.##} мм";
        IsFinished = true;
        return true;
    }

    public override bool OnEnter()
    {
        // Вершина выбрана — Enter удаляет её: смежные сегменты сливаются в один прямой.
        if (_vertexPoly != null && _vertexIndex >= 0)
        {
            var poly = _vertexPoly;
            int index = _vertexIndex;
            _vertexPoly = null;
            _vertexIndex = -1;
            int minPoints = poly.IsClosed ? 3 : 2;
            if (poly.Points.Count - 1 < minPoints)
            {
                LastMessage = $"PEDIT: удалить вершину нельзя — останется {poly.Points.Count - 1} точек";
                IsFinished = true;
                return false;
            }
            var batch = new CompositeCommand(Context.Document, "Удалить вершину");
            batch.Add(new EditEntityCommand(Context.Document, poly,
                e => ((PolylineEntity)e).RemoveVertex(index), "PEDIT: удалить вершину"));
            Context.Execute(batch);
            LastMessage = $"PEDIT: вершина удалена (осталось точек {poly.Points.Count - 1})";
            IsFinished = true;
            return true;
        }

        // Если ничего не выбирали кликом — берём выделенные объекты.
        if (_lines.Count == 0)
            foreach (var entity in Context.Selected)
                if (entity is LineEntity line) _lines.Add(line);
        if (_polys.Count == 0)
            foreach (var entity in Context.Selected)
                if (entity is PolylineEntity poly) _polys.Add(poly);

        // JOIN: отрезки → полилиния.
        if (_lines.Count >= 2)
        {
            if (!CadGeometry.TryJoinLines(_lines, _tolerance, out var polyline) || polyline == null)
            {
                LastMessage = "PEDIT: отрезки не образуют одну ломаную";
                IsFinished = true;
                return false;
            }

            var batch = new CompositeCommand(Context.Document, "Объединить в полилинию");
            foreach (var line in _lines)
                batch.Add(new RemoveEntityCommand(Context.Document, line, "PEDIT: убрать отрезок"));
            batch.Add(new AddEntityCommand(Context.Document, polyline, "PEDIT: полилиния"));
            Context.Execute(batch);
            _points.Clear();

            LastMessage = $"Полилиния: точек {polyline.Points.Count}" + (polyline.IsClosed ? ", замкнута" : "");
            IsFinished = true;
            return true;
        }

        // CLOSE: замкнуть/разомкнуть выбранные полилинии.
        if (_polys.Count >= 1)
        {
            var batch = new CompositeCommand(Context.Document, "Замкнуть полилинию");
            foreach (var poly in _polys)
                batch.Add(new EditEntityCommand(Context.Document, poly,
                    e => ((PolylineEntity)e).IsClosed = !((PolylineEntity)e).IsClosed, "PEDIT: замкнуть"));
            Context.Execute(batch);
            // После Execute IsClosed уже перевёрнут — состояние новой полилинии первой.
            LastMessage = _polys[0].IsClosed ? "PEDIT: полилиния замкнута" : "PEDIT: полилиния разомкнута";
            IsFinished = true;
            return true;
        }

        LastMessage = "PEDIT: выберите минимум два отрезка или полилинию";
        IsFinished = true;
        return false;
    }

    public override void OnCancel()
    {
        _lines.Clear();
        _polys.Clear();
        _vertexPoly = null;
        _vertexIndex = -1;
        base.OnCancel();
    }
}

/// <summary>
/// Фаска (CHAMFER): первая линия, вторая линия, точка отступа от угла.
/// Обе линии укорачиваются, между ними появляется отрезок фаски.
/// </summary>
public class ChamferCommand : InteractiveCommand
{
    private LineEntity? _line1;
    private LineEntity? _line2;

    public ChamferCommand(CommandContext ctx) : base(ctx, "CHAMFER") { }

    public override string Prompt => _line1 == null
        ? "CHAMFER: выберите первую линию"
        : _line2 == null
            ? "CHAMFER: выберите вторую линию"
            : "CHAMFER: укажите точку отступа от угла";

    public override bool OnPoint(Point2D point)
    {
        if (_line1 == null)
        {
            _line1 = Context.HitTest?.Invoke(point) as LineEntity;
            if (_line1 == null) { LastMessage = "CHAMFER: первая линия не найдена"; return false; }
            return true;
        }
        if (_line2 == null)
        {
            _line2 = Context.HitTest?.Invoke(point) as LineEntity;
            if (_line2 == null) { LastMessage = "CHAMFER: вторая линия не найдена"; return false; }
            return true;
        }

        double distance = 10.0;
        if (CadGeometry.TryLineIntersectionInfinite(_line1, _line2, out var corner))
            distance = Math.Max(1.0, point.DistanceTo(corner));

        if (CadGeometry.TryChamferLines(_line1, _line2, distance,
                out var trim1, out var trim2, out var chamfer)
            && trim1 != null && trim2 != null && chamfer != null)
        {
            var batch = new CompositeCommand(Context.Document, "Фаска");
            batch.Add(new ReplaceEntityCommand(Context.Document, _line1, trim1, "Фаска: линия 1"));
            batch.Add(new ReplaceEntityCommand(Context.Document, _line2, trim2, "Фаска: линия 2"));
            batch.Add(new AddEntityCommand(Context.Document, chamfer, "Фаска"));
            Context.Execute(batch);
            LastMessage = $"Фаска {distance.ToString("F1", CultureInfo.InvariantCulture)}";
        }
        else
        {
            LastMessage = "Фаска не выполнена";
        }

        _line1 = null;
        _line2 = null;
        IsFinished = true;
        return chamfer != null;
    }

    public override void OnCancel()
    {
        _line1 = null;
        _line2 = null;
        base.OnCancel();
    }
}

/// <summary>
/// Разбор точек в командной строке: `0,0 100,0` или `0 0 100 0`.
/// Точка — пара чисел; разделители: пробел, запятая, точка с запятой.
/// </summary>
public static class CommandPoints
{
    /// <summary>Разобрать строку в список точек. Нечётное число чисел → null.</summary>
    public static List<Point2D>? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new List<Point2D>();

        var tokens = text
            .Split(new[] { ',', ';', '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim())
            .ToList();

        var numbers = new List<double>();
        foreach (var token in tokens)
        {
            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                return null;
            numbers.Add(value);
        }
        if (numbers.Count == 0 || numbers.Count % 2 != 0) return null;

        var points = new List<Point2D>(numbers.Count / 2);
        for (int i = 0; i < numbers.Count; i += 2)
            points.Add(new Point2D(numbers[i], numbers[i + 1]));
        return points;
    }

    /// <summary>Разобрать одно число.</summary>
    public static bool TryNumber(string? text, out double value) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    /// <summary>
    /// Разобрать строку чисел для команд, которые не работают с точками
    /// (ARRAY: `2 3 50 0`). Пустая строка → пустой список; любое нечисловое
    /// слово → null.
    /// </summary>
    public static List<double>? ParseNumbers(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new List<double>();

        var tokens = text
            .Replace(',', '.')
            .Split(new[] { ';', '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim())
            .ToList();

        var numbers = new List<double>();
        foreach (var token in tokens)
        {
            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                return null;
            numbers.Add(value);
        }
        return numbers;
    }
}