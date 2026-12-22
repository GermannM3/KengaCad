using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.CadTests;

/// <summary>
/// Слои в окне: менеджер слоёв документа — источник истины для комбобокса,
/// кнопки ленты переключают видимость/заморозку/блокировку текущего слоя,
/// скрытые и заблокированные сущности не выбираются.
/// </summary>
public class MainWindowLayerTests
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

    private static T Field<T>(MainWindow w, string name)
    {
        var field = typeof(MainWindow).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)
                    ?? throw new InvalidOperationException($"поле {name} не найдено");
        return (T)field.GetValue(w)!;
    }

    private static void Call(MainWindow w, string method, params object?[] args)
    {
        var mi = typeof(MainWindow).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)
                 ?? throw new InvalidOperationException($"метод {method} не найден");
        mi.Invoke(w, args);
    }

    [Fact]
    public void ComboShowsDocumentLayers()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var doc = Field<CadDocument>(w, "_document");
                Assert.True(doc.Layers.Exists("0"));
                Assert.True(doc.Layers.Exists("Dimensions"));
                Assert.True(doc.Layers.Exists("Text"));
                Assert.True(doc.Layers.Exists("Hidden"));

                var combo = Field<System.Windows.Controls.ComboBox>(w, "LayerComboBox");
                var names = combo.Items.Cast<object>().Select(o => o.ToString()).ToList();
                Assert.Contains("Dimensions", names);
                Assert.Contains("Text", names);
                Assert.Contains("Hidden", names);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void LayerNewAddsLayerToDocument()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var doc = Field<CadDocument>(w, "_document");
                int before = doc.Layers.Count;

                Call(w, "LayerNew");

                Assert.Equal(before + 1, doc.Layers.Count);
                Assert.Equal(doc.Layers.Current, Field<string>(w, "_currentLayer"));
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void ToggleVisibleHidesLayerEntitiesFromHitTest()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var doc = Field<CadDocument>(w, "_document");
                doc.Layers.Add("Скрытый");
                doc.Entities.Add(new LineEntity(new Point2D(0, 0), new Point2D(100, 0),
                    CadColor.FromRgb(255, 255, 255), "Скрытый"));

                // Выбор слоя через комбобокс — так же, как делает пользователь.
                var combo = Field<System.Windows.Controls.ComboBox>(w, "LayerComboBox");
                combo.SelectedItem = "Скрытый";
                Assert.Equal("Скрытый", Field<string>(w, "_currentLayer"));

                // Точка на линии (50, 0) — без скрытия находится.
                Assert.NotNull(CallReturn<CadEntity?>(w, "HitEntity", new Point2D(50, 0)));

                Call(w, "LayerToggleVisible");

                Assert.False(doc.Layers["Скрытый"].Visible);
                Assert.Null(CallReturn<CadEntity?>(w, "HitEntity", new Point2D(50, 0)));

                Call(w, "LayerToggleVisible");
                Assert.True(doc.Layers["Скрытый"].Visible);
                Assert.NotNull(CallReturn<CadEntity?>(w, "HitEntity", new Point2D(50, 0)));
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void LockedLayerIsNotSelectable()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var doc = Field<CadDocument>(w, "_document");
                doc.Layers.Add("Замок");
                doc.Layers["Замок"].Locked = true;
                var line = new LineEntity(new Point2D(0, 0), new Point2D(100, 0),
                    CadColor.FromRgb(255, 255, 255), "Замок");
                doc.Entities.Add(line);

                Assert.Null(CallReturn<CadEntity?>(w, "HitEntity", new Point2D(50, 0)));
                return 0;
            }
            finally { w.Close(); }
        });
    }

    private static T CallReturn<T>(MainWindow w, string method, params object?[] args)
    {
        var mi = typeof(MainWindow).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)
                 ?? throw new InvalidOperationException($"метод {method} не найден");
        return (T)mi.Invoke(w, args)!;
    }
}