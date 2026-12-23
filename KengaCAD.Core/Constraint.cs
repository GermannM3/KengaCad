using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD.Core;

/// <summary>
/// Тип геометрического ограничения для параметрического эскиза.
/// </summary>
public enum ConstraintType
{
    /// <summary>Две точки совпадают (одна точка на другой).</summary>
    Coincident,

    /// <summary>Две линии параллельны.</summary>
    Parallel,

    /// <summary>Две линии перпендикулярны.</summary>
    Perpendicular,

    /// <summary>Линия или дуга горизонтальна.</summary>
    Horizontal,

    /// <summary>Линия или дуга вертикальна.</summary>
    Vertical,

    /// <summary>Линия и окружность (или две окружности) касаются.</summary>
    Tangent,

    /// <summary>Расстояние между точками или линиями.</summary>
    Distance,

    /// <summary>Угол между двумя линиями (в градусах).</summary>
    Angle,

    /// <summary>Радиус окружности или дуги.</summary>
    Radius,

    /// <summary>Две сущности равны (длины линий, радиусы окружностей).</summary>
    Equal
}

/// <summary>
/// Индекс точки сущности для привязки ограничений.
/// </summary>
public enum PointIndex
{
    /// <summary>Начало (для линии, дуги) или центр (для окружности).</summary>
    Start,

    /// <summary>Конец (для линии, дуги).</summary>
    End,

    /// <summary>Середина (для линии).</summary>
    Middle,

    /// <summary>Центр (для окружности, дуги).</summary>
    Center
}

/// <summary>
/// Геометрическое ограничение для параметрического эскиза.
/// Ограничения связывают сущности и задают их взаимное расположение
/// или размерные параметры.
/// </summary>
public class Constraint
{
    /// <summary>Уникальный идентификатор ограничения.</summary>
    public EntityId Id { get; set; } = EntityId.NewId();

    /// <summary>Тип ограничения.</summary>
    public ConstraintType Type { get; set; }

    /// <summary>Идентификатор первой сущности (обязательно).</summary>
    public EntityId Entity1Id { get; set; }

    /// <summary>Идентификатор второй сущности (для Parallel, Perpendicular, Tangent, Distance, Angle, Equal).</summary>
    public EntityId? Entity2Id { get; set; }

    /// <summary>Индекс точки первой сущности (для Coincident, Distance).</summary>
    public PointIndex? Point1Index { get; set; }

    /// <summary>Индекс точки второй сущности (для Coincident, Distance).</summary>
    public PointIndex? Point2Index { get; set; }

    /// <summary>Численное значение ограничения (для Distance — мм, Angle — градусы, Radius — мм).</summary>
    public double? Value { get; set; }

    /// <summary>Признак «активно» (неактивные ограничения не участвуют в solver'е).</summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>Глубокая копия ограничения.</summary>
    public Constraint Clone()
    {
        return new Constraint
        {
            Id = Id,
            Type = Type,
            Entity1Id = Entity1Id,
            Entity2Id = Entity2Id,
            Point1Index = Point1Index,
            Point2Index = Point2Index,
            Value = Value,
            IsEnabled = IsEnabled
        };
    }

    public override string ToString()
    {
        var parts = new List<string> { Type.ToString() };
        if (Value.HasValue)
            parts.Add($"={Value.Value:F2}");
        parts.Add($"E1={Entity1Id}");
        if (Entity2Id.HasValue)
            parts.Add($"E2={Entity2Id.Value}");
        return string.Join(" ", parts);
    }
}

/// <summary>
/// Коллекция ограничений эскиза с методами управления.
/// </summary>
public class ConstraintCollection
{
    private readonly List<Constraint> _constraints = new();

    /// <summary>Все ограничения.</summary>
    public IReadOnlyList<Constraint> All => _constraints.AsReadOnly();

    /// <summary>Количество ограничений.</summary>
    public int Count => _constraints.Count;

    /// <summary>Добавить ограничение.</summary>
    public void Add(Constraint constraint)
    {
        if (constraint == null)
            throw new ArgumentNullException(nameof(constraint));
        _constraints.Add(constraint);
    }

    /// <summary>Удалить ограничение по идентификатору.</summary>
    public bool Remove(EntityId id)
    {
        var constraint = _constraints.FirstOrDefault(c => c.Id == id);
        if (constraint == null) return false;
        _constraints.Remove(constraint);
        return true;
    }

    /// <summary>Найти ограничение по идентификатору.</summary>
    public Constraint? Find(EntityId id)
    {
        return _constraints.FirstOrDefault(c => c.Id == id);
    }

    /// <summary>Получить все ограничения для сущности.</summary>
    public IEnumerable<Constraint> GetForEntity(EntityId entityId)
    {
        return _constraints.Where(c =>
            c.Entity1Id == entityId ||
            (c.Entity2Id.HasValue && c.Entity2Id.Value == entityId));
    }

    /// <summary>Удалить все ограничения сущности.</summary>
    public int RemoveForEntity(EntityId entityId)
    {
        var toRemove = _constraints.Where(c =>
            c.Entity1Id == entityId ||
            (c.Entity2Id.HasValue && c.Entity2Id.Value == entityId)).ToList();

        foreach (var constraint in toRemove)
            _constraints.Remove(constraint);

        return toRemove.Count;
    }

    /// <summary>Очистить все ограничения.</summary>
    public void Clear()
    {
        _constraints.Clear();
    }

    /// <summary>Глубокая копия коллекции.</summary>
    public ConstraintCollection Clone()
    {
        var clone = new ConstraintCollection();
        foreach (var constraint in _constraints)
            clone.Add(constraint.Clone());
        return clone;
    }
}