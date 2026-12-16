using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Media.Media3D;
using Xunit;

namespace KengaCAD.CadTests;

/// <summary>
/// 3D-сцена: стартовый вид и клик по полу.
///
/// Повод конкретный: программа открывалась с камерой в 900 мм от нуля координат — то есть
/// показывала базу робота крупным планом, — а любой одиночный клик левой кнопкой начинал
/// тащить базу. Оператор, осматривая ячейку, двигал робота вместо того, чтобы поставить точку.
/// </summary>
public class MainWindowSceneTests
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

    private static T Find<T>(MainWindow w, string name)
    {
        var type = w.GetType();
        var field = type.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public);
        if (field?.GetValue(w) is T byField) return byField;

        var prop = type.GetProperty(name, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public);
        if (prop?.GetValue(w) is T byProp) return byProp;

        throw new InvalidOperationException($"в окне нет элемента «{name}» типа {typeof(T).Name}");
    }

    private static double CamDist(MainWindow w)
        => (double)typeof(MainWindow)
            .GetField("_camDist", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w)!;

    private static Point3D CamTarget(MainWindow w)
        => (Point3D)typeof(MainWindow)
            .GetField("_camTarget", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w)!;

    private static IList Operations(MainWindow w)
        => (IList)typeof(MainWindow)
            .GetField("_programOperations", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w)!;

    [Fact]
    public void StartupCameraShowsWholeCellNotRobotBase()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                // 900 мм — это «нос робота». Вся ячейка с полом 2800×2800 в такой кадр не влезает.
                Assert.True(CamDist(w) > 1400,
                    $"стартовый зум слишком близкий: _camDist={CamDist(w):F0} мм");

                // Камера не должна смотреть в ноль координат: там только база.
                var target = CamTarget(w);
                Assert.True(Math.Abs(target.X) + Math.Abs(target.Y) > 1 ||
                            Math.Abs(target.Z) > 250,
                    $"камера смотрит в базу робота: target=({target.X:F0}, {target.Y:F0}, {target.Z:F0})");
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void ClickOnGroundAddsWaypointInsteadOfMovingRobot()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var ops = Operations(w);
                ops.Clear();

                var baseBefore = (ValueTuple<double, double, double>)typeof(MainWindow)
                    .GetField("_robotBaseCad", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .GetValue(w)!;

                // Одиночный клик по полу — то же, что делает Viewport3D_MouseLeftButtonDown
                // при ClickCount == 1 без Ctrl.
                typeof(MainWindow)
                    .GetMethod("AddWaypointFromScenePoint", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(w, new object[] { new Point3D(600, -300, 0) });

                Assert.Single(ops);

                var baseAfter = (ValueTuple<double, double, double>)typeof(MainWindow)
                    .GetField("_robotBaseCad", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .GetValue(w)!;
                Assert.Equal(baseBefore, baseAfter);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void FitViewIncludesWorkcellObjectsFarFromOrigin()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                double before = CamDist(w);

                // Стол в трёх метрах от базы: вид обязан его учесть, а не обрезать.
                var objects = (IList)typeof(MainWindow)
                    .GetField("_workcellObjects", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .GetValue(w)!;
                objects.Add(new WorkcellObject
                {
                    Name = "Дальний стол",
                    Type = WorkcellType.Table,
                    X = 3000, Y = 0, Z = 0,
                    SizeX = 800, SizeY = 600, SizeZ = 40,
                    Visible = true
                });

                typeof(MainWindow)
                    .GetMethod("FitViewToContent", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(w, Array.Empty<object>());

                Assert.True(CamDist(w) > before,
                    $"камера не отодвинулась под дальний объект: было {before:F0}, стало {CamDist(w):F0}");

                // Центр кадра обязан сместиться к содержимому, а не остаться в нуле.
                Assert.True(CamTarget(w).X > 500, $"центр кадра не учёл объект: X={CamTarget(w).X:F0}");
                return 0;
            }
            finally { w.Close(); }
        });
    }
}
