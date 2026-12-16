using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Пульт: без SERVO ON движение запрещено, аварийный стоп требует явного сброса.
/// Повторение правил YRC1000 — иначе программа выглядит рабочей в симуляторе
/// и не запускается на площадке.
/// </summary>
public class PendantStateTests
{
    [Fact]
    public void StartsOffAndLocked()
    {
        var p = new PendantState();

        Assert.Equal(ServoState.Off, p.Servo);
        Assert.False(p.IsServoOn);
        Assert.False(p.MotionAllowed);
        Assert.Equal(PendantMode.Manual, p.Mode);
    }

    [Fact]
    public void ServoOnEnablesMotion()
    {
        var p = new PendantState();

        Assert.True(p.TryServoOn());
        Assert.True(p.IsServoOn);
        Assert.True(p.MotionAllowed);
    }

    [Fact]
    public void ServoOffDisablesMotion()
    {
        var p = new PendantState();
        p.TryServoOn();

        p.TryServoOff();

        Assert.Equal(ServoState.Off, p.Servo);
        Assert.False(p.MotionAllowed);
    }

    [Fact]
    public void ToggleSwitchesBothWays()
    {
        var p = new PendantState();

        Assert.True(p.ToggleServo());
        Assert.True(p.IsServoOn);

        Assert.False(p.ToggleServo());
        Assert.False(p.IsServoOn);
    }

    [Fact]
    public void EmergencyStopKillsServo()
    {
        var p = new PendantState();
        p.TryServoOn();

        p.TriggerEmergencyStop();

        Assert.True(p.EmergencyStop);
        Assert.Equal(ServoState.Off, p.Servo);
        Assert.False(p.MotionAllowed);
    }

    [Fact]
    public void EmergencyStopForcesManualMode()
    {
        var p = new PendantState();
        p.SetMode(PendantMode.Play);

        p.TriggerEmergencyStop();

        Assert.Equal(PendantMode.Manual, p.Mode);
    }

    [Fact]
    public void ServoCannotBeEnabledDuringEmergencyStop()
    {
        var p = new PendantState();
        p.TriggerEmergencyStop();

        Assert.False(p.TryServoOn());
        Assert.False(p.ToggleServo());
        Assert.Equal(ServoState.Off, p.Servo);
        Assert.False(p.IsServoOn);
    }

    [Fact]
    public void ResetDoesNotSilentlyEnableServo()
    {
        var p = new PendantState();
        p.TriggerEmergencyStop();

        p.ResetEmergencyStop();

        // Сброс кнопки не должен двигать робота сам по себе — привод включается отдельно.
        Assert.False(p.EmergencyStop);
        Assert.Equal(ServoState.Off, p.Servo);
        Assert.False(p.MotionAllowed);
    }

    [Fact]
    public void AfterResetServoCanBeEnabledAgain()
    {
        var p = new PendantState();
        p.TriggerEmergencyStop();
        p.ResetEmergencyStop();

        Assert.True(p.TryServoOn());
        Assert.True(p.MotionAllowed);
    }

    [Fact]
    public void ServoOffWorksDuringEmergencyStop()
    {
        var p = new PendantState();
        p.TryServoOn();
        p.TriggerEmergencyStop();

        p.TryServoOff();

        Assert.Equal(ServoState.Off, p.Servo);
        Assert.True(p.EmergencyStop);
    }

    [Fact]
    public void ModeCanBeChangedWhileServoIsOn()
    {
        var p = new PendantState();
        p.TryServoOn();

        p.SetMode(PendantMode.Play);

        Assert.Equal(PendantMode.Play, p.Mode);
        Assert.True(p.MotionAllowed);
    }

    [Fact]
    public void RepeatedEmergencyStopIsIdempotent()
    {
        var p = new PendantState();
        p.TryServoOn();

        p.TriggerEmergencyStop();
        p.TriggerEmergencyStop();

        Assert.True(p.EmergencyStop);
        Assert.Equal(ServoState.Off, p.Servo);
    }

    [Fact]
    public void ResetWithoutStopChangesNothing()
    {
        var p = new PendantState();
        p.TryServoOn();

        p.ResetEmergencyStop();

        Assert.True(p.MotionAllowed);
    }

    // ── Кнопка мёртвой зоны (enable switch) ──────────────────────────────────

    [Fact]
    public void EnableSwitchStartsReleased()
    {
        var p = new PendantState();
        Assert.Equal(EnableSwitchState.OffCenter, p.EnableSwitch);
        Assert.False(p.JogAllowed);
    }

    [Fact]
    public void JogRequiresServoAndHeldDeadman()
    {
        var p = new PendantState();

        // Привод включён, но кнопка отпущена — JOG запрещён.
        p.TryServoOn();
        Assert.False(p.JogAllowed);

        // Удерживаем кнопку — JOG разрешён.
        p.SetEnableSwitch(EnableSwitchState.On);
        Assert.True(p.JogAllowed);

        // Отпустили — снова запрещён, хотя привод остаётся включённым.
        p.SetEnableSwitch(EnableSwitchState.OffCenter);
        Assert.False(p.JogAllowed);
        Assert.True(p.MotionAllowed);
    }

    [Fact]
    public void DeadmanPressedToTheStopAlsoBlocksJog()
    {
        // Трёхпозиционная кнопка: продавлена до упора — движение запрещено.
        // Это защита от судороги: сжатая рука не должна «залипать» в рабочем режиме.
        var p = new PendantState();
        p.TryServoOn();
        p.SetEnableSwitch(EnableSwitchState.Off);

        Assert.False(p.JogAllowed);
        Assert.True(p.MotionAllowed);
    }

    [Fact]
    public void DeadmanDoesNotEnableJogWithoutServo()
    {
        var p = new PendantState();
        p.SetEnableSwitch(EnableSwitchState.On);

        Assert.False(p.JogAllowed);
    }

    [Fact]
    public void EmergencyStopReleasesDeadmanAndBlocksJogAfterReset()
    {
        var p = new PendantState();
        p.TryServoOn();
        p.SetEnableSwitch(EnableSwitchState.On);
        Assert.True(p.JogAllowed);

        p.TriggerEmergencyStop();
        Assert.Equal(EnableSwitchState.OffCenter, p.EnableSwitch);

        p.ResetEmergencyStop();
        p.TryServoOn();
        // После сброса кнопку нужно удерживать заново — сама она не «нажимается».
        Assert.False(p.JogAllowed);

        p.SetEnableSwitch(EnableSwitchState.On);
        Assert.True(p.JogAllowed);
    }

    [Fact]
    public void SimulationDoesNotRequireDeadman()
    {
        // Выполнение программы идёт без удерживаемой кнопки: deadman нужен только для JOG.
        var p = new PendantState();
        p.TryServoOn();

        Assert.False(p.JogAllowed);
        Assert.True(p.MotionAllowed);
    }

    // ── Скорость JOG ─────────────────────────────────────────────────────────

    [Fact]
    public void JogSpeedDefaultsToFullStep()
    {
        var p = new PendantState();
        Assert.Equal(100, p.JogSpeedPercent);
        Assert.Equal(5.0, p.ScaleJogStep(5.0), 9);
    }

    [Fact]
    public void JogSpeedScalesStepProportionally()
    {
        var p = new PendantState();
        p.SetJogSpeedPercent(25);

        Assert.Equal(1.25, p.ScaleJogStep(5.0), 9);
        Assert.Equal(-1.25, p.ScaleJogStep(-5.0), 9);
    }

    [Fact]
    public void JogSpeedIsClamped()
    {
        var p = new PendantState();

        Assert.Equal(1, p.SetJogSpeedPercent(0));
        Assert.Equal(1, p.SetJogSpeedPercent(-50));
        Assert.Equal(100, p.SetJogSpeedPercent(250));
        Assert.Equal(50, p.SetJogSpeedPercent(50));
    }

    // ── Выбранная ось ────────────────────────────────────────────────────────

    [Fact]
    public void SelectedAxisWrapsAroundBothDirections()
    {
        var p = new PendantState();

        Assert.Equal(1, p.NextAxis());
        p.SetSelectedAxis(0);
        Assert.Equal(5, p.NextAxis(-1));
        Assert.Equal(0, p.NextAxis());
    }

    [Fact]
    public void SelectedAxisIgnoresOutOfRange()
    {
        var p = new PendantState();
        p.SetSelectedAxis(2);

        Assert.Equal(2, p.SetSelectedAxis(6));
        Assert.Equal(2, p.SetSelectedAxis(-1));
    }

    // ── Ключ режима MANUAL/PLAY ──────────────────────────────────────────────

    [Fact]
    public void JogRequiresManualMode()
    {
        var p = new PendantState();
        p.TryServoOn();
        p.SetEnableSwitch(EnableSwitchState.On);
        Assert.True(p.JogAllowed);

        // PLAY — физический ключ «вынуть» из ручного режима: оси с пульта не двигаются.
        p.SetMode(PendantMode.Play);
        Assert.False(p.JogAllowed);

        p.SetMode(PendantMode.Manual);
        Assert.True(p.JogAllowed);
    }

    [Fact]
    public void PlayModeBlocksJogButStillRunsProgram()
    {
        var p = new PendantState();
        p.TryServoOn();
        p.SetEnableSwitch(EnableSwitchState.On);
        p.SetMode(PendantMode.Play);

        // Выполнение программы режимом ограничено не должно быть: иначе в PLAY нельзя
        // запустить то, ради чего ключ и переводят.
        Assert.False(p.JogAllowed);
        Assert.True(p.MotionAllowed);
    }

    [Fact]
    public void EmergencyStopReturnsKeyToManual()
    {
        var p = new PendantState();
        p.TryServoOn();
        p.SetEnableSwitch(EnableSwitchState.On);
        p.SetMode(PendantMode.Play);

        p.TriggerEmergencyStop();

        // Аварийный стоп возвращает ключ в MANUAL: после сброса оператор не должен
        // получать «PLAY, JOG запрещён» и не понимать, почему пульт не слушается.
        Assert.Equal(PendantMode.Manual, p.Mode);
    }
}
