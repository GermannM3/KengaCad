using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD;

/// <summary>
/// Конвейер: движущаяся опорная поверхность для симуляции производственной линии.
/// Объекты на конвейере движутся вдоль оси X со скоростью конвейера.
/// </summary>
public class Conveyor
{
    private readonly List<ConveyorItem> _items = new();

    /// <summary>Скорость движения конвейера, мм/с.</summary>
    public double SpeedMmS { get; set; } = 100.0;

    /// <summary>Координата X начала конвейера, мм.</summary>
    public double StartX { get; set; } = 0.0;

    /// <summary>Координата X конца конвейера, мм.</summary>
    public double EndX { get; set; } = 1000.0;

    /// <summary>Координата Y центра конвейера, мм.</summary>
    public double CenterY { get; set; } = 0.0;

    /// <summary>Координата Z конвейера, мм.</summary>
    public double Z { get; set; } = 0.0;

    /// <summary>Все объекты на конвейере.</summary>
    public IReadOnlyList<ConveyorItem> Items => _items.AsReadOnly();

    /// <summary>Добавить объект на конвейер.</summary>
    public ConveyorItem AddItem(string name, double sizeMm = 50.0)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Имя объекта не может быть пустым", nameof(name));
        var item = new ConveyorItem
        {
            Name = name,
            SizeMm = sizeMm,
            X = StartX,
            Y = CenterY,
            Z = Z
        };
        _items.Add(item);
        return item;
    }

    /// <summary>Удалить объект с конвейера.</summary>
    public bool RemoveItem(string name)
    {
        var item = _items.FirstOrDefault(i => i.Name == name);
        if (item == null) return false;
        _items.Remove(item);
        return true;
    }

    /// <summary>
    /// Продвинуть конвейер на <paramref name="deltaMs"/> миллисекунд.
    /// Все объекты движутся вдоль оси X со скоростью <see cref="SpeedMmS"/>.
    /// Объекты, достигшие конца конвейера, удаляются.
    /// </summary>
    public void Advance(double deltaMs)
    {
        if (deltaMs <= 0) return;
        double deltaMm = SpeedMmS * deltaMs / 1000.0;

        for (int i = _items.Count - 1; i >= 0; i--)
        {
            var item = _items[i];
            item.X += deltaMm;
            if (item.X > EndX)
            {
                _items.RemoveAt(i);
            }
        }
    }

    /// <summary>Найти объект на конвейере по имени.</summary>
    public ConveyorItem? FindItem(string name)
    {
        return _items.FirstOrDefault(i => i.Name == name);
    }

    /// <summary>Очистить конвейер (удалить все объекты).</summary>
    public void Clear()
    {
        _items.Clear();
    }
}

/// <summary>
/// Объект на конвейере.
/// </summary>
public class ConveyorItem
{
    /// <summary>Уникальное имя объекта.</summary>
    public string Name { get; set; } = "";

    /// <summary>Размер объекта (квадратный), мм.</summary>
    public double SizeMm { get; set; } = 50.0;

    /// <summary>Текущая координата X, мм.</summary>
    public double X { get; set; }

    /// <summary>Текущая координата Y, мм.</summary>
    public double Y { get; set; }

    /// <summary>Текущая координата Z, мм.</summary>
    public double Z { get; set; }
}