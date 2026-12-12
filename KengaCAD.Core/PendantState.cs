using System;

namespace KengaCAD;

/// <summary>Состояние привода пульта. Копия логики YRC1000: без SERVO ON оси не двигаются.</summary>
public enum ServoState
{
    /// <summary>Приводы выключены, движение запрещено.</summary>
    Off,

    /// <summary>Приводы включены, движение разрешено.</summary>
    On
}

/// <summary>
/// Состояние пульта teach pendant: SERVO ON/OFF, аварийный стоп и режим.
///
/// Зачем: сейчас симуляция запускается в любом состоянии — робот «двигается» с выключенным
/// приводом, а аварийный стоп отсутствует вовсе. На реальном YRC1000 без SERVO ON и отпущенной
/// кнопки мёртвой зоны JOG не работает, и оператор привыкает к этому. Если симулятор этого не
/// повторяет, программа выглядит рабочей, а на площадке не запускается.
///
/// Здесь только состояние и переходы, без UI: правила обязаны быть проверяемыми.
/// </summary>
public sealed class PendantState
{
    public ServoState Servo { get; private set; } = ServoState.Off;

    /// <summary>Аварийный стоп. Требует явного сброса, как физическая кнопка.</summary>
    public bool EmergencyStop { get; private set; }

    /// <summary>Режим пульта: MANUAL разрешает JOG, PLAY — выполнение программы.</summary>
    public PendantMode Mode { get; private set; } = PendantMode.Manual;

    public bool IsServoOn => Servo == ServoState.On && !EmergencyStop;

    /// <summary>Разрешено ли какое-либо движение (JOG, симуляция, экспорт на контроллер).</summary>
    public bool MotionAllowed => IsServoOn;

    /// <summary>
    /// Включить привод. Аварийный стоп блокирует включение: сначала сброс, как на панели.
    /// </summary>
    public bool TryServoOn()
    {
        if (EmergencyStop) return false;
        Servo = ServoState.On;
        return true;
    }

    /// <summary>Выключить привод. Разрешено всегда, в том числе при аварийном стопе.</summary>
    public void TryServoOff() => Servo = ServoState.Off;

    /// <summary>Переключение SERVO ON/OFF. Возвращает новое состояние.</summary>
    public bool ToggleServo()
    {
        if (Servo == ServoState.On)
        {
            TryServoOff();
            return false;
        }
        return TryServoOn();
    }

    /// <summary>Нажать аварийный стоп: привод гасится, движение запрещено.</summary>
    public void TriggerEmergencyStop()
    {
        EmergencyStop = true;
        Servo = ServoState.Off;
        Mode = PendantMode.Manual;
    }

    /// <summary>Сбросить аварийный стоп. Привод при этом НЕ включается сам — оператор должен нажать SERVO ON.</summary>
    public void ResetEmergencyStop() => EmergencyStop = false;

    /// <summary>Сменить режим пульта.</summary>
    public void SetMode(PendantMode mode) => Mode = mode;
}

/// <summary>Режим работы пульта.</summary>
public enum PendantMode
{
    /// <summary>Ручное перемещение осей (JOG).</summary>
    Manual,

    /// <summary>Выполнение программы.</summary>
    Play
}
