using System;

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

    /// <summary>Треугольный ли профиль (робот не успевает выйти на vMax).</summary>
    public static bool IsTriangular(double distMm, double vMaxMmS, double accelMmS2)
    {
        if (Math.Abs(distMm) < 1e-9 || vMaxMmS <= 1e-9 || accelMmS2 <= 1e-9) return false;
        double dAcc = vMaxMmS * vMaxMmS / (2.0 * accelMmS2);
        return Math.Abs(distMm) < 2.0 * dAcc;
    }
}
