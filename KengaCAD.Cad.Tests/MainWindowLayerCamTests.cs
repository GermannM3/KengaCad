using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Xunit;

namespace KengaCAD.CadTests;

/// <summary>
/// CAM по слоям в UI: команда CAMLAYERS строит траекторию фрезы по
/// загруженной 3D-модели ячейки и рисует её трубками в 3D-сцене.
/// </summary>
public class MainWindowLayerCamTests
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

    /// <summary>Куб s×s×s от (0,0,0) как WPF-меш.</summary>
    private static MeshGeometry3D BuildCubeMesh(double s)
    {
        var mesh = new MeshGeometry3D();
        void P(double x, double y, double z) => mesh.Positions.Add(new Point3D(x, y, z));
        P(0, 0, 0); P(s, 0, 0); P(s, s, 0); P(0, s, 0);
        P(0, 0, s); P(s, 0, s); P(s, s, s); P(0, s, s);
        void Tri(int a, int b, int c)
        {
            mesh.TriangleIndices.Add(a); mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(c);
        }
        Tri(0, 1, 2); Tri(0, 2, 3);
        Tri(4, 6, 5); Tri(4, 7, 6);
        Tri(0, 5, 1); Tri(0, 4, 5);
        Tri(2, 6, 7); Tri(2, 7, 3);
        Tri(3, 7, 4); Tri(3, 4, 0);
        Tri(1, 5, 6); Tri(1, 6, 2);
        return mesh;
    }

    [Fact]
    public void BuildLayerCamWithoutModelShowsHint()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var w = new MainWindow();
            try
            {
                Invoke(w, "BuildLayerCam");

                var status = Field(w, "StatusText") as TextBlock;
                Assert.NotNull(status);
                Assert.Contains("нет загруженной", status!.Text);

                var overlay = Field(w, "CamOverlay3D") as ModelVisual3D;
                Assert.NotNull(overlay);
                Assert.Empty(overlay!.Children);
            }
            finally { w.Close(); }
            return 0;
        });
    }

    [Fact]
    public void BuildLayerCamWithMeshCreatesVisual()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var w = new MainWindow();
            try
            {
                var obj = new WorkcellObject
                {
                    Name = "cam-test",
                    Type = WorkcellType.ImportedMesh,
                    X = 500,
                    Y = 0,
                    Z = 0,
                    CollisionMesh = BuildCubeMesh(100)
                };
                var list = Field(w, "_workcellObjects") as IList;
                Assert.NotNull(list);
                list!.Add(obj);

                Invoke(w, "BuildLayerCam");

                var overlay = Field(w, "CamOverlay3D") as ModelVisual3D;
                Assert.NotNull(overlay);
                Assert.NotEmpty(overlay!.Children);

                var status = Field(w, "StatusText") as TextBlock;
                Assert.NotNull(status);
                Assert.Contains("CAM:", status!.Text);
            }
            finally { w.Close(); }
            return 0;
        });
    }

    [Fact]
    public void BuildLayerCamTwiceReplacesVisual()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var w = new MainWindow();
            try
            {
                var list = Field(w, "_workcellObjects") as IList;
                Assert.NotNull(list);
                list!.Add(new WorkcellObject
                {
                    Name = "cam-test",
                    Type = WorkcellType.ImportedMesh,
                    X = 500, Y = 0, Z = 0,
                    CollisionMesh = BuildCubeMesh(100)
                });

                Invoke(w, "BuildLayerCam");
                var overlay = Field(w, "CamOverlay3D") as ModelVisual3D;
                Assert.NotNull(overlay);
                int first = overlay!.Children.Count;
                Assert.True(first > 0);

                Invoke(w, "BuildLayerCam");
                Assert.Equal(first, overlay.Children.Count); // старый визуал заменён, не удвоен
            }
            finally { w.Close(); }
            return 0;
        });
    }

    [Fact]
    public void CamParamsDialog_PopulatesModels()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var models = new List<WorkcellObject>
            {
                new WorkcellObject { Name = "cube-a", Type = WorkcellType.ImportedMesh, CollisionMesh = BuildCubeMesh(50) },
                new WorkcellObject { Name = "cube-b", Type = WorkcellType.ImportedMesh, CollisionMesh = BuildCubeMesh(80) }
            };
            var dlg = new CamParamsDialog(models);
            try
            {
                var box = typeof(CamParamsDialog).GetField("ModelBox",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                    .GetValue(dlg) as System.Windows.Controls.ComboBox;
                Assert.NotNull(box);
                Assert.Equal(2, box!.Items.Count);
                Assert.Equal(0, box.SelectedIndex);
            }
            finally { dlg.Close(); }
            return 0;
        });
    }

    [Fact]
    public void RunCamDialogWithoutModelShowsHint()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var w = new MainWindow();
            try
            {
                Invoke(w, "RunCamDialog");
                var status = Field(w, "StatusText") as TextBlock;
                Assert.NotNull(status);
                Assert.Contains("нет загруженной", status!.Text);
            }
            finally { w.Close(); }
            return 0;
        });
    }

    [Fact]
    public void BuildLayerCamCore_LargerStepZFewerPoints()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var w = new MainWindow();
            try
            {
                var obj = new WorkcellObject
                {
                    Name = "cam-core",
                    Type = WorkcellType.ImportedMesh,
                    X = 500, Y = 0, Z = 0,
                    CollisionMesh = BuildCubeMesh(100)
                };

                var core = typeof(MainWindow).GetMethod("BuildLayerCamCore",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
                var overlay = Field(w, "CamOverlay3D") as ModelVisual3D;
                Assert.NotNull(overlay);

                // Мелкий шаг по Z → больше слоёв → больше точек траектории.
                core.Invoke(w, new object[] { obj, new KengaCAD.Core.CamLayerParams { StepZ = 1 } });
                int fine = overlay!.Children.Count;
                Assert.True(fine > 0);

                // Крупный шаг по Z → меньше слоёв → меньше точек.
                core.Invoke(w, new object[] { obj, new KengaCAD.Core.CamLayerParams { StepZ = 20 } });
                int coarse = overlay.Children.Count;
                Assert.True(coarse > 0);
                Assert.True(coarse < fine, $"крупный шаг ({coarse}) должен давать меньше точек, чем мелкий ({fine})");
            }
            finally { w.Close(); }
            return 0;
        });
    }
}