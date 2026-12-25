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

    [Fact]
    public void StylePanelShowsStyleOfSelectedLayer()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var doc = Field<CadDocument>(w, "_document");
                doc.Layers.Add("Стиль");
                doc.Layers.SetStyle("Стиль", CadColor.FromRgb(255, 0, 0), "Dashed", 0.5);

                var styleCombo = Field<System.Windows.Controls.ComboBox>(w, "LayerStyleComboBox");
                styleCombo.SelectedItem = "Стиль";

                var colorCombo = Field<System.Windows.Controls.ComboBox>(w, "ColorComboBox");
                var typeCombo = Field<System.Windows.Controls.ComboBox>(w, "LineTypeComboBox");
                var weightBox = Field<System.Windows.Controls.TextBox>(w, "LayerLineweightBox");

                Assert.Equal("Red", colorCombo.SelectedItem);
                Assert.Equal("Dashed", typeCombo.SelectedItem);
                Assert.Equal("0.5", weightBox.Text);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void ApplyLayerStyleUpdatesLayerAndItsEntities()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var doc = Field<CadDocument>(w, "_document");
                doc.Layers.Add("Стиль");
                var line = new LineEntity(new Point2D(0, 0), new Point2D(100, 0),
                    CadColor.FromRgb(255, 255, 255), "Стиль");
                doc.Entities.Add(line);

                var styleCombo = Field<System.Windows.Controls.ComboBox>(w, "LayerStyleComboBox");
                var colorCombo = Field<System.Windows.Controls.ComboBox>(w, "ColorComboBox");
                var typeCombo = Field<System.Windows.Controls.ComboBox>(w, "LineTypeComboBox");
                var weightBox = Field<System.Windows.Controls.TextBox>(w, "LayerLineweightBox");

                styleCombo.SelectedItem = "Стиль";
                colorCombo.SelectedItem = "Red";
                typeCombo.SelectedItem = "Dashed";
                weightBox.Text = "0.5";
                Call(w, "ApplyLayerStyle");

                var layer = doc.Layers["Стиль"];
                Assert.Equal(CadColor.FromRgb(255, 0, 0), layer.Color);
                Assert.Equal("Dashed", layer.Linetype);
                Assert.Equal(0.5, layer.Lineweight);

                var entity = Assert.IsType<LineEntity>(Assert.Single(doc.Entities));
                Assert.Equal(CadColor.FromRgb(255, 0, 0), entity.Color);
                Assert.Equal("Dashed", entity.Linetype);
                Assert.Equal(0.5, entity.Lineweight);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void ApplyLayerStyleWithoutEntitiesOnlyUpdatesLayer()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var doc = Field<CadDocument>(w, "_document");
                doc.Layers.Add("Пустой");

                var styleCombo = Field<System.Windows.Controls.ComboBox>(w, "LayerStyleComboBox");
                var colorCombo = Field<System.Windows.Controls.ComboBox>(w, "ColorComboBox");
                styleCombo.SelectedItem = "Пустой";
                colorCombo.SelectedItem = "Cyan";
                Call(w, "ApplyLayerStyle");

                Assert.Equal(CadColor.FromRgb(0, 255, 255), doc.Layers["Пустой"].Color);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void ApplyLayerStyleIsUndoable()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var doc = Field<CadDocument>(w, "_document");
                doc.Layers.Add("Стиль");
                var line = new LineEntity(new Point2D(0, 0), new Point2D(100, 0),
                    CadColor.FromRgb(255, 255, 255), "Стиль");
                doc.Entities.Add(line);

                var styleCombo = Field<System.Windows.Controls.ComboBox>(w, "LayerStyleComboBox");
                var colorCombo = Field<System.Windows.Controls.ComboBox>(w, "ColorComboBox");
                styleCombo.SelectedItem = "Стиль";
                colorCombo.SelectedItem = "Red";

                var history = Field<UndoRedoManager>(w, "_history");
                history.Undo();

                var entity = Assert.IsType<LineEntity>(Assert.Single(doc.Entities));
                Assert.Equal(CadColor.FromRgb(255, 255, 255), entity.Color);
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