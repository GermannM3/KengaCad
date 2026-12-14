using System;
using System.Collections.Generic;
using System.Text;

namespace KengaCAD;

/// <summary>Точка самопересечения контура: где именно отрезки скрещиваются.</summary>
public sealed class ContourSelfIntersection
{
    /// <summary>Номер первого сегмента (0-based).</summary>
    public int SegmentA { get; init; }

    /// <summary>Номер второго сегмента (0-based).</summary>
    public int SegmentB { get; init; }

    public double X { get; init; }
    public double Y { get; init; }

    public override string ToString() => $"сегменты {SegmentA}×{SegmentB} @ ({X:0.##}, {Y:0.##})";
}

/// <summary>
/// Инженерный отчёт по контуру чертежа — до построения программы и экспорта на контроллер.
///
/// Зачем: валидация (<see cref="ProgramValidator"/>) смотрит уже готовую программу в мировых
/// координатах робота и ловит reach/коллизии, но она молчит, пока программа не собрана. А
/// геометрия самого контура проверяется заранее и не зависит от того, где стоит робот:
/// самопересечения («ножницы» — инструмент врежется в уже обработанный участок), разрывы
/// между примитивами (робот прыгнет вместо обхода), нулевые отрезки (MOVE.L теряет направление
/// и контроллер встаёт в тревогу), габарит (влезает ли деталь в рабочую зону). Эти дефекты
/// видны на чертеже и должны называться сразу, а не всплывать на пульте цеха.
///
/// Что здесь сознательно НЕ проверяется: достижимость TCP. Точки контура живут в системе
/// координат чертежа, а не мира робота, и «радиус от (0,0)» ничего не говорит о reach.
/// Дистанцию до контроллера считает <see cref="ProgramValidator"/> по мировым точкам программы.
/// </summary>
public sealed class ContourReport
{
    /// <summary>
    /// Порог числа сегментов, при котором ещё выполняется поиск самопересечений. Проверка
    /// квадратичная: на контуре из 10 000 сегментов это ~50 млн итераций и видимая в UI
    /// задержка. Выше порога дефект не «не значим», а «не проверен» — и об этом говорится прямо.
    /// </summary>
    public const int SelfCheckSegmentLimit = 4000;

    /// <summary>Точек в контуре (включая дубль замыкающей).</summary>
    public int PointCount { get; private init; }

    /// <summary>Невырожденных отрезков, по которым идёт инструмент.</summary>
    public int SegmentCount { get; private init; }

    /// <summary>Контур замкнут (конец совпадает с началом).</summary>
    public bool Closed { get; private init; }

    /// <summary>Длина пути по контуру, мм.</summary>
    public double PerimeterMm { get; private init; }

    /// <summary>Знаковая площадь по шнурованию, мм². Для разомкнутого контура = 0.</summary>
    public double SignedAreaMm2 { get; private init; }

    /// <summary>Площадь контура без знака, мм².</summary>
    public double AreaMm2 => Math.Abs(SignedAreaMm2);

    /// <summary>Габарит по X чертежа, мм.</summary>
    public double WidthMm { get; private init; }

    /// <summary>Габарит по Y чертежа, мм.</summary>
    public double HeightMm { get; private init; }

    /// <summary>Самый длинный отрезок, мм.</summary>
    public double MaxSegmentMm { get; private init; }

    /// <summary>Самый короткий ненулевой отрезок, мм.</summary>
    public double MinSegmentMm { get; private init; }

    /// <summary>Отрезков нулевой длины: инструмент в них теряет направление.</summary>
    public int ZeroLengthSegments { get; private init; }

    /// <summary>Найденные самопересечения (пусто, если проверка не выполнялась).</summary>
    public IReadOnlyList<ContourSelfIntersection> SelfIntersections { get; private init; }
        = Array.Empty<ContourSelfIntersection>();

    /// <summary>Зазоры между примитивами обводки.</summary>
    public IReadOnlyList<ContourGap> Gaps { get; private init; } = Array.Empty<ContourGap>();

    /// <summary>Проверялись ли самопересечения (ложь — контур крупнее <see cref="SelfCheckSegmentLimit"/>).</summary>
    public bool SelfCheckPerformed { get; private init; }

    /// <summary>Замечания по контуру. Пусто — геометрия чистая.</summary>
    public IReadOnlyList<string> Warnings { get; private init; } = Array.Empty<string>();

    /// <summary>Одна строка для журнала и статус-строки.</summary>
    public string Summary { get; private init; } = "";

    /// <summary>
    /// Собрать отчёт.
    /// </summary>
    /// <param name="points">Точки контура в координатах чертежа/рабочей плоскости.</param>
    /// <param name="gaps">
    /// Зазоры между примитивами обводки — см. <see cref="ContourToolpath.PrimitiveGaps"/>.
    /// По длине отрезков разрыв не определяется: линия чертежа в 1000 мм остаётся одним
    /// отрезком при любом шаге дискретизации, и сравнивать её длину с шагом бессмысленно.
    /// </param>
    public static ContourReport Build(
        IReadOnlyList<TrajectoryPoint>? points,
        IReadOnlyList<ContourGap>? gaps = null)
    {
        var warnings = new List<string>();
        if (points == null || points.Count == 0)
        {
            warnings.Add("Контур пуст.");
            return new ContourReport
            {
                Summary = "Контур пуст.",
                Warnings = warnings
            };
        }

        bool closed = ContourOffset.IsClosed(points);
        int n = points.Count;

        // Сегменты: последовательные отрезки. Отдельный «замыкающий» отрезок не добавляется:
        // замкнутость по <see cref="ContourOffset.IsClosed"/> означает, что последняя точка уже
        // совпадает с первой, и такой отрезок всегда нулевой. Зато первый и последний отрезки
        // сходятся в стартовой вершине, и ниже эта пара исключается из поиска самопересечений.
        var segA = new List<double>(n);
        var segB = new List<double>(n);
        double perimeter = 0;
        double maxSeg = 0, minSeg = double.MaxValue;
        int zero = 0;
        int count = 0;

        void AddSegment(double x1, double y1, double x2, double y2)
        {
            double dx = x2 - x1, dy = y2 - y1;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len <= 1e-9)
            {
                zero++;
                return;
            }
            segA.Add(x1); segB.Add(y1);
            segA.Add(x2); segB.Add(y2);
            count++;
            perimeter += len;
            if (len > maxSeg) maxSeg = len;
            if (len < minSeg) minSeg = len;
        }

        for (int i = 0; i < n - 1; i++)
            AddSegment(points[i].X, points[i].Y, points[i + 1].X, points[i + 1].Y);

        double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
        for (int i = 0; i < n; i++)
        {
            if (points[i].X < minX) minX = points[i].X;
            if (points[i].X > maxX) maxX = points[i].X;
            if (points[i].Y < minY) minY = points[i].Y;
            if (points[i].Y > maxY) maxY = points[i].Y;
        }

        double signedArea = closed ? ContourOffset.SignedAreaMm2(points) : 0.0;

        // Разрывы обводки: конец одного примитива не сходится с началом следующего.
        if (gaps != null && gaps.Count > 0)
        {
            double worst = 0;
            foreach (var g in gaps)
                if (g.LengthMm > worst) worst = g.LengthMm;
            warnings.Add(
                $"Разрывов обводки: {gaps.Count} (максимум {worst:0.##} мм, первое {gaps[0]}) — " +
                "примитивы не соединены, инструмент пойдёт по хорде и срежет угол детали.");
        }

        if (zero > 0)
            warnings.Add(
                $"Нулевых отрезков: {zero} — совпадающие точки, MOVE.L в них теряет направление " +
                "и контроллер выдаёт ошибку.");

        // Самопересечения: ищем пары несоседних отрезков, у которых есть общая точка.
        List<ContourSelfIntersection> crossings = new();
        bool performSelfCheck = count <= SelfCheckSegmentLimit;
        if (count >= 4)
        {
            if (!performSelfCheck)
            {
                warnings.Add(
                    $"Самопересечения не проверялись: сегментов {count} (лимит {SelfCheckSegmentLimit}). " +
                    "Уменьшите контур или увеличьте шаг дискретизации.");
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    for (int j = i + 1; j < count; j++)
                    {
                        // Соседние отрезки сходятся в общей вершине — это не дефект.
                        if (j == i + 1) continue;
                        // Кольцо замыкается в стартовой вершине: первый и последний отрезки
                        // тоже «соседи», хотя по индексам далёкие.
                        if (closed && i == 0 && j == count - 1) continue;

                        if (TryIntersect(
                                segA[i * 2], segB[i * 2], segA[i * 2 + 1], segB[i * 2 + 1],
                                segA[j * 2], segB[j * 2], segA[j * 2 + 1], segB[j * 2 + 1],
                                out double px, out double py))
                        {
                            crossings.Add(new ContourSelfIntersection
                            {
                                SegmentA = i,
                                SegmentB = j,
                                X = px,
                                Y = py
                            });
                        }
                    }
                }

                if (crossings.Count > 0)
                    warnings.Add(
                        $"Самопересечений контура: {crossings.Count} — инструмент врежется в уже " +
                        $"обработанный участок. Первое: {crossings[0]}.");
            }
        }

        var sb = new StringBuilder();
        sb.Append($"Контур: {n} точек, {count} отрезков, {(closed ? "замкнут" : "разомкнут")}");
        if (signedArea != 0)
            sb.Append($", площадь {Math.Abs(signedArea):0.#} мм²");
        sb.Append($", габарит {maxX - minX:0.#}×{maxY - minY:0.#} мм");
        sb.Append($", путь {perimeter:0.#} мм");

        return new ContourReport
        {
            PointCount = n,
            SegmentCount = count,
            Closed = closed,
            PerimeterMm = perimeter,
            SignedAreaMm2 = signedArea,
            WidthMm = maxX - minX,
            HeightMm = maxY - minY,
            MaxSegmentMm = maxSeg,
            MinSegmentMm = minSeg == double.MaxValue ? 0 : minSeg,
            ZeroLengthSegments = zero,
            SelfIntersections = crossings,
            Gaps = gaps == null ? Array.Empty<ContourGap>() : (IReadOnlyList<ContourGap>)gaps,
            SelfCheckPerformed = performSelfCheck,
            Warnings = warnings,
            Summary = sb.ToString()
        };
    }

    /// <summary>
    /// Пересечение двух отрезков. Коллинеарные и со касающимися концов случаи отбрасываются:
    /// контур обычно собран из примитивов, стыкующихся конец в конец, и «касание» — не дефект,
    /// а обычная стыковка. Считаем только настоящее скрещивание внутри отрезков.
    /// </summary>
    private static bool TryIntersect(
        double x1, double y1, double x2, double y2,
        double x3, double y3, double x4, double y4,
        out double px, out double py)
    {
        px = py = 0;
        double r_x = x2 - x1, r_y = y2 - y1;
        double s_x = x4 - x3, s_y = y4 - y3;
        double denom = r_x * s_y - r_y * s_x;
        if (Math.Abs(denom) < 1e-12) return false; // параллельно или коллинеарно

        double qpx = x3 - x1, qpy = y3 - y1;
        double t = (qpx * s_y - qpy * s_x) / denom;
        double u = (qpx * r_y - qpy * r_x) / denom;
        if (t < 0 || t > 1 || u < 0 || u > 1) return false;

        px = x1 + t * r_x;
        py = y1 + t * r_y;
        return true;
    }
}