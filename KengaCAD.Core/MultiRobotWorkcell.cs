using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD;

/// <summary>
/// Многороботная рабочая ячейка: управление несколькими роботами и проверка
/// коллизий между ними. Используется для симуляции производственных линий
/// с несколькими роботами.
/// </summary>
public class MultiRobotWorkcell
{
    private readonly List<RobotInstanceCore> _robots = new();

    /// <summary>Все роботы в ячейке.</summary>
    public IReadOnlyList<RobotInstanceCore> Robots => _robots.AsReadOnly();

    /// <summary>Количество роботов в ячейке.</summary>
    public int RobotCount => _robots.Count;

    /// <summary>Добавить робота в ячейку.</summary>
    public void AddRobot(RobotInstanceCore robot)
    {
        if (robot == null)
            throw new ArgumentNullException(nameof(robot));
        _robots.Add(robot);
    }

    /// <summary>Удалить робота из ячейки.</summary>
    public bool RemoveRobot(string name)
    {
        var robot = _robots.FirstOrDefault(r => r.Name == name);
        if (robot == null) return false;
        _robots.Remove(robot);
        return true;
    }

    /// <summary>Найти робота по имени.</summary>
    public RobotInstanceCore? FindRobot(string name)
    {
        return _robots.FirstOrDefault(r => r.Name == name);
    }

    /// <summary>
    /// Проверить коллизии между всеми парами роботов.
    /// Возвращает список пар роботов, между которыми есть коллизия.
    /// </summary>
    /// <param name="margin">Дополнительный зазор для проверки, мм.</param>
    /// <returns>Список пар (robot1, robot2), между которыми есть коллизия.</returns>
    public List<(RobotInstanceCore Robot1, RobotInstanceCore Robot2)> CheckCollisions(double margin = 0)
    {
        return RobotCollisionChecker.CheckAllCollisions(_robots, margin);
    }

    /// <summary>Очистить ячейку (удалить всех роботов).</summary>
    public void Clear()
    {
        _robots.Clear();
    }
}