using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.CadTests;

/// <summary>
/// Командная строка окна должна идти через ядро (<see cref="CommandProcessor"/>),
/// а не через собственный switch: `LINE 0,0 100,0` рисует линию и попадает в историю.
/// </summary>
public class MainWindowCommandTests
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
    public void CommandLineWithCoordinatesDrawsLine()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var entities = Field<EntityCollection>(w, "_entities");

                Call(w, "ProcessCommand", "LINE 0,0 100,0");

                var line = Assert.IsType<LineEntity>(Assert.Single(entities));
                Assert.Equal(0, line.Start.X);
                Assert.Equal(100, line.End.X);
                Assert.True(Field<UndoRedoManager>(w, "_history").CanUndo);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void CommandLineUsesAlias()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var entities = Field<EntityCollection>(w, "_entities");

                Call(w, "ProcessCommand", "c 0,0 0,50");

                Assert.IsType<CircleEntity>(Assert.Single(entities));
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void CommandLineUsesCurrentLayerAndColor()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var entities = Field<EntityCollection>(w, "_entities");
                typeof(MainWindow).GetField("_currentLayer", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .SetValue(w, "Контур");

                Call(w, "ProcessCommand", "RECTANGLE 0,0 100,50");

                var rect = Assert.IsType<RectangleEntity>(Assert.Single(entities));
                Assert.Equal("Контур", rect.Layer);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void CommandLineWithoutCoordinatesStartsInteractiveMode()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                Call(w, "ProcessCommand", "POLYLINE");

                Assert.Equal("POLYLINE", Field<string>(w, "_currentCommand"));
                Assert.Empty(Field<EntityCollection>(w, "_entities"));
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void UnknownCommandDoesNotCrash()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                Call(w, "ProcessCommand", "BLEND");

                Assert.Empty(Field<EntityCollection>(w, "_entities"));
                Assert.Equal("", Field<string>(w, "_currentCommand"));
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void BadCoordinatesAreReportedNotDrawn()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                Call(w, "ProcessCommand", "LINE abc");

                Assert.Empty(Field<EntityCollection>(w, "_entities"));
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void UndoCommandWorksThroughCoreRegistry()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var entities = Field<EntityCollection>(w, "_entities");
                var history = Field<UndoRedoManager>(w, "_history");
                history.Execute(new AddEntityCommand(Field<CadDocument>(w, "_document"),
                    new LineEntity(new Point2D(0, 0), new Point2D(10, 0),
                        CadColor.FromRgb(255, 255, 255), "0")));

                Call(w, "ProcessCommand", "UNDO");
                Assert.Empty(entities);

                Call(w, "Redo");
                Assert.Single(entities);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void RibbonCommandStartsCoreInteractiveCommand()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                Call(w, "SetCurrentCommand", "LINE");

                var active = Field<InteractiveCommand?>(w, "_activeCommand");
                Assert.NotNull(active);
                Assert.IsType<LineCommand>(active);
                Assert.Equal("LINE", Field<string>(w, "_currentCommand"));
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void ActiveCommandReceivesCanvasPointsAndDraws()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var entities = Field<EntityCollection>(w, "_entities");
                Call(w, "SetCurrentCommand", "CIRCLE");

                var active = Field<InteractiveCommand?>(w, "_activeCommand");
                Assert.NotNull(active);

                // Центр и точка на окружности — как если бы их принёс холст.
                Assert.True(active!.OnPoint(new Point2D(0, 0)));
                Assert.True(active.OnPoint(new Point2D(0, 50)));

                var circle = Assert.IsType<CircleEntity>(Assert.Single(entities));
                Assert.Equal(50, circle.Radius);
                Assert.True(active.IsFinished);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void CommandLineDimLinearCreatesDimension()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                var entities = Field<EntityCollection>(w, "_entities");

                Call(w, "ProcessCommand", "DIMLINEAR 0,0 100,0 50,20");

                var dim = Assert.IsType<DimLinearEntity>(Assert.Single(entities));
                Assert.Equal(100, dim.Distance);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void RibbonEditCommandStartsCoreCommand()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                Call(w, "SetCurrentCommand", "ROTATE");

                var active = Field<InteractiveCommand?>(w, "_activeCommand");
                Assert.NotNull(active);
                Assert.IsType<RotateCommand>(active);
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void EscapeCancelsActiveCommand()
    {
        Run(() =>
        {
            var w = CreateWindow();
            try
            {
                Call(w, "SetCurrentCommand", "POLYLINE");
                var active = Field<InteractiveCommand?>(w, "_activeCommand");
                Assert.NotNull(active);
                active!.OnPoint(new Point2D(0, 0));
                active.OnPoint(new Point2D(10, 0));

                // Esc в окне вызывает OnCancel у активной команды — точки сбрасываются.
                active.OnCancel();
                Assert.Empty(active.Points);
                return 0;
            }
            finally { w.Close(); }
        });
    }
}