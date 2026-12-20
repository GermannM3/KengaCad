using System;

namespace KengaCAD;

/// <summary>
/// Распределение времени по шагам симуляции — реальное время, а не «кадр за тик».
///
/// Раньше симулятор перелистывал кадры с фиксированным интервалом 50 мс, и время
/// цикла на экране не совпадало с расчётным. Здесь для равномерных по пути шагов
/// считается момент времени, когда инструмент достигает конца каждого шага при
/// трапецеидальном профиле скорости: разгон, плато, торможение. Тот же профиль
/// используют <see cref="MotionProfile"/> и оценка времени цикла.
/// </summary>
public static class MotionTimeline
{
    /// <summary>
    /// Моменты времени (с) с начала движения, когда пройден конец шага
    /// <c>i</c> (i = 1..steps) при равномерном делении пути <paramref name="distMm"/>.
    /// Массив длины <paramref name="steps"/>; при нулевом пути или скорости — нули.
    /// </summary>
    public static double[] StepEndTimes(int steps, double distMm, double vMaxMmS, double accelMmS2)
    {
        if (steps <= 0) return Array.Empty<double>();
        double d = Math.Abs(distMm);
        var result = new double[steps];
        if (d <= 1e-9 || vMaxMmS <= 1e-9) return result;

        for (int i = 0; i < steps; i++)
        {
            double s = d * (i + 1) / steps;
            result[i] = TimeAtDistance(s, d, vMaxMmS, accelMmS2);
        }
        return result;
    }

    /// <summary>Момент времени, когда при трапецеидальном профиле пройден путь s.</summary>
    public static double TimeAtDistance(double s, double distMm, double vMaxMmS, double accelMmS2)
    {
        double d = Math.Abs(distMm);
        if (d <= 1e-9 || vMaxMmS <= 1e-9) return 0;

        if (s <= 0) return 0;
        if (s >= d) return MotionProfile.TravelTime(d, vMaxMmS, accelMmS2);

        // Ускорение не задано — равномерное движение.
        if (accelMmS2 <= 1e-9) return s / vMaxMmS;

        double dAcc = vMaxMmS * vMaxMmS / (2.0 * accelMmS2);
        double vPeak, tAcc;
        if (d >= 2.0 * dAcc)
        {
            // Трапеция: разгон, плато, торможение.
            vPeak = vMaxMmS;
            tAcc = vPeak / accelMmS2;
        }
        else
        {
            // Треугольник: до паспортной скорости не разогнаться.
            dAcc = d / 2.0;
            vPeak = Math.Sqrt(accelMmS2 * d);
            tAcc = vPeak / accelMmS2;
        }

        if (s <= dAcc) return Math.Sqrt(2.0 * s / accelMmS2);
        if (s <= d - dAcc) return tAcc + (s - dAcc) / vPeak;

        double total = MotionProfile.TravelTime(d, vMaxMmS, accelMmS2);
        return Math.Max(0, total - Math.Sqrt(2.0 * (d - s) / accelMmS2));
    }

    /// <summary>Полное время движения по шагам (последний элемент) в миллисекундах.</summary>
    public static double TotalMs(int steps, double distMm, double vMaxMmS, double accelMmS2)
    {
        var times = StepEndTimes(steps, distMm, vMaxMmS, accelMmS2);
        return times.Length == 0 ? 0 : times[^1] * 1000.0;
    }
}
