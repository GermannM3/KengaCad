using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD;

/// <summary>
/// Проверка коллизий между роботами: AABB (Axis-Aligned Bounding Box) для каждого робота.
/// Используется в многороботных ячейках для обнаружения столкновений.
/// </summary>
public static class RobotCollisionChecker
{
    /// <summary>
    /// AABB робота: минимальные и максимальные координаты охватывающего параллелепипеда.
    /// </summary>
    public struct RobotAabb
    {
        public double MinX, MinY, MinZ;
        public double MaxX, MaxY, MaxZ;

        public bool Overlaps(RobotAabb other, double margin = 0)
        {
            return MinX - margin <= other.MaxX && MaxX + margin >= other.MinX
                && MinY - margin <= other.MaxY && MaxY + margin >= other.MinY
                && MinZ - margin <= other.MaxZ && MaxZ + margin >= other.MinZ;
        }
    }

    /// <summary>
    /// Вычислить AABB робота по его позе и конфигурации.
    /// Упрощённая модель: робот represented как куб вокруг базы и TCP.
    /// </summary>
    /// <param name="robot">Робот для проверки.</param>
    /// <param name="baseRadiusMm">Радиус базы робота, мм (по умолчанию 200 мм).</param>
    /// <param name="tcpRadiusMm">Радиус вокруг TCP, мм (по умолчанию 100 мм).</param>
    /// <returns>AABB, охватывающий робота.</returns>
    public static RobotAabb ComputeAabb(RobotInstanceCore robot, double baseRadiusMm = 200.0, double tcpRadiusMm = 100.0)
    {
        if (robot == null)
            throw new ArgumentNullException(nameof(robot));

        // Вычисляем FK для робота
        var fk = RobotKinematics.FkFull(robot.JointAngles, robot.Dh);
        var tcp = fk.TcpPos;

        // Позиция базы
        double baseX = robot.BaseCad.X;
        double baseY = robot.BaseCad.Y;
        double baseZ = robot.BaseCad.Z;

        // TCP в мировых координатах
        double tcpWorldX = tcp.X + baseX;
        double tcpWorldY = tcp.Y + baseY;
        double tcpWorldZ = tcp.Z + baseZ;

        // AABB: охватываем базу и TCP
        double minX = Math.Min(baseX - baseRadiusMm, tcpWorldX - tcpRadiusMm);
        double maxX = Math.Max(baseX + baseRadiusMm, tcpWorldX + tcpRadiusMm);
        double minY = Math.Min(baseY - baseRadiusMm, tcpWorldY - tcpRadiusMm);
        double maxY = Math.Max(baseY + baseRadiusMm, tcpWorldY + tcpRadiusMm);
        double minZ = Math.Min(baseZ - baseRadiusMm, tcpWorldZ - tcpRadiusMm);
        double maxZ = Math.Max(baseZ + baseRadiusMm, tcpWorldZ + tcpRadiusMm);

        return new RobotAabb
        {
            MinX = minX,
            MinY = minY,
            MinZ = minZ,
            MaxX = maxX,
            MaxY = maxY,
            MaxZ = maxZ
        };
    }

    /// <summary>
    /// Проверить коллизию между двумя роботами.
    /// </summary>
    /// <param name="robot1">Первый робот.</param>
    /// <param name="robot2">Второй робот.</param>
    /// <param name="margin">Дополнительный зазор, мм (по умолчанию 0).</param>
    /// <returns>true, если роботы коллидируют.</returns>
    public static bool HasCollision(RobotInstanceCore robot1, RobotInstanceCore robot2, double margin = 0)
    {
        var aabb1 = ComputeAabb(robot1);
        var aabb2 = ComputeAabb(robot2);
        return aabb1.Overlaps(aabb2, margin);
    }

    /// <summary>
    /// Проверить коллизии между всеми парами роботов в ячейке.
    /// </summary>
    /// <param name="robots">Список роботов.</param>
    /// <param name="margin">Дополнительный зазор, мм.</param>
    /// <returns>Список пар роботов, между которыми есть коллизия.</returns>
    public static List<(RobotInstanceCore Robot1, RobotInstanceCore Robot2)> CheckAllCollisions(
        IReadOnlyList<RobotInstanceCore> robots,
        double margin = 0)
    {
        var collisions = new List<(RobotInstanceCore, RobotInstanceCore)>();
        if (robots == null || robots.Count < 2)
            return collisions;

        for (int i = 0; i < robots.Count; i++)
        {
            for (int j = i + 1; j < robots.Count; j++)
            {
                if (HasCollision(robots[i], robots[j], margin))
                {
                    collisions.Add((robots[i], robots[j]));
                }
            }
        }

        return collisions;
    }
}