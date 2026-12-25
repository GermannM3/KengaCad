using KengaCAD.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Media;
using SkiaSharp;
using Xunit;

namespace KengaCAD.CadTests;

/// <summary>
/// Проверка реального UI-пути «контур чертежа → программа», а не только ядра.
///
/// Зачем: ядро покрыто тестов, но связка живёт в приватных методах MainWindow — и именно там
/// ломались вещи, невидимые для юнит-тестов ядра: настройки панели не доходили до экспорта,
/// компенсация не применялась к программе, перенос в рабочую плоскость терялся. Здесь окно
/// создаётся, панель заполняется, приватные методы вызываются так же, как их вызывает пользователь.
/// </summary>
public class MainWindowContourPipelineTests
{
    private static T Run<T>(Func<T> action)
    {
        // WPF-окно обязано создаваться в потоке с STA. Заводим свой поток с явным STA:
        // xUnit выделяет потоки сам, и apartment state там не контролируется.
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

    private static MainWindow CreateWindow()
    {
        EnsureAppResources();
        return new MainWindow();
    }

    /// <summary>
    /// Ресурсы темы лежат в App.xaml, а тестовый проект приложение не запускает:
    /// без них StaticResource в MainWindow.xaml не находится и окно не создаётся.
    /// InitializeComponent грузит BAML в Application.Current.Resources без запуска приложения.
    /// </summary>
    private static void EnsureAppResources() => WpfTestApp.Ensure();

    private static void SetEntities(MainWindow w, params CadEntity[] entities)
    {
        var field = typeof(MainWindow).GetField("_entities", BindingFlags.NonPublic | BindingFlags.Instance)
                    ?? throw new InvalidOperationException("поле _entities не найдено");
        if (field.GetValue(w) is not EntityCollection collection)
            throw new InvalidOperationException("_entities не коллекция");
        collection.Clear();
        collection.AddRange(entities);
    }

    /// <summary>
    /// Поиск элемента окна. x:Name компилируется в поле, а не в свойство, поэтому
    /// поле проверяется первым; тип возвращается дженериком, чтобы не приводить вручную.
    /// Ограничения на базовый тип нет: TextBlock — не Control, а FrameworkElement.
    /// </summary>
    private static T Find<T>(MainWindow w, string name)
    {
        var type = w.GetType();
        var field = type.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public);
        if (field?.GetValue(w) is T byField) return byField;

        var prop = type.GetProperty(name, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public);
        if (prop?.GetValue(w) is T byProp) return byProp;

        throw new InvalidOperationException($"в окне нет элемента «{name}» типа {typeof(T).Name}");
    }

    private static void SetText(MainWindow w, string name, string text)
        => Find<System.Windows.Controls.TextBox>(w, name).Text = text;

    private static void SelectCombo(MainWindow w, string name, int index)
        => Find<System.Windows.Controls.ComboBox>(w, name).SelectedIndex = index;

    private static void SelectStep(MainWindow w, string step)
    {
        var cb = Find<System.Windows.Controls.ComboBox>(w, "ContourStepComboBox");
        for (int i = 0; i < cb.Items.Count; i++)
        {
            if (((ComboBoxItem)cb.Items[i]).Content?.ToString() == step)
            {
                cb.SelectedIndex = i;
                return;
            }
        }
        throw new InvalidOperationException($"в шаге дискретизации нет варианта «{step}»");
    }

    private static List<TrajectoryPoint> CallTrajectory(MainWindow w)
        => (List<TrajectoryPoint>)typeof(MainWindow)
            .GetMethod("BuildContourTrajectory", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(w, null)!;

    private static void CallBuildProgram(MainWindow w)
        => typeof(MainWindow).GetMethod("BuildProgramFromContour",
            BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(w, null);

    private static List<ProgramWaypoint> Waypoints(MainWindow w)
        => typeof(MainWindow).GetField("_programWaypoints", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w)! is System.Collections.IEnumerable e
            ? e.Cast<ProgramWaypoint>().ToList()
            : throw new InvalidOperationException("_programWaypoints не перечисляем");

    private static List<ProgramOperation> Operations(MainWindow w)
        => typeof(MainWindow).GetField("_programOperations", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w)! is System.Collections.IEnumerable e
            ? e.Cast<ProgramOperation>().ToList()
            : throw new InvalidOperationException("_programOperations не перечисляем");

    private static Point2D P(double x, double y) => new(x, y);

    private static PolylineEntity Square() => new(
        new List<Point2D> { P(0, 0), P(100, 0), P(100, 100), P(0, 100) },
        CadColor.FromRgb(255, 255, 255), "0", isClosed: true);

    [Fact]
    public void EmptyDrawingProducesNoPoints()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try {
            SetEntities(w);
            Assert.Empty(CallTrajectory(w));
            return 0;
            } finally { w.Close(); }
        });
    }

    [Fact]
    public void ClosedSquareOnXYClosesTheLoop()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try {
            SetEntities(w, Square());
            SelectCombo(w, "WorkPlaneComboBox", 0);
            SelectStep(w, "10");
            SetText(w, "ContourCompensationTextBox", "0");

            var traj = CallTrajectory(w);

            Assert.True(traj.Count >= 4, $"точек {traj.Count}");
            var first = traj[0];
            var last = traj[^1];
            // Замкнутый контур обязан вернуться в старт: иначе в контроллере остаётся щель.
            Assert.True(Math.Abs(first.X - last.X) < 1e-3 && Math.Abs(first.Y - last.Y) < 1e-3,
                $"старт ({first.X},{first.Y}) ≠ финиш ({last.X},{last.Y})");
            return 0;
            } finally { w.Close(); }
        });
    }

    [Fact]
    public void CompensationShiftsTheWholeContour()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try {
            SetEntities(w, Square());
            SelectCombo(w, "WorkPlaneComboBox", 0);
            SelectStep(w, "10");

            SetText(w, "ContourCompensationTextBox", "0");
            var plain = CallTrajectory(w);
            SetText(w, "ContourCompensationTextBox", "5");
            var shifted = CallTrajectory(w);

            Assert.NotEmpty(plain);
            Assert.NotEmpty(shifted);
            double minPlain = plain.Min(p => Math.Min(p.X, p.Y));
            double minShift = shifted.Min(p => Math.Min(p.X, p.Y));
            // Наружу для CCW-обхода: минимальная координата должна уменьшиться примерно на 5 мм.
            Assert.True(minShift < minPlain - 4.0, $"было {minPlain}, стало {minShift}");
            return 0;
            } finally { w.Close(); }
        });
    }

    [Fact]
    public void BuildProgramProducesMoveJApproachAndMoveLBody()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try {
            SetEntities(w, Square());
            SelectCombo(w, "WorkPlaneComboBox", 0);
            SelectStep(w, "10");
            SetText(w, "ContourCompensationTextBox", "0");

            CallBuildProgram(w);

            var wps = Waypoints(w);
            var ops = Operations(w);
            Assert.NotEmpty(wps);
            Assert.Equal(wps.Count, ops.Count);
            Assert.Equal("MoveJ", ops[0].Type);
            Assert.All(ops.Skip(1), op => Assert.Equal("MoveL", op.Type));
            return 0;
            } finally { w.Close(); }
        });
    }

    [Fact]
    public void ToolAttitudeReachesEveryWaypoint()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try {
            SetEntities(w, Square());
            SelectCombo(w, "WorkPlaneComboBox", 0);
            SelectCombo(w, "ToolAttitudeComboBox", 1); // Вниз (−Z мира)
            SelectStep(w, "10");
            SetText(w, "ContourCompensationTextBox", "0");

            CallBuildProgram(w);

            var wps = Waypoints(w);
            Assert.NotEmpty(wps);
            // Ориентация инструмента обязана дожить до точек программы, а не потеряться.
            Assert.All(wps, p => Assert.Equal(wps[0].Rx, p.Rx, 6));
            Assert.NotEqual(0, wps[0].Rx);
            return 0;
            } finally { w.Close(); }
        });
    }

    [Fact]
    public void WallPlaneMapsDrawingVToMinusWorldZ()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try {
            SetEntities(w, new LineEntity(P(0, 0), P(0, 200), CadColor.FromRgb(255, 255, 255), "0"));
            SelectCombo(w, "WorkPlaneComboBox", 1); // XZ — стена
            SelectStep(w, "10");
            SetText(w, "ContourCompensationTextBox", "0");

            var traj = CallTrajectory(w);

            Assert.True(traj.Count >= 2);
            Assert.Equal(0, traj[0].X, 6);
            Assert.Equal(0, traj[0].Y, 6);
            Assert.Equal(0, traj[0].Z, 6);
            // V чертежа 200 уходит в −Z мира: иначе чертёж висел бы вверх ногами.
            Assert.Equal(-200, traj[^1].Z, 6);
            return 0;
            } finally { w.Close(); }
        });
    }

    [Fact]
    public void BrokenCompensationInputFallsBackToZero()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try {
            SetEntities(w, Square());
            SelectCombo(w, "WorkPlaneComboBox", 0);
            SelectStep(w, "10");

            SetText(w, "ContourCompensationTextBox", "мусор");
            var garbage = CallTrajectory(w);
            SetText(w, "ContourCompensationTextBox", "0");
            var zero = CallTrajectory(w);

            Assert.Equal(zero.Count, garbage.Count);
            for (int i = 0; i < zero.Count; i++)
            {
                Assert.Equal(zero[i].X, garbage[i].X, 9);
                Assert.Equal(zero[i].Y, garbage[i].Y, 9);
            }
            return 0;
            } finally { w.Close(); }
        });
    }

    [Fact]
    public void ApproachFieldAddsLiftPointsToTheProgram()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                SetEntities(w, Square());
                SelectCombo(w, "WorkPlaneComboBox", 0);
                SelectStep(w, "10");
                SetText(w, "ContourCompensationTextBox", "0");

                SetText(w, "ContourApproachTextBox", "0");
                CallBuildProgram(w);
                var noApproach = Waypoints(w).Count;

                SetText(w, "ContourApproachTextBox", "12");
                CallBuildProgram(w);
                var withApproach = Waypoints(w);

                // Подход и отход — ровно две дополнительные точки.
                Assert.Equal(noApproach + 2, withApproach.Count);
                Assert.Equal(12, withApproach[0].Z, 6);
                Assert.Equal(12, withApproach[^1].Z, 6);
                // Нумерация обязана быть сквозной: контроллер не примет две точки с одним номером.
                Assert.Equal(Enumerable.Range(1, withApproach.Count), withApproach.Select(p => p.Index));
                var ops = Operations(w);
                Assert.Equal(ops.Count, withApproach.Count);
                Assert.Equal("MoveJ", ops[0].Type);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void NegativeApproachIsIgnored()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                SetEntities(w, Square());
                SelectCombo(w, "WorkPlaneComboBox", 0);
                SelectStep(w, "10");
                SetText(w, "ContourCompensationTextBox", "0");

                SetText(w, "ContourApproachTextBox", "0");
                CallBuildProgram(w);
                var zero = Waypoints(w).Count;

                SetText(w, "ContourApproachTextBox", "-30");
                CallBuildProgram(w);
                var negative = Waypoints(w).Count;

                // Отрицательная высота уводила бы горелку в материал — такой подход не строим.
                Assert.Equal(zero, negative);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void PendantBlocksJogAndSimulationWhenServoIsOff()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var ensure = typeof(MainWindow).GetMethod("EnsurePendantReady",
                    BindingFlags.NonPublic | BindingFlags.Instance)!;

                // Привод выключен по умолчанию — движение запрещено.
                Assert.False((bool)ensure.Invoke(w, new object[] { "Симуляция" })!);
                var status = Find<System.Windows.Controls.TextBlock>(w, "StatusText").Text;
                Assert.Contains("SERVO ON", status);

                // Включаем привод тем же обработчиком, что и кнопка.
                typeof(MainWindow).GetMethod("ServoToggle_Click", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(w, new object[] { null!, new System.Windows.RoutedEventArgs() });
                Assert.True((bool)ensure.Invoke(w, new object[] { "Симуляция" })!);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void EmergencyStopKillsServoAndBlocksMotion()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var ensure = typeof(MainWindow).GetMethod("EnsurePendantReady",
                    BindingFlags.NonPublic | BindingFlags.Instance)!;
                var click = typeof(MainWindow).GetMethod("ServoToggle_Click",
                    BindingFlags.NonPublic | BindingFlags.Instance)!;
                var estop = typeof(MainWindow).GetMethod("EStop_Click",
                    BindingFlags.NonPublic | BindingFlags.Instance)!;
                var invokeClick = new System.Action<object>(target =>
                    click.Invoke(target, new object[] { null!, new System.Windows.RoutedEventArgs() }));

                invokeClick(w);
                Assert.True((bool)ensure.Invoke(w, new object[] { "JOG" })!);

                estop.Invoke(w, new object[] { null!, new System.Windows.RoutedEventArgs() });

                Assert.False((bool)ensure.Invoke(w, new object[] { "JOG" })!);
                // Аварийный стоп гасит привод: без сброса SERVO ON не включается.
                invokeClick(w);
                Assert.False((bool)ensure.Invoke(w, new object[] { "JOG" })!);

                // Сброс кнопки не поднимает привод сам — нужно отдельное SERVO ON.
                estop.Invoke(w, new object[] { null!, new System.Windows.RoutedEventArgs() });
                Assert.False((bool)ensure.Invoke(w, new object[] { "JOG" })!);
                invokeClick(w);
                Assert.True((bool)ensure.Invoke(w, new object[] { "JOG" })!);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void ValidationBuildsProgramFromContourInsteadOfReportingOkOnNothing()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                // Пустая программа + контур на чертеже. Раньше «Проверка» отдавала «OK»,
                // ничего не посмотрев: валидация получала пустой список точек.
                SetEntities(w, Square());
                SelectCombo(w, "WorkPlaneComboBox", 0);
                SelectStep(w, "10");
                SetText(w, "ContourCompensationTextBox", "0");
                SetText(w, "ContourApproachTextBox", "0");

                Assert.Empty(Waypoints(w));

                var validate = typeof(MainWindow).GetMethod("RunProgramValidation",
                    BindingFlags.NonPublic | BindingFlags.Instance)!;
                validate.Invoke(w, null);

                Assert.NotEmpty(Waypoints(w));
                var status = Find<System.Windows.Controls.TextBlock>(w, "StatusText").Text;
                Assert.Contains("Проверка:", status);
                // В журнале обязано быть видно, сколько точек реально проверено.
                Assert.Contains("Точек проверено", OutputText(w));
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void ValidationWithoutDrawingSaysThereIsNothingToCheck()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                SetEntities(w);

                var validate = typeof(MainWindow).GetMethod("RunProgramValidation",
                    BindingFlags.NonPublic | BindingFlags.Instance)!;
                validate.Invoke(w, null);

                Assert.Empty(Waypoints(w));
                Assert.Contains("Нечего проверять", Find<System.Windows.Controls.TextBlock>(w, "StatusText").Text);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    /// <summary>Журнал вывода: AppendOutput пишет строки в OutputListBox.</summary>
    private static string OutputText(MainWindow w)
    {
        var box = Find<System.Windows.Controls.ListBox>(w, "OutputListBox");
        return string.Join("\n", box.Items.Cast<object>().Select(i => i?.ToString() ?? ""));
    }

    [Fact]
    public void ContourReportNamesDefectsBeforeExport()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                // «Бабочка»: самопересекающийся контур. До экспорта на контроллер такой дефект
                // должен называться в журнале, а не всплывать отказом пульта в цеху.
                SetEntities(w, new PolylineEntity(
                    new List<Point2D> { P(0, 0), P(100, 100), P(100, 0), P(0, 100) },
                    CadColor.FromRgb(255, 255, 255), "0", isClosed: true));
                SelectCombo(w, "WorkPlaneComboBox", 0);
                SelectStep(w, "10");
                SetText(w, "ContourCompensationTextBox", "0");
                SetText(w, "ContourApproachTextBox", "0");

                CallBuildProgram(w);

                var log = OutputText(w);
                Assert.Contains("Контур:", log);
                Assert.Contains("Самопересечени", log);
                Assert.Contains("Замечаний по контуру", Find<System.Windows.Controls.TextBlock>(w, "StatusText").Text);

                // Чистый контур отчёта не пугает: замечаний нет — и в статусе, и в журнале.
                SetEntities(w, Square());
                CallBuildProgram(w);
                Assert.DoesNotContain("Замечаний по контуру",
                    Find<System.Windows.Controls.TextBlock>(w, "StatusText").Text);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void FinerStepMeansMorePoints()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
            SetEntities(w, Square());
            SelectCombo(w, "WorkPlaneComboBox", 0);
            SetText(w, "ContourCompensationTextBox", "0");

            SelectStep(w, "25");
            var coarse = CallTrajectory(w).Count;
            SelectStep(w, "1");
            var fine = CallTrajectory(w).Count;

            Assert.True(fine > coarse * 3, $"шаг 25 → {coarse}, шаг 1 → {fine}");
            return 0;
            } finally { w.Close(); }
        });
    }

    [Fact]
    public void BuildProgramSyncsProgramIntoDocument()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                SetEntities(w, Square());
                SelectCombo(w, "WorkPlaneComboBox", 0);
                SelectStep(w, "10");
                SetText(w, "ContourCompensationTextBox", "0");
                SetText(w, "ContourApproachTextBox", "0");

                CallBuildProgram(w);

                var doc = (CadDocument)typeof(MainWindow)
                    .GetField("_document", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .GetValue(w)!;
                Assert.True(doc.ProgramWaypoints.Count > 0, "программа не записана в документ");
                Assert.Equal(Waypoints(w).Count, doc.ProgramWaypoints.Count);
                Assert.Equal(Operations(w).Count, doc.ProgramOperations.Count);
                return 0;
            }
            finally { w.Close(); }
        });
    }
}
