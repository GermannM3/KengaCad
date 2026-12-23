using System;

namespace KengaCAD;

/// <summary>
/// Датчик присутствия/конца: проверяет, находится ли объект в зоне срабатывания.
/// Используется для эмуляции датчиков на производственной линии.
/// </summary>
public class Sensor
{
    /// <summary>Уникальное имя датчика.</summary>
    public string Name { get; set; } = "";

    /// <summary>Координата X датчика, мм.</summary>
    public double X { get; set; }

    /// <summary>Координата Y датчика, мм.</summary>
    public double Y { get; set; }

    /// <summary>Координата Z датчика, мм.</summary>
    public double Z { get; set; }

    /// <summary>Радиус срабатывания датчика, мм.</summary>
    public double RangeMm { get; set; } = 100.0;

    /// <summary>
    /// Проверить, находится ли объект в зоне срабатывания датчика.
    /// </summary>
    /// <param name="objX">Координата X объекта, мм.</param>
    /// <param name="objY">Координата Y объекта, мм.</param>
    /// <param name="objZ">Координата Z объекта, мм.</param>
    /// <returns>true, если объект в зоне срабатывания.</returns>
    public bool IsTriggered(double objX, double objY, double objZ)
    {
        double dx = objX - X;
        double dy = objY - Y;
        double dz = objZ - Z;
        double distanceSq = dx * dx + dy * dy + dz * dz;
        return distanceSq <= RangeMm * RangeMm;
    }

    /// <summary>
    /// Проверить, сработал ли датчик на объекте конвейера.
    /// </summary>
    public bool IsTriggeredBy(ConveyorItem item)
    {
        if (item == null) return false;
        return IsTriggered(item.X, item.Y, item.Z);
    }

    /// <summary>
    /// Проверить, сработал ли датчик на TCP робота.
    /// </summary>
    public bool IsTriggeredByTcp((double X, double Y, double Z) tcp)
    {
        return IsTriggered(tcp.X, tcp.Y, tcp.Z);
    }
}