using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Controls;
using Xunit;

namespace KengaCAD.CadTests;

/// <summary>
/// Интеграция симуляции Sprint 07 в UI: IO-события программы дублируются
/// в виртуальный ПЛК, конвейер ячейки анимируется через класс Conveyor ядра,
/// время симуляции показывается оператору.
/// </summary>
public class MainWindowSimulationIntegrationTests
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

    private static object? Field(MainWindow w, string name)
        => typeof(MainWindow).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)?
            .GetValue(w);

    private static void Invoke(MainWindow w, string method, params object?[] args)
        => typeof(MainWindow).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(w, args);

    [Fact]
    public void IoEventWritesToVirtualPlc()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var w = new MainWindow();
            try
            {
                var plc = Field(w, "_plc") as VirtualPlc;
                Assert.NotNull(plc);

                // DO-событие пишется в выход ПЛК
                Invoke(w, "ApplyIoEvent", "IO DO3=1");
                Assert.True(plc!.GetOutput("DO3"));

                Invoke(w, "ApplyIoEvent", "IO DO3=0");
                Assert.False(plc.GetOutput("DO3"));

                // DI-событие пишется во вход ПЛК
                Invoke(w, "ApplyIoEvent", "IO DI1=1");
                Assert.True(plc.GetInput("DI1"));

                Invoke(w, "ApplyIoEvent", "IO DI1=0");
                Assert.False(plc.GetInput("DI1"));
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void IoEventStillUpdatesSignalsGrid()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var w = new MainWindow();
            try
            {
                var signals = Field(w, "_ioSignals") as IList;
                Assert.NotNull(signals);

                // DO3 есть в стартовом наборе сигналов
                Invoke(w, "ApplyIoEvent", "IO DO3=1");
                var sig = signals!.Cast<object>()
                    .FirstOrDefault(s => s.GetType().GetProperty("Name")?.GetValue(s)?.ToString() == "DO3");
                Assert.NotNull(sig);
                var value = (bool)sig!.GetType().GetProperty("Value")!.GetValue(sig)!;
                Assert.True(value);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void ShowPlcStateDoesNotCrash()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var w = new MainWindow();
            try
            {
                var plc = Field(w, "_plc") as VirtualPlc;
                plc!.SetOutput("DO1", true);
                plc.SetInput("DI1", true);
                plc.SetRegister("R1", 42);

                // Метод должен отработать без исключения на непустом ПЛК
                Invoke(w, "ShowPlcState");

                // И на пустом
                plc.Clear();
                Invoke(w, "ShowPlcState");
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void InitConveyorSimulationWithoutConveyorKeepsNull()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var w = new MainWindow();
            try
            {
                // В демо-ячейке конвейера нет — симуляция конвейера не создаётся
                Invoke(w, "InitConveyorSimulation");
                Assert.Null(Field(w, "_simConveyor"));
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void InitConveyorSimulationWithConveyorCreatesItems()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var w = new MainWindow();
            try
            {
                // Добавляем конвейер в ячейку
                var objects = Field(w, "_workcellObjects") as IList;
                Assert.NotNull(objects);
                var conveyor = WorkcellObject.CreateConveyor(500, -400);
                objects!.Add(conveyor);

                Invoke(w, "InitConveyorSimulation");

                var simConveyor = Field(w, "_simConveyor") as Conveyor;
                Assert.NotNull(simConveyor);
                Assert.Equal(3, simConveyor!.Items.Count);

                // Визуалы созданы для каждого объекта
                var visuals = Field(w, "_conveyorItemVisuals") as IDictionary;
                Assert.NotNull(visuals);
                Assert.Equal(3, visuals!.Count);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void ResetSimulationClearsConveyorAndTime()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var w = new MainWindow();
            try
            {
                // Часы симуляции (ядро) существуют и сбрасываются вместе с симуляцией
                var clock = Field(w, "_simClock") as SimulationClock;
                Assert.NotNull(clock);
                var timeText = Field(w, "SimTimeText") as TextBlock;
                Assert.NotNull(timeText);

                Invoke(w, "ResetSimulation");

                Assert.Null(Field(w, "_simConveyor"));
                Assert.Equal("0.0 с", timeText!.Text);
                Assert.Equal(0, clock!.ElapsedMs, 3);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void SimSpeedComboStillDrivesFactorAfterIntegration()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var w = new MainWindow();
            try
            {
                var combo = (ComboBox)Field(w, "SimSpeedComboBox")!;
                Assert.NotNull(combo);
                combo.SelectedIndex = 4; // 4×
                Assert.Equal(4.0, (double)Field(w, "_simSpeedFactor")!, 6);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void SensorTriggerWritesPlcInput()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var w = new MainWindow();
            try
            {
                var objects = Field(w, "_workcellObjects") as IList;
                Assert.NotNull(objects);
                // Конвейер: X=500, длина 2000 → EndX=1500; датчик S1 на X=1400
                objects!.Add(WorkcellObject.CreateConveyor(500, -400));

                Invoke(w, "InitConveyorSimulation");

                var simConveyor = Field(w, "_simConveyor") as Conveyor;
                var plc = Field(w, "_plc") as VirtualPlc;
                Assert.NotNull(simConveyor);
                Assert.NotNull(plc);

                // Изначально датчик не сработал: детали далеко (X ≤ 100)
                Assert.False(plc!.GetInput("DI3"));

                // Деталь подъезжает к датчику
                var item = simConveyor!.FindItem("Деталь 3");
                Assert.NotNull(item);
                item!.X = 1400;

                Invoke(w, "UpdateSensorSignals");

                // Передний фронт: DI3=1 в ПЛК
                Assert.True(plc.GetInput("DI3"));
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void SensorReleaseClearsPlcInput()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var w = new MainWindow();
            try
            {
                var objects = Field(w, "_workcellObjects") as IList;
                objects!.Add(WorkcellObject.CreateConveyor(500, -400));

                Invoke(w, "InitConveyorSimulation");

                var simConveyor = Field(w, "_simConveyor") as Conveyor;
                var plc = Field(w, "_plc") as VirtualPlc;

                var item = simConveyor!.FindItem("Деталь 3")!;

                // Срабатывание
                item.X = 1400;
                Invoke(w, "UpdateSensorSignals");
                Assert.True(plc!.GetInput("DI3"));

                // Деталь уехала из зоны датчика
                item.X = 100;
                Invoke(w, "UpdateSensorSignals");

                // Спад: DI3=0
                Assert.False(plc.GetInput("DI3"));
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void SensorNotTriggeredWhenNoConveyor()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var w = new MainWindow();
            try
            {
                // Без конвейера в ячейке UpdateSensorSignals не падает
                Invoke(w, "UpdateSensorSignals");

                var sensors = Field(w, "_simSensors") as IList;
                Assert.NotNull(sensors);
                Assert.Equal(0, sensors!.Count);
                return 0;
            }
            finally { w.Close(); }
        });
    }
}