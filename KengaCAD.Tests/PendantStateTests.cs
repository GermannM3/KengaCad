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
}
