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
        if (selected.Count == 0) return false;
        var batch = new CompositeCommand(Context.Document, "Перемещение");
        foreach (var entity in selected)
            batch.Add(new EditEntityCommand(Context.Document, entity,
                e => CadGeometry.MoveEntity(e, delta), "Переместить"));
        Context.Execute(batch);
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
        if (selected.Count == 0) return false;
        var batch = new CompositeCommand(Context.Document, "Копирование");
        foreach (var entity in selected)
        {
            var copy = CadGeometry.CloneEntity(entity, delta);
            if (copy != null) batch.Add(new AddEntityCommand(Context.Document, copy, "Копия"));
        }
        if (batch.Commands.Count == 0) return false;
        Context.Execute(batch);
        return true;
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
}