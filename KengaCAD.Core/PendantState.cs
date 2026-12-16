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
/// Положение кнопки мёртвой зоны (enable switch) на пульте YRC1000.
///
/// Зачем именно три положения, а не «нажата/не нажата»: физически кнопка трёхпозиционная.
/// Среднее положение — рабочее; отпущенная И продавленная до упора — обе запрещают движение.
/// Второе положение нужно не для красоты: при судороге или ударе оператор сжимает кнопку
/// до упора, и привод обязан встать, а не «залипнуть» в рабочем режиме.
/// </summary>
public enum EnableSwitchState
{
    /// <summary>Отпущена (верхнее положение). Движение запрещено.</summary>
    OffCenter,

    /// <summary>Нажата до упора (нижнее положение). Движение запрещено.</summary>
    Off,

    /// <summary>Среднее положение — единственное рабочее.</summary>
    On
}

/// <summary>
/// Состояние пульта teach pendant: SERVO ON/OFF, аварийный стоп, кнопка мёртвой зоны,
/// скорость JOG и режим.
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
    /// <summary>Минимальная скорость JOG, %.</summary>
    public const int MinJogSpeedPercent = 1;

    /// <summary>Максимальная скорость JOG, %.</summary>
    public const int MaxJogSpeedPercent = 100;

    public ServoState Servo { get; private set; } = ServoState.Off;

    /// <summary>Аварийный стоп. Требует явного сброса, как физическая кнопка.</summary>
    public bool EmergencyStop { get; private set; }

    /// <summary>Режим пульта: MANUAL разрешает JOG, PLAY — выполнение программы.</summary>
    public PendantMode Mode { get; private set; } = PendantMode.Manual;

    /// <summary>
    /// Кнопка мёртвой зоны. По умолчанию отпущена: пока оператор её не удерживает,
    /// JOG запрещён даже при включённом приводе.
    /// </summary>
    public EnableSwitchState EnableSwitch { get; private set; } = EnableSwitchState.OffCenter;

    /// <summary>Скорость JOG, % от шага (1…100).</summary>
    public int JogSpeedPercent { get; private set; } = 100;

    /// <summary>Выбранная ось для JOG-клавиатуры (0…5).</summary>
    public int SelectedAxis { get; private set; }

    public bool IsServoOn => Servo == ServoState.On && !EmergencyStop;

    /// <summary>Разрешено ли какое-либо движение (симуляция, выполнение программы).</summary>
    public bool MotionAllowed => IsServoOn;

    /// <summary>
    /// Разрешён ли JOG: привод включён, аварийного стопа нет, кнопка мёртвой зоны удерживается
    /// в среднем положении и переключатель стоит в MANUAL.
    ///
    /// Режим здесь не для порядка: на YRC1000 переключатель MANUAL/PLAY — физический ключ, и в
    /// PLAY ручное перемещение осей с пульта запрещено. Если правило держать только в UI,
    /// кнопки «±» продолжат двигать оси при переключении в PLAY, и режим останется декорацией.
    /// </summary>
    public bool JogAllowed => IsServoOn && EnableSwitch == EnableSwitchState.On && Mode == PendantMode.Manual;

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
        EnableSwitch = EnableSwitchState.OffCenter;
    }

    /// <summary>Сбросить аварийный стоп. Привод при этом НЕ включается сам — оператор должен нажать SERVO ON.</summary>
    public void ResetEmergencyStop() => EmergencyStop = false;

    /// <summary>Сменить режим пульта.</summary>
    public void SetMode(PendantMode mode) => Mode = mode;

    /// <summary>
    /// Перевести кнопку мёртвой зоны в положение <paramref name="state"/>.
    /// Смена положения сама по себе привод не гасит — она лишь разрешает или запрещает JOG.
    /// </summary>
    public void SetEnableSwitch(EnableSwitchState state) => EnableSwitch = state;

    /// <summary>Задать скорость JOG в процентах; значение зажимается в 1…100.</summary>
    public int SetJogSpeedPercent(int percent)
    {
        JogSpeedPercent = Math.Clamp(percent, MinJogSpeedPercent, MaxJogSpeedPercent);
        return JogSpeedPercent;
    }

    /// <summary>Шаг JOG с учётом выбранной скорости. Отрицательный шаг не масштабируется в плюс.</summary>
    public double ScaleJogStep(double step) => step * JogSpeedPercent / 100.0;

    /// <summary>Выбрать ось для JOG-клавиатуры. Индекс вне 0…5 игнорируется.</summary>
    public int SetSelectedAxis(int axis)
    {
        if (axis >= 0 && axis < RobotKinematics.NumJoints) SelectedAxis = axis;
        return SelectedAxis;
    }

    /// <summary>Следующая ось по кругу — для переключения с клавиатуры.</summary>
    public int NextAxis(int delta = 1)
    {
        int n = RobotKinematics.NumJoints;
        SelectedAxis = ((SelectedAxis + delta) % n + n) % n;
        return SelectedAxis;
    }
}

/// <summary>Режим работы пульта.</summary>
public enum PendantMode
{
    /// <summary>Ручное перемещение осей (JOG).</summary>
    Manual,

    /// <summary>Выполнение программы.</summary>
    Play
}
