using System.Threading;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Тесты часов симуляции: запуск, пауза, ускорение/замедление, детерминированный режим.
/// </summary>
public class SimulationClockTests
{
    [Fact]
    public void InitialStateIsStopped()
    {
        var clock = new SimulationClock();

        Assert.False(clock.IsRunning);
        Assert.False(clock.IsPaused);
        Assert.Equal(0, clock.ElapsedMs);
    }

    [Fact]
    public void StartMakesClockRun()
    {
        var clock = new SimulationClock();
        clock.Start();

        Assert.True(clock.IsRunning);
        Assert.False(clock.IsPaused);
    }

    [Fact]
    public void ElapsedTimeIncreasesWhileRunning()
    {
        var clock = new SimulationClock();
        clock.Start();
        Thread.Sleep(50); // Ждём 50 мс

        Assert.True(clock.ElapsedMs > 0, "Время должно увеличиваться при запуске");
    }

    [Fact]
    public void PauseStopsTime()
    {
        var clock = new SimulationClock();
        clock.Start();
        Thread.Sleep(50);
        clock.Pause();

        double pausedTime = clock.ElapsedMs;
        Thread.Sleep(50);
        double afterWait = clock.ElapsedMs;

        Assert.Equal(pausedTime, afterWait, 1); // Время не должно меняться на паузе
    }

    [Fact]
    public void ResumeContinuesFromPause()
    {
        var clock = new SimulationClock();
        clock.Start();
        Thread.Sleep(50);
        clock.Pause();
        double pausedTime = clock.ElapsedMs;

        clock.Start(); // Продолжаем
        Thread.Sleep(50);

        Assert.True(clock.ElapsedMs > pausedTime, "Время должно продолжаться после возобновления");
    }

    [Fact]
    public void TimeScaleDoublesSpeed()
    {
        var clock = new SimulationClock();
        clock.TimeScale = 2.0;
        clock.Start();
        Thread.Sleep(50); // Реальные 50 мс

        // При TimeScale=2.0 симуляционное время должно быть ~100 мс
        Assert.True(clock.ElapsedMs > 80, "При ускорении x2 время должно увеличиваться быстрее");
    }

    [Fact]
    public void TimeScaleHalvesSpeed()
    {
        var clock = new SimulationClock();
        clock.TimeScale = 0.5;
        clock.Start();
        Thread.Sleep(50); // Реальные 50 мс

        // При TimeScale=0.5 симуляционное время должно быть ~25 мс
        Assert.True(clock.ElapsedMs < 40, "При замедлении x0.5 время должно увеличиваться медленнее");
    }

    [Fact]
    public void ChangingTimeScaleMidRunDoesNotRewindOrJump()
    {
        var clock = new SimulationClock();
        clock.Start();
        Thread.Sleep(60); // Реальные 60 мс, TimeScale=1.0
        double before = clock.ElapsedMs;

        clock.TimeScale = 4.0; // Смена темпа на лету

        double after = clock.ElapsedMs;
        // Прошедшее время не должно ни откатиться, ни прыгнуть:
        // накопленное фиксируется, новое время идёт уже с масштабом 4.0.
        Assert.True(after >= before - 5, $"смена темпа откатила время: {before} -> {after}");
        Assert.True(after < before + 100, $"скачок времени при смене темпа: {before} -> {after}");
    }

    [Fact]
    public void InvalidTimeScaleThrows()
    {
        var clock = new SimulationClock();

        Assert.Throws<ArgumentOutOfRangeException>(() => clock.TimeScale = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.TimeScale = -1);
    }

    [Fact]
    public void ResetReturnsToZero()
    {
        var clock = new SimulationClock();
        clock.Start();
        Thread.Sleep(50);
        clock.Reset();

        Assert.False(clock.IsRunning);
        Assert.Equal(0, clock.ElapsedMs);
        Assert.Equal(1.0, clock.TimeScale);
    }

    [Fact]
    public void SetTimeMsDeterministic()
    {
        var clock = new SimulationClock();
        clock.SetTimeMs(12345);

        Assert.Equal(12345, clock.ElapsedMs);
        Assert.True(clock.IsPaused);
    }

    [Fact]
    public void SetTimeMsNegativeThrows()
    {
        var clock = new SimulationClock();
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.SetTimeMs(-1));
    }

    [Fact]
    public void ElapsedSecondsConversion()
    {
        var clock = new SimulationClock();
        clock.SetTimeMs(5000);

        Assert.Equal(5.0, clock.ElapsedSeconds, 3);
    }
}