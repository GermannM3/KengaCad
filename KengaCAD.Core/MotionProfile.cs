using System;
using System.Collections.Generic;

namespace KengaCAD;

/// <summary>
/// Профиль движения: трапециевидный (разгон → постоянная скорость → торможение)
/// либо треугольный, если путь слишком короткий, чтобы успеть разогнаться до vMax.
///
/// Наивная оценка «dist / speed» физически неверна: она предполагает, что робот
/// мгновенно выходит на заданную скорость. На коротких перемещениях (а их в
/// технологических программах большинство) машина работает в режиме разгона/
/// торможения, и недоучёт ускорения занижает время цикла в разы.
/// </summary>
public static class MotionProfile
{
    /// <summary>
    /// Время перемещения на <paramref name="distMm"/> при предельной скорости
    /// <paramref name="vMaxMmS"/> (мм/с) и ускорении <paramref name="accelMmS2"/> (мм/с²).
    /// </summary>
    public static double TravelTime(double distMm, double vMaxMmS, double accelMmS2)
    {
        double d = Math.Abs(distMm);
        if (d < 1e-9) return 0.0;
        if (vMaxMmS <= 1e-9) return 0.0;
        // Ускорение не задано → деградируем в равномерное движение.
        if (accelMmS2 <= 1e-9) return d / vMaxMmS;

        double dAcc = vMaxMmS * vMaxMmS / (2.0 * accelMmS2); // путь разгона = пути торможения
        if (d >= 2.0 * dAcc)
        {
            // Трапеция: разгон + постоянная скорость + торможение.
            return 2.0 * (vMaxMmS / accelMmS2) + (d - 2.0 * dAcc) / vMaxMmS;
        }

        // Треугольник: пиковая скорость sqrt(a·d) достигается в середине пути.
        return 2.0 * Math.Sqrt(d / accelMmS2);
    }

    /// <summary>
    /// Пиковая скорость на профиле: vMax на трапеции, sqrt(a·d) на треугольнике.
    /// </summary>
    public static double PeakSpeed(double distMm, double vMaxMmS, double accelMmS2)
    {
        double d = Math.Abs(distMm);
        if (d < 1e-9 || vMaxMmS <= 1e-9) return 0.0;
        if (accelMmS2 <= 1e-9) return vMaxMmS;
        double dAcc = vMaxMmS * vMaxMmS / (2.0 * accelMmS2);
        return d >= 2.0 * dAcc ? vMaxMmS : Math.Sqrt(accelMmS2 * d);
    }

    /// <summary>
    /// Время поворота оси на <paramref name="deltaDeg"/> градусов при предельной угловой скорости
    /// <paramref name="vMaxDegS"/> (°/с) и угловом ускорении <paramref name="accelDegS2"/> (°/с²).
    ///
    /// Физика та же, что у <see cref="TravelTime"/>, поэтому метод делегирует туда: меняется только
    /// размерность (градусы вместо мм). Это нужно для MoveJ — там ограничение задают приводы осей,
    /// а не путь TCP: короткий «по воздуху» ход может требовать разворота оси на 180°, и оценка
    /// по пути TCP занижает время в разы.
    /// </summary>
    public static double JointTravelTime(double deltaDeg, double vMaxDegS, double accelDegS2)
        => TravelTime(deltaDeg, vMaxDegS, accelDegS2);

    /// <summary>
    /// Время сегмента движения: максимум из времени по пути TCP и времени самой «медленной» оси.
    /// Ни одна ось не может ехать быстрее своей предельной, поэтому сегмент не короче времени
    /// какой-либо отдельной оси. Если паспортные скорости осей неизвестны (0), остаётся оценка по TCP.
    /// </summary>
    /// <param name="tcpDistMm">Длина пути TCP, мм.</param>
    /// <param name="tcpSpeedMmS">Заданная скорость TCP, мм/с.</param>
    /// <param name="tcpAccelMmS2">Заданное ускорение TCP, мм/с².</param>
    /// <param name="jointDeltasDeg">Изменение угла по каждой оси за сегмент, °.</param>
    /// <param name="jointMaxSpeedDegS">Предельные скорости осей, °/с.</param>
    /// <param name="jointMaxAccelDegS2">Предельные ускорения осей, °/с².</param>
    /// <param name="jointLimited">Выходит ли ограничение по осям за оценку по TCP.</param>
    public static double SegmentTime(
        double tcpDistMm, double tcpSpeedMmS, double tcpAccelMmS2,
        IReadOnlyList<double>? jointDeltasDeg,
        IReadOnlyList<double>? jointMaxSpeedDegS,
        IReadOnlyList<double>? jointMaxAccelDegS2,
        out bool jointLimited)
    {
        jointLimited = false;
        double tcp = TravelTime(tcpDistMm, tcpSpeedMmS, tcpAccelMmS2);
        if (jointDeltasDeg == null || jointMaxSpeedDegS == null || jointDeltasDeg.Count == 0)
            return tcp;

        double joint = 0.0;
        int n = Math.Min(jointDeltasDeg.Count, jointMaxSpeedDegS.Count);
        for (int j = 0; j < n; j++)
        {
            double v = j < jointMaxSpeedDegS.Count ? jointMaxSpeedDegS[j] : 0.0;
            double a = jointMaxAccelDegS2 != null && j < jointMaxAccelDegS2.Count ? jointMaxAccelDegS2[j] : 0.0;
            joint = Math.Max(joint, JointTravelTime(jointDeltasDeg[j], v, a));
        }

        // Ось медленнее TCP-профиля — значит сегмент длится не меньше этого времени.
        if (joint > tcp)
        {
            jointLimited = true;
            return joint;
        }
        return tcp;
    }

    /// <summary>Треугольный ли профиль (робот не успевает выйти на vMax).</summary>
    public static bool IsTriangular(double distMm, double vMaxMmS, double accelMmS2)
    {
        if (Math.Abs(distMm) < 1e-9 || vMaxMmS <= 1e-9 || accelMmS2 <= 1e-9) return false;
        double dAcc = vMaxMmS * vMaxMmS / (2.0 * accelMmS2);
        return Math.Abs(distMm) < 2.0 * dAcc;
    }
}
