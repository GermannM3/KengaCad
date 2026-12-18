namespace KengaCAD;

/// <summary>
/// Не прерывистое движение в точках траектории — «зона сглаживания» контроллера.
///
/// У всех брендов это одна и та же идея: робот не обязан останавливаться в каждой
/// точке, он срезает угол в зоне заданного радиуса. Различается только имя и единицы:
///   Yaskawa INFORM  CNTn     — процент (0..100) от расстояния между точками
///   KUKA KRL         C_DIS   — зона в мм
///   ABB RAPID        zone / Z0..Z50, fine
///   Fanuc TP         CNTn    — процент
///   UR Script        speed/blend radius
///
/// Тип нужен, чтобы правило «когда ставить FINE, а когда зону» жило в одном месте
/// и проверялось тестом, а не расползалось по пяти постпроцессорам.
/// </summary>
public enum BlendMode
{
    /// <summary>Точная остановка в точке. Для сварки, старта/конца контура, обхода препятствий.</summary>
    Exact,

    /// <summary>Сглаживание в процентах от расстояния до следующей точки (Yaskawa, Fanuc).</summary>
    Percent
}

/// <summary>
/// Правило непрерывного пути для одной точки программы.
///
/// Логика намеренно консервативная. Срезать угол можно там, где рез не меняет
/// геометрию детали; там, где он её портит, — обязаны останавливаться.
/// </summary>
public readonly struct BlendDecision
{
    /// <summary>Режим для точки.</summary>
    public BlendMode Mode { get; }

    /// <summary>Число для диалекта: процент CNTn, либо 0 для точной остановки.</summary>
    public double Value { get; }

    private BlendDecision(BlendMode mode, double value)
    {
        Mode = mode;
        Value = value;
    }

    /// <summary>Точная остановка (FINE / C_DIS без зоны / z0).</summary>
    public static BlendDecision Exact() => new(BlendMode.Exact, 0);

    /// <summary>Сглаживание на <paramref name="percent"/> процентов, с зажимом в 0..100.</summary>
    public static BlendDecision Percent(double percent)
        => new(BlendMode.Percent, percent < 0 ? 0 : percent > 100 ? 100 : percent);

    /// <summary>
    /// Значение для диалекта, использующего проценты. Для Exact возвращает 0 —
    /// вызывающий код по <see cref="Mode"/> решает, печатать FINE или CNT0.
    /// </summary>
    public double PercentOrZero => Value;

    public bool IsExact => Mode == BlendMode.Exact;
}

/// <summary>
/// Расстановка зон сглаживания по списку точек контура.
///
/// Что режется, а что нет:
///   • первая точка — никогда. Это подход к контуру, от него начинают движение;
///   • последняя точка — никогда. Именно на ней заканчивается рез, сглаживание
///     уводило бы инструмент за край детали;
///   • точка перед сварочной/IO-командой — никогда. Сварка обязана начаться в точке;
///   • все промежуточные — по проценту из настройки оператора.
///
/// Отдельно: если между соседними точками нет места (расстояние меньше размера
/// зоны), сглаживание всё равно недопустимо — контроллер либо проигнорирует его,
/// либо выдаст ошибку на пуске. Это на стороне геометрии, а не постпроцессора.
/// </summary>
public static class PathBlending
{
    /// <summary>Процент сглаживания по умолчанию — умеренный, для контурной резки.</summary>
    public const double DefaultPercent = 20;

    /// <summary>
    /// Распределяет зоны по точкам.
    /// </summary>
    /// <param name="pointCount">Число точек траектории.</param>
    /// <param name="percent">Процент сглаживания; 0 означает «везде точно».</param>
    /// <param name="exactPoints">
    /// Индексы точек, которые обязаны быть точными (сварка, обход, ручной ввод оператора).
    /// </param>
    public static BlendDecision[] ForContour(int pointCount, double percent = DefaultPercent,
        IEnumerable<int>? exactPoints = null)
    {
        var result = new BlendDecision[Math.Max(0, pointCount)];
        if (pointCount <= 0) return result;

        var forced = new HashSet<int>(exactPoints ?? Array.Empty<int>());
        bool smooth = percent > 0 && pointCount > 2;

        for (int i = 0; i < pointCount; i++)
        {
            // Подход и конец реза — всегда точно.
            bool isEnds = i == 0 || i == pointCount - 1;
            if (isEnds || forced.Contains(i) || !smooth)
            {
                result[i] = BlendDecision.Exact();
                continue;
            }
            result[i] = BlendDecision.Percent(percent);
        }

        return result;
    }

    /// <summary>
    /// Снимает зоны с точек, которые не должны сглаживаться: любые точки, попавшие
    /// в <paramref name="exactPoints"/>, и точки рядом с ними.
    ///
    /// Соседние точки тоже точные намеренно: если сварка идёт по точке i, то и точка i+1
    /// задаёт место, где дуга обязана быть законченной.
    /// </summary>
    public static void ForceExact(BlendDecision[] decisions, IEnumerable<int> exactPoints)
    {
        if (decisions == null || decisions.Length == 0) return;
        foreach (int i in exactPoints)
        {
            if (i >= 0 && i < decisions.Length) decisions[i] = BlendDecision.Exact();
            if (i + 1 >= 0 && i + 1 < decisions.Length) decisions[i + 1] = BlendDecision.Exact();
        }
    }
}
