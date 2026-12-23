using System;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Скриптовая сессия ядра и генератор Python-модуля.
/// Команды выполняются тем же CommandProcessor, что и в UI.
/// </summary>
public class PythonApiTests
{
    [Fact]
    public void LineCommandCreatesEntity()
    {
        var session = new ScriptSession();
        var result = session.Execute("LINE 0,0 100,0");

        Assert.Equal(CommandOutcome.Done, result.Outcome);
        Assert.Equal(1, result.Added);
        Assert.Single(session.Document.Entities);
    }

    [Fact]
    public void UnknownCommandReportsUnknown()
    {
        var session = new ScriptSession();
        var result = session.Execute("FAKECMD 1,2");

        Assert.Equal(CommandOutcome.Unknown, result.Outcome);
        Assert.NotNull(result.Message);
    }

    [Fact]
    public void ExecuteAllDoesNotStopOnError()
    {
        var session = new ScriptSession();
        var results = session.ExecuteAll(new[]
        {
            "LINE 0,0 100,0",
            "FAKECMD 1,2",
            "CIRCLE 50,50 75,50"
        });

        Assert.Equal(3, results.Count);
        Assert.Equal(CommandOutcome.Done, results[0].Outcome);
        Assert.Equal(CommandOutcome.Unknown, results[1].Outcome);
        Assert.Equal(CommandOutcome.Done, results[2].Outcome);
        Assert.Equal(2, session.Document.Entities.Count);
    }

    [Fact]
    public void EmptyCommandIsUnknown()
    {
        var session = new ScriptSession();
        var result = session.Execute("   ");

        Assert.Equal(CommandOutcome.Unknown, result.Outcome);
    }

    [Fact]
    public void JsonRoundTripPreservesEntities()
    {
        var session = new ScriptSession();
        session.Execute("LINE 0,0 100,0");
        session.Execute("CIRCLE 50,50 75,50");

        var json = session.ExportJson();
        var restored = ScriptSession.ImportJson(json);

        Assert.Equal(session.Document.Entities.Count, restored.Document.Entities.Count);
        Assert.Equal(2, restored.Document.Entities.Count);
    }

    [Fact]
    public void ImportEmptyJsonThrows()
    {
        Assert.Throws<ArgumentException>(() => ScriptSession.ImportJson(""));
    }

    [Fact]
    public void MoveSelectedShiftsEntities()
    {
        // Сценарий move_all: выделить всё, затем MOVE 0,0 dx,dy
        var session = new ScriptSession();
        session.Execute("LINE 0,0 100,0");
        foreach (var e in session.Document.Entities) e.IsSelected = true;

        session.Execute("MOVE 0,0 10,5");

        var line = Assert.IsType<LineEntity>(session.Document.Entities[0]);
        Assert.Equal(10, line.Start.X, 3);
        Assert.Equal(5, line.Start.Y, 3);
        Assert.Equal(110, line.End.X, 3);
    }

    [Fact]
    public void GeneratedModuleHasExpectedStructure()
    {
        var module = PythonApiGenerator.GenerateModule();

        Assert.Contains("class KengaCAD", module);
        Assert.Contains("def line(", module);
        Assert.Contains("def circle(", module);
        Assert.Contains("def rect(", module);
        Assert.Contains("def polyline(", module);
        Assert.Contains("def arc(", module);
        Assert.Contains("def move_all(", module);
        Assert.Contains("def copy_all(", module);
        Assert.Contains("def export_json(", module);
        Assert.Contains("def entity_count(", module);
        Assert.Contains("selectAll", module);
        Assert.Contains("self._document", module);
        Assert.Contains("subprocess.run", module);
        Assert.Contains("json.dumps", module);
        Assert.Contains("KengaScript", module);
        Assert.Contains("--script", module);
    }

    [Fact]
    public void GeneratedModuleUsesCustomRunnerPath()
    {
        var module = PythonApiGenerator.GenerateModule("/opt/kengacad/KengaScript");
        Assert.Contains("/opt/kengacad/KengaScript", module);
    }
}