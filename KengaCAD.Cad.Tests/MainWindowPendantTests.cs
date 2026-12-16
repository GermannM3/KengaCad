using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Controls;
using Xunit;

namespace KengaCAD.CadTests;

/// <summary>
/// Teach-пульт в реальном окне: JOG обязан быть заблокирован без привода и без удерживаемой
/// кнопки мёртвой зоны. Ядро проверяется отдельно, но связка живёт в MainWindow — и именно
/// там кнопки ± и слайдеры обходили гейт привода.
/// </summary>
public class MainWindowPendantTests
{
    private static T Run<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        var done = new ManualResetEventSlim();

        var t = new Thread(() =>
        {
            try { result = action(); }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();

        Assert.True(done.Wait(60000), "UI-поток не успел за 60 с");
        if (error != null) throw new AggregateException("UI-тест упал", error);
        return result;
    }

    private static void EnsureAppResources() => WpfTestApp.Ensure();

    private static MainWindow CreateWindow()
    {
        EnsureAppResources();
        return new MainWindow();
    }

    private static T Find<T>(MainWindow w, string name)
    {
        var type = w.GetType();
        var field = type.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public);
        if (field?.GetValue(w) is T byField) return byField;

        var prop = type.GetProperty(name, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public);
        if (prop?.GetValue(w) is T byProp) return byProp;

        throw new InvalidOperationException($"в окне нет элемента «{name}» типа {typeof(T).Name}");
    }

    private static PendantState Pendant(MainWindow w)
        => (PendantState)typeof(MainWindow)
            .GetField("_pendant", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w)!;

    private static void Call(MainWindow w, string method, params object?[] args)
        => typeof(MainWindow).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(w, args);

    private static void ClickJog(MainWindow w, string tag)
        => typeof(MainWindow).GetMethod("JogNudgeButton_Click", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(w, new object[] { new Button { Tag = tag }, new System.Windows.RoutedEventArgs() });

    private static double Joint1(MainWindow w) => Find<Slider>(w, "Joint1Slider").Value;

    /// <summary>Привод включён, кнопка мёртвой зоны удерживается — рабочий режим JOG.</summary>
    private static void ReadyToJog(MainWindow w)
    {
        Pendant(w).TryServoOn();
        Pendant(w).SetEnableSwitch(EnableSwitchState.On);
    }

    [Fact]
    public void JogButtonsDoNothingWithoutServo()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                double before = Joint1(w);

                // Привод выключен по умолчанию. Раньше кнопка J1+ двигала слайдер и оси,
                // то есть пульт был фиктивным: блокировка стояла только на TCP-JOG.
                ClickJog(w, "J1+");
                Assert.Equal(before, Joint1(w), 9);
                Assert.Contains("приводы выключены", Find<TextBlock>(w, "StatusText").Text);

                ClickJog(w, "J1-");
                Assert.Equal(before, Joint1(w), 9);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void JogButtonsRequireHeldDeadman()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                Find<Slider>(w, "Joint1Slider").Value = 0;
                Pendant(w).TryServoOn();

                // Привод включён, но кнопка мёртвой зоны отпущена — JOG запрещён.
                ClickJog(w, "J1+");
                Assert.Equal(0, Joint1(w), 9);
                Assert.Contains("мёртвой зоны", Find<TextBlock>(w, "StatusText").Text);

                // Удерживаем — движение идёт.
                Pendant(w).SetEnableSwitch(EnableSwitchState.On);
                ClickJog(w, "J1+");
                Assert.True(Joint1(w) > 0, $"J1 остался {Joint1(w)}");
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void JogButtonsRespectSpeedPercent()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var stepCombo = Find<ComboBox>(w, "JogStepComboBox");
                stepCombo.SelectedIndex = 1; // 5°
                Find<Slider>(w, "Joint1Slider").Value = 0;
                ReadyToJog(w);

                Pendant(w).SetJogSpeedPercent(50);
                ClickJog(w, "J1+");
                Assert.Equal(2.5, Joint1(w), 6);

                Pendant(w).SetJogSpeedPercent(10);
                ClickJog(w, "J1+");
                Assert.Equal(3.0, Joint1(w), 6); // 2.5 + 0.5
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void JogSliderRevertsWhenServoIsOff()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var slider = Find<Slider>(w, "Joint1Slider");
                slider.Value = 0;

                // Ручное перетаскивание при выключенном приводе: слайдер обязан вернуться,
                // иначе положение на экране разойдётся с положением робота.
                slider.Value = 25;
                Assert.Equal(0, slider.Value, 9);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void TcpJogRequiresDeadmanToo()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var jog = typeof(MainWindow).GetMethod("JogTcpBy", BindingFlags.NonPublic | BindingFlags.Instance)!;
                Pendant(w).TryServoOn();
                string tcpBefore = TcpX(w);

                // Привод включён, но кнопка мёртвой зоны отпущена — TCP-JOG не двигает робота.
                jog.Invoke(w, new object[] { 10.0, 0.0, 0.0 });
                Assert.Contains("мёртвой зоны", Find<TextBlock>(w, "StatusText").Text);
                Assert.Equal(tcpBefore, TcpX(w));

                Pendant(w).SetEnableSwitch(EnableSwitchState.On);
                jog.Invoke(w, new object[] { 10.0, 0.0, 0.0 });

                // Показание TCP обязано измениться: гейт не должен просто «пропускать» команду
                // вхолостую, и не должен двигать без кнопки.
                string after = TcpX(w);
                Assert.True(after != tcpBefore,
                    $"StatusText: {Find<TextBlock>(w, "StatusText").Text} · до={tcpBefore} после={after}");
                return 0;
            }
            finally { w.Close(); }
        });
    }

    private static string TcpX(MainWindow w) => Find<TextBlock>(w, "TcpXText").Text;

    [Fact]
    public void TeachMoveTypeSelectsOperationKind()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var typeCombo = Find<ComboBox>(w, "TeachMoveTypeComboBox");
                var opsField = typeof(MainWindow).GetField("_programOperations",
                    BindingFlags.NonPublic | BindingFlags.Instance)!;
                var ops = (System.Collections.IList)opsField.GetValue(w)!;
                ops.Clear();

                // MOVJ выбран — запись точки создаёт операцию MoveJ.
                typeCombo.SelectedIndex = 0;
                Call(w, "AddWaypointFromPose", 100.0, 200.0, 300.0, 0.0, 0.0, 0.0);
                Assert.Single(ops);
                Assert.Equal("MoveJ", ((ProgramOperation)ops[0]!).Type);

                // MOVL — операция MoveL.
                ops.Clear();
                typeCombo.SelectedIndex = 1;
                Call(w, "AddWaypointFromPose", 100.0, 200.0, 300.0, 0.0, 0.0, 0.0);
                Assert.Equal("MoveL", ((ProgramOperation)ops[0]!).Type);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void PlayModeBlocksAxisJogButtons()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                ReadyToJog(w);
                double before = Joint1(w);
                ClickJog(w, "J1+");
                Assert.True(Joint1(w) > before, "в MANUAL оси обязаны двигаться");

                // Ключ в PLAY: те же кнопки обязаны остановиться. Иначе режим — декорация.
                Find<ComboBox>(w, "PendantModeComboBox").SelectedIndex = 1;
                Assert.Equal(PendantMode.Play, Pendant(w).Mode);

                double inPlay = Joint1(w);
                ClickJog(w, "J1+");
                Assert.Equal(inPlay, Joint1(w), 9);
                Assert.Contains("PLAY", Find<TextBlock>(w, "StatusText").Text);

                // Выполнение программы режим ограничивать не должен.
                Assert.True(Pendant(w).MotionAllowed);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void EmergencyStopReturnsModeKeyToManual()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                ReadyToJog(w);
                var modeCombo = Find<ComboBox>(w, "PendantModeComboBox");
                modeCombo.SelectedIndex = 1;
                Assert.Equal(PendantMode.Play, Pendant(w).Mode);

                // Аварийный стоп возвращает ядро в MANUAL — ключ обязан последовать за ним,
                // иначе пульт показывает PLAY при фактически ручном режиме.
                Call(w, "EStop_Click", null, new System.Windows.RoutedEventArgs());

                Assert.Equal(PendantMode.Manual, Pendant(w).Mode);
                Assert.Equal(0, modeCombo.SelectedIndex);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void TcpJogNamesTheReasonWhenTargetIsUnreachable()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                // Проверка объёма опирается на паспортный reach робота. Без загруженной
                // модели MaxReachMm неизвестен и проверка честно пропускается — поэтому
                // модель грузим, иначе тест проверял бы ничего.
                var presets = Find<ComboBox>(w, "RobotPresetComboBox");
                presets.SelectedIndex = 1;
                Call(w, "LoadSelectedRobotPreset");
                Assert.NotNull(typeof(MainWindow)
                    .GetField("_currentRobotDef", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .GetValue(w));

                ReadyToJog(w);
                var jog = typeof(MainWindow).GetMethod("JogTcpBy", BindingFlags.NonPublic | BindingFlags.Instance)!;

                // Цель в 100 м — за пределами рабочего объёма. «Нет сходимости» не говорит
                // оператору, что делать; причина обязана быть названа.
                jog.Invoke(w, new object[] { 100000.0, 0.0, 0.0 });

                string status = Find<TextBlock>(w, "StatusText").Text;
                Assert.Contains("TCP-Jog:", status);
                Assert.Contains("рабочего объёма", status);
                return 0;
            }
            finally { w.Close(); }
        });
    }
}