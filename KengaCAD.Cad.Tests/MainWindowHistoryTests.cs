using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.CadTests;

/// <summary>
/// Связка UI и истории команд ядра: MainWindow обязан менять документ через
/// <see cref="UndoRedoManager"/>, а не снимками списка.
/// </summary>
public class MainWindowHistoryTests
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

    private static LineEntity Line(double x0, double y0, double x1, double y1) =>
        new(new Point2D(x0, y0), new Point2D(x1, y1), CadColor.FromRgb(255, 255, 255), "0");

    [Fact]
    public void DeleteIsUndoneAndRedoneThroughHistory()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var entities = Field<EntityCollection>(w, "_entities");
                var first = Line(0, 0, 100, 0);
                var second = Line(0, 50, 100, 50);
                entities.Add(first);
                entities.Add(second);
                second.IsSelected = true;

                Call(w, "DeleteCommand_Executed", null, null);
                Assert.Single(entities);

                Call(w, "Undo");
                Assert.Equal(2, entities.Count);
                Assert.Same(second, entities[1]);

                Call(w, "Redo");
                Assert.Single(entities);
                Assert.Same(first, entities[0]);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void NewDrawingDropsHistory()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var entities = Field<EntityCollection>(w, "_entities");
                var history = Field<UndoRedoManager>(w, "_history");
                history.Execute(new AddEntityCommand(Field<CadDocument>(w, "_document"), Line(0, 0, 10, 0)));
                Assert.True(history.CanUndo);

                Call(w, "NewCommand_Executed", null, null);

                Assert.Empty(entities);
                Assert.False(history.CanUndo);
                Assert.False(history.CanRedo);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void MainWindowSharesDocumentCollection()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var entities = Field<EntityCollection>(w, "_entities");
                var document = Field<CadDocument>(w, "_document");
                Assert.Same(document.Entities, entities);
                return 0;
            }
            finally { w.Close(); }
        });
    }
}