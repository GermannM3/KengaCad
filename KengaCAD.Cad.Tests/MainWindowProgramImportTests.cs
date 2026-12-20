using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Controls;
using Xunit;

namespace KengaCAD.CadTests;

/// <summary>
/// Кнопка «PRG→» обязана быть не картинкой: разбор файла контроллера и загрузка
/// точек/операций в ячейку проверяется в реальном окне (reflection), потому что
/// именно здесь раньше легко было оставить «кнопку без функционала».
/// </summary>
public class MainWindowProgramImportTests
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

    private static MainWindow CreateWindow()
    {
        WpfTestApp.Ensure();
        return new MainWindow();
    }

    private static object? Field(MainWindow w, string name)
        => typeof(MainWindow).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)?
            .GetValue(w);

    private static void Invoke(MainWindow w, string method, params object?[] args)
        => typeof(MainWindow).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(w, args);

    /// <summary>Все элементы заданного типа в логическом дереве (включая невыбранные вкладки).</summary>
    private static List<T> LogicalChildren<T>(System.Windows.DependencyObject root) where T : class
    {
        var found = new List<T>();
        void Walk(System.Windows.DependencyObject node)
        {
            foreach (var child in System.Windows.LogicalTreeHelper.GetChildren(node))
            {
                if (child is not System.Windows.DependencyObject dep) continue;
                if (dep is T match) found.Add(match);
                Walk(dep);
            }
        }
        Walk(root);
        return found;
    }

    [Fact]
    public void RibbonHasImportProgramButton()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                // Ищем кнопку по Tag: если Tag потерялся, функционал недоступен пользователю.
                var buttons = LogicalChildren<Button>(w);
                var import = buttons.FirstOrDefault(b => (b.Tag as string) == "IMPORTPRG");
                Assert.NotNull(import);
                Assert.False(string.IsNullOrWhiteSpace(import!.Content?.ToString()),
                    "у кнопки PRG→ нет подписи");
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void RibbonHasToolCalibrationButton()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var buttons = LogicalChildren<Button>(w);
                var calib = buttons.FirstOrDefault(b => (b.Tag as string) == "CALIBTCP");
                Assert.NotNull(calib);
                Assert.False(string.IsNullOrWhiteSpace(calib!.Content?.ToString()));
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void ApplyToolCalibrationRegistersFrameAndSelectsIt()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                typeof(MainWindow).GetMethod("ApplyToolCalibration",
                        BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(w, new object[] { "TOOL_NEEDLE", 12.5, -7.0, 220.0 });

                var frames = (System.Collections.IDictionary)Field(w, "_toolFrames")!;
                Assert.True(frames.Contains("TOOL_NEEDLE"));
                Assert.Equal(220.0, ((ValueTuple<double, double, double>)frames["TOOL_NEEDLE"]!).Item3, 6);

                // Инструмент обязан стать выбранным, иначе калибровка ни на что не влияет.
                var combo = (ComboBox)Field(w, "ToolFrameComboBox")!;
                Assert.Equal("TOOL_NEEDLE", combo.SelectedItem?.ToString());

                // И смещение обязано читаться тем же путём, что и у готовых систем.
                var offset = typeof(MainWindow)
                    .GetProperty("SelectedToolOffset", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .GetValue(w);
                var tuple = (ValueTuple<double, double, double>)offset!;
                Assert.Equal(12.5, tuple.Item1, 6);
                Assert.Equal(220.0, tuple.Item3, 6);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void ApplyImportedProgramFillsWaypointsAndOperations()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var program = new ControllerProgram
                {
                    Brand = "yaskawa",
                    Waypoints = new List<ProgramWaypoint>
                    {
                        new() { Index = 1, X = 10, Y = 20, Z = 300, Speed = 80 },
                        new() { Index = 2, X = 40, Y = 50, Z = 300, Speed = 80 },
                    },
                    Operations = new List<ProgramOperation>
                    {
                        new() { Index = 1, Type = "MoveJ", WaypointIndex = 1, ZonePercent = -1 },
                        new() { Index = 2, Type = "MoveL", WaypointIndex = 2, Speed = 80, ZonePercent = 30 },
                    }
                };

                Invoke(w, "ApplyImportedProgram", program);

                var wps = (System.Collections.IList)Field(w, "_programWaypoints")!;
                var ops = (System.Collections.IList)Field(w, "_programOperations")!;
                Assert.Equal(2, wps.Count);
                Assert.Equal(2, ops.Count);
                Assert.Equal("MoveL", ((ProgramOperation)ops[1]!).Type);
                Assert.Equal(30, ((ProgramOperation)ops[1]!).ZonePercent, 6);

                // Операции обязаны отразиться в сетке, иначе импорт невидим пользователю.
                var grid = (DataGrid)Field(w, "OperationsGrid")!;
                Assert.Equal(2, grid.Items.Count);

                // Импорт обязан переключить выбор на первую точку.
                Assert.Equal(0, Convert.ToInt32(Field(w, "_selectedWaypointIndex")));
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void ImportControllerProgramFileReachesTheCell()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                // Реальный файл Yaskawa: импорт через ядро + загрузка в ячейку.
                string path = Path.Combine(Path.GetTempPath(),
                    "kengacad_ui_import_" + Guid.NewGuid().ToString("N") + ".jbi");
                try
                {
                    var wps = new List<ProgramWaypoint>
                    {
                        new() { Index = 1, X = 0, Y = 0, Z = 300 },
                        new() { Index = 2, X = 100, Y = 0, Z = 300 },
                        new() { Index = 3, X = 200, Y = 0, Z = 300 },
                    };
                    var ops = new List<ProgramOperation>
                    {
                        new() { Index = 1, Type = "MoveL", WaypointIndex = 1, ZonePercent = 0 },
                        new() { Index = 2, Type = "MoveL", WaypointIndex = 2, Speed = 80, ZonePercent = 25 },
                        new() { Index = 3, Type = "MoveL", WaypointIndex = 3, ZonePercent = 0 },
                    };
                    Assert.True(ProgramExporter.Export("yaskawa", wps, ops, path, blendPercent: 0));

                    var program = ControllerProgramImporter.TryParse(path, out var p) ? p : null;
                    Assert.NotNull(program);
                    Invoke(w, "ApplyImportedProgram", program!);

                    var grid = (DataGrid)Field(w, "OperationsGrid")!;
                    Assert.Equal(3, grid.Items.Count);
                    Assert.Contains("Импорт", ((TextBlock)Field(w, "StatusText")!).Text);
                }
                finally { try { File.Delete(path); } catch { } }
                return 0;
            }
            finally { w.Close(); }
        });
    }
}
