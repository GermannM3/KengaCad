using System;
using System.Diagnostics;

namespace KengaCAD;

/// <summary>
/// Часы симуляции: привязка к реальному времени через Stopwatch с поддержкой
/// ускорения/замедления (темп воспроизведения). Позволяет проигрывать траектории
/// в реальном времени или с ускорением для отладки.
/// </summary>
public class SimulationClock
{
    private readonly Stopwatch _stopwatch = new();
    private double _timeScale = 1.0;
    private double _pausedAtMs = -1;
    private double _accumulatedMs = 0;

    /// <summary>Коэффициент времени: 1.0 = реальное время, 2.0 = в 2 раза быстрее, 0.5 = в 2 раза медленнее.</summary>
    public double TimeScale
    {
        get => _timeScale;
        set
        {
            if (value <= 0)
                throw new ArgumentOutOfRangeException(nameof(value), "TimeScale должен быть положительным");
            // Смена темпа на лету: фиксируем накопленное время, чтобы уже
            // прошедшее время не пересчитывалось по новому масштабу.
            if (_stopwatch.IsRunning)
            {
                _accumulatedMs += _stopwatch.Elapsed.TotalMilliseconds * _timeScale;
                _stopwatch.Restart();
            }
            _timeScale = value;
        }
    }

    /// <summary>Запущены ли часы.</summary>
    public bool IsRunning => _stopwatch.IsRunning;

    /// <summary>Поставлены ли часы на паузу.</summary>
    public bool IsPaused => _pausedAtMs >= 0;

    /// <summary>Симуляционное время в миллисекундах (с учётом TimeScale).</summary>
    public double ElapsedMs
    {
        get
        {
            if (IsPaused)
                return _pausedAtMs;

            double realMs = _stopwatch.Elapsed.TotalMilliseconds;
            return _accumulatedMs + realMs * _timeScale;
        }
    }

    /// <summary>Симуляционное время в секундах (с учётом TimeScale).</summary>
    public double ElapsedSeconds => ElapsedMs / 1000.0;

    /// <summary>Запустить часы.</summary>
    public void Start()
    {
        if (_stopwatch.IsRunning) return;

        if (_pausedAtMs >= 0)
        {
            // Продолжаем с паузы: сбрасываем накопленное время и запускаем Stopwatch.
            _accumulatedMs = _pausedAtMs;
            _pausedAtMs = -1;
        }

        _stopwatch.Restart();
    }

    /// <summary>Поставить на паузу.</summary>
    public void Pause()
    {
        if (!_stopwatch.IsRunning) return;

        _stopwatch.Stop();
        _pausedAtMs = ElapsedMs;
    }

    /// <summary>Сбросить часы в начало.</summary>
    public void Reset()
    {
        _stopwatch.Reset();
        _timeScale = 1.0;
        _pausedAtMs = -1;
        _accumulatedMs = 0;
    }

    /// <summary>
    /// Детерминированный режим для тестов: установить время вручную (в миллисекундах).
    /// Останавливает Stopwatch и фиксирует время.
    /// </summary>
    public void SetTimeMs(double ms)
    {
        if (ms < 0)
            throw new ArgumentOutOfRangeException(nameof(ms), "Время не может быть отрицательным");

        _stopwatch.Reset();
        _pausedAtMs = ms;
        _accumulatedMs = 0;
        _timeScale = 1.0;
    }
}