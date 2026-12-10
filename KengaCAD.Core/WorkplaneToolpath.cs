using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KengaCAD;

/// <summary>Плоскость мира, на которую ложится 2D-чертёж.</summary>
public enum WorkPlane
{
    /// <summary>Горизонтальная плита: чертёж в XY, нормаль +Z.</summary>
    XY,
    /// <summary>Вертикальная стена: чертёж в XZ, нормаль +Y.</summary>
    XZ,
    /// <summary>Боковая стена: чертёж в YZ, нормаль +X.</summary>
    YZ
}

/// <summary>Как ориентирован инструмент относительно чертежа.</summary>
public enum ToolAttitude
{
    /// <summary>Перпендикулярно чертежу, со стороны нормали (горелка смотрит на деталь).</summary>
    Perpendicular,
    /// <summary>Вдоль -Z мира, независимо от плоскости (классическая «сварочная» поза).</summary>
    Down,
    /// <summary>Ручные углы RPY, заданные оператором.</summary>
    Custom
}

/// <summary>
/// Настройка переноса 2D-чертежа в мир робота.
///
/// Зачем: чертёж из AutoCAD живёт в своих координатах, а робот работает в мире. Без
/// явного выбора плоскости и ориентации инструмента контур ложился в Z=0 с нулевой
/// ориентацией — то есть годился только для «рисования в воздухе» и не годился для
/// сварки плиты на столе или реза вертикальной стены.
/// </summary>
public sealed class WorkplaneSettings
{
    public WorkPlane Plane { get; set; } = WorkPlane.XY;

    /// <summary>Смещение чертежа вдоль нормали плоскости, мм (высота плиты, толщина стены).</summary>
    public double Offset { get; set; }

    public ToolAttitude Attitude { get; set; } = ToolAttitude.Perpendicular;

    /// <summary>Углы для <see cref="ToolAttitude.Custom"/>, градусы, конвенция ZYX (R = Rz·Ry·Rx).</summary>
    public double Rx { get; set; }
    public double Ry { get; set; }
    public double Rz { get; set; }
}

/// <summary>
/// Перенос плоского контура в мир робота: координаты, высота и ориентация инструмента.
///
/// Ориентация задаётся в конвенции ZYX, которую использует <c>RobotKinematics.RpyDegToRot3</c>:
/// R = Rz·Ry·Rx. Ось Z инструмента — третья колонка R, то есть направление «куда смотрит
/// горелка». Подобранные углы проверяются тестами по этой формуле, а не по памяти.
/// </summary>
public static class WorkplaneToolpath
{
    /// <summary>Единичная нормаль плоскости в мире.</summary>
    public static (double X, double Y, double Z) Normal(WorkPlane plane) => plane switch
    {
        WorkPlane.XY => (0, 0, 1),
        WorkPlane.XZ => (0, 1, 0),
        WorkPlane.YZ => (1, 0, 0),
        _ => (0, 0, 1)
    };

    /// <summary>
    /// Проекция точки чертежа (u,v) в мир. Проекция обязана сохранять правило руки:
    /// (ось u) × (ось v) = нормаль плоскости, иначе обход контура менялся бы на обратный
    /// и шов пошёл бы в другую сторону. Поэтому в XZ ось чертежа v идёт ВНИЗ по Z.
    /// </summary>
    public static (double X, double Y, double Z) WorldPoint(WorkPlane plane, double u, double v, double offset)
        => plane switch
        {
            WorkPlane.XY => (u, v, offset),
            // u → +X, v → -Z: (1,0,0)×(0,0,-1) = (0,1,0) = нормаль.
            WorkPlane.XZ => (u, offset, -v),
            // u → +Y, v → +Z: (0,1,0)×(0,0,1) = (1,0,0) = нормаль.
            WorkPlane.YZ => (offset, u, v),
            _ => (u, v, offset)
        };

    /// <summary>
    /// Углы инструмента (ZYX, градусы). Для Perpendicular ось Z инструмента направлена
    /// против нормали, то есть на деталь; для Down — вдоль -Z мира.
    /// </summary>
    public static (double Rx, double Ry, double Rz) ToolRpy(WorkPlane plane, ToolAttitude attitude,
        WorkplaneSettings? custom = null)
    {
        if (attitude == ToolAttitude.Custom && custom != null)
            return (custom.Rx, custom.Ry, custom.Rz);

        return attitude == ToolAttitude.Down
            // Rx=180: Z_tool = (0,0,-1), X_tool = (1,0,0).
            ? (180.0, 0.0, 0.0)
            : plane switch
            {
                // Rx=90: Z_tool = (0,-1,0) — против нормали +Y.
                WorkPlane.XZ => (90.0, 0.0, 0.0),
                // Ry=-90: Z_tool = (-1,0,0) — против нормали +X.
                WorkPlane.YZ => (0.0, -90.0, 0.0),
                // Стандарт: инструмент смотрит вниз на плиту.
                _ => (180.0, 0.0, 0.0)
            };
    }

    /// <summary>Ось Z инструмента в мире для заданной настройки (для отладки и проверок).</summary>
    public static (double X, double Y, double Z) ToolZAxis(WorkPlane plane, ToolAttitude attitude,
        WorkplaneSettings? custom = null)
    {
        var (rx, ry, rz) = ToolRpy(plane, attitude, custom);
        double a = rx * Math.PI / 180, b = ry * Math.PI / 180, c = rz * Math.PI / 180;
        double cx = Math.Cos(a), sx = Math.Sin(a);
        double cy = Math.Cos(b), sy = Math.Sin(b);
        double cz = Math.Cos(c), sz = Math.Sin(c);
        // Третья колонка R = Rz·Ry·Rx.
        return (cz * sy * cx + sz * sx, sz * sy * cx - cz * sx, cy * cx);
    }

    /// <summary>
    /// Траектория по контуру в мире робота. Плоские точки дискретизирует
    /// <see cref="ContourToolpath.Build"/>, затем каждая проецируется в мир и получает
    /// ориентацию инструмента.
    /// </summary>
    public static List<TrajectoryPoint> Build(
        IEnumerable<ContourPrimitive> primitives,
        double stepMm,
        WorkplaneSettings? settings = null)
    {
        settings ??= new WorkplaneSettings();
        var planar = ContourToolpath.Build(primitives, stepMm, z: 0, closeLoop: false);
        var (rx, ry, rz) = ToolRpy(settings.Plane, settings.Attitude, settings);

        var result = new List<TrajectoryPoint>(planar.Count);
        foreach (var p in planar)
        {
            var (x, y, z) = WorldPoint(settings.Plane, p.X, p.Y, settings.Offset);
            result.Add(TrajectoryPoint.FromXyz(x, y, z, rx, ry, rz));
        }
        return result;
    }
}

/// <summary>
/// Преобразование значений панели UI в настройки рабочей плоскости.
///
/// Держится в ядре намеренно: правила «какой пункт комбобокса какому значению соответствует»
/// и «как читать число, набранное в цеху» — это логика, а не разметка. В WPF-обёртке
/// остаются только вызовы и подстановка значений из контролов.
/// </summary>
public static class WorkplaneUiMapping
{
    /// <summary>Пункты комбобокса плоскости: 0 = XY, 1 = XZ, 2 = YZ.</summary>
    public static WorkPlane PlaneFromIndex(int? index) => index switch
    {
        1 => WorkPlane.XZ,
        2 => WorkPlane.YZ,
        _ => WorkPlane.XY
    };

    /// <summary>Пункты комбобокса ориентации: 0 = перпендикулярно, 1 = вниз, 2 = ручная RPY.</summary>
    public static ToolAttitude AttitudeFromIndex(int? index) => index switch
    {
        1 => ToolAttitude.Down,
        2 => ToolAttitude.Custom,
        _ => ToolAttitude.Perpendicular
    };

    /// <summary>
    /// Число из текстового поля. Принимается и точка, и запятая как десятичный разделитель:
    /// в цеху раскладка и локаль разные, а падать из-за «0,5» вместо «0.5» недопустимо.
    ///
    /// CULTURE-НЕЗАВИСИМО намеренно: CurrentCulture — глобальное состояние, и чтение его
    /// делало бы поведение полей по-разному в разных потоках и тестах. Разделитель
    /// нормализуется явно, поэтому «0,5» и «0.5» дают одно и то же число всегда.
    /// </summary>
    public static double NumberFromText(string? text, double fallback)
    {
        if (string.IsNullOrWhiteSpace(text)) return fallback;

        // Убираем пробелы (включая неразрывный) — их часто ставят как разделитель тысяч.
        string s = text.Trim().Replace('\u00A0', ' ').Replace(" ", "");

        // Запятая считается десятичным разделителем; при наличии и точки и запятой
        // точка трактуется как тысячи, запятая — как разделитель (европейский стиль).
        bool hasDot = s.Contains('.');
        bool hasComma = s.Contains(',');
        if (hasComma)
            s = hasDot ? s.Replace(".", "").Replace(',', '.') : s.Replace(',', '.');

        return double.TryParse(s, NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : fallback;
    }

    /// <summary>
    /// Шаг дискретизации контура, мм. Ноль и отрицательные значения недопустимы —
    /// при таком шаге дискретизация вырождается, поэтому берётся <paramref name="fallback"/>.
    /// </summary>
    public static double StepFromText(string? text, double fallback)
    {
        double v = NumberFromText(text, fallback);
        return v > 0 ? v : fallback;
    }
}
