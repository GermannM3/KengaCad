using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD;

/// <summary>
/// Упрощённое представление робота для ядра (без WPF-зависимостей).
/// Используется для проверки коллизий и симуляции в многороботных ячейках.
/// </summary>
public class RobotInstanceCore
{
    /// <summary>Уникальный идентификатор.</summary>
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..8];

    /// <summary>Имя робота.</summary>
    public string Name { get; set; } = "Робот 1";

    /// <summary>Углы осей в градусах.</summary>
    public double[] JointAngles { get; set; } = new double[RobotKinematics.NumJoints];

    /// <summary>Параметры DH.</summary>
    public DhParams[] Dh { get; set; } = RobotKinematics.DefaultDh;

    /// <summary>Смещение базы в координатах CAD, мм.</summary>
    public (double X, double Y, double Z) BaseCad { get; set; }

    /// <summary>Минимальные углы осей, град.</summary>
    public double[] JointMin { get; set; } = Enumerable.Repeat(-180.0, RobotKinematics.NumJoints).ToArray();

    /// <summary>Максимальные углы осей, град.</summary>
    public double[] JointMax { get; set; } = Enumerable.Repeat(180.0, RobotKinematics.NumJoints).ToArray();

    /// <summary>Определение робота (паспортные данные).</summary>
    public RobotDefinition? Definition { get; set; }

    /// <summary>Создать копию робота со смещением базы.</summary>
    public RobotInstanceCore CloneAtOffset(string newName, (double X, double Y, double Z) offset)
    {
        return new RobotInstanceCore
        {
            Name = newName,
            JointAngles = (double[])JointAngles.Clone(),
            Dh = Dh,
            Definition = Definition,
            BaseCad = (BaseCad.X + offset.X, BaseCad.Y + offset.Y, BaseCad.Z + offset.Z),
            JointMin = (double[])JointMin.Clone(),
            JointMax = (double[])JointMax.Clone()
        };
    }
}