using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Документная модель ядра: коллекция сущностей, команды отмены, сериализация
/// и миграция старых файлов. Всё без WPF — именно поэтому это KengaCAD.Tests.
/// </summary>
public class DocumentModelTests
{
    private static LineEntity Line(double x0, double y0, double x1, double y1) =>
        new(new Point2D(x0, y0), new Point2D(x1, y1), CadColor.FromRgb(255, 0, 0), "0");

    private static CadDocument Doc(params CadEntity[] entities)
    {
        var doc = new CadDocument();
        doc.Entities.AddRange(entities);
        return doc;
    }

    // ---------- EntityCollection ----------

    [Fact]
    public void AddKeepsOrderAndCount()
    {
        var doc = Doc();
        doc.Entities.Add(Line(0, 0, 10, 0));
        doc.Entities.Add(Line(0, 0, 0, 10));

        Assert.Equal(2, doc.Entities.Count);
        Assert.IsType<LineEntity>(doc.Entities[0]);
        Assert.IsType<LineEntity>(doc.Entities[1]);
        Assert.Same(doc.Entities[0], doc.Entities.First());
    }

    [Fact]
    public void FindByIdReturnsSameEntity()
    {
        var doc = Doc(Line(0, 0, 10, 0), Line(0, 0, 0, 10));
        var second = doc.Entities[1];

        Assert.Same(second, doc.Entities.FindById(second.Id));
        Assert.Null(doc.Entities.FindById(new EntityId(-12345)));
    }

    [Fact]
    public void RemoveAtShiftsTailAndKeepsIndexUsable()
    {
        var a = Line(0, 0, 10, 0);
        var b = Line(0, 0, 0, 10);
        var c = Line(0, 0, 5, 5);
        var doc = Doc(a, b, c);

        doc.Entities.RemoveAt(1);

        Assert.Equal(2, doc.Entities.Count);
        Assert.Same(a, doc.Entities[0]);
        Assert.Same(c, doc.Entities[1]);
        Assert.Same(c, doc.Entities.FindById(c.Id));
    }

    [Fact]
    public void SelectOnlyLeavesOneSelected()
    {
        var a = Line(0, 0, 10, 0);
        var b = Line(0, 0, 0, 10);
        var doc = Doc(a, b);
        b.IsSelected = true;

        doc.Entities.SelectOnly(a);

        Assert.True(a.IsSelected);
        Assert.False(b.IsSelected);
        Assert.Same(a, doc.Entities.Selected.Single());
    }

    [Fact]
    public void BoundsCoverWholeDrawing()
    {
        var doc = Doc(Line(0, 0, 100, 0), new CircleEntity(new Point2D(50, 50), 10));
        var b = doc.Entities.Bounds;

        Assert.Equal(0, b.MinX, 6);
        Assert.Equal(0, b.MinY, 6);
        Assert.Equal(100, b.MaxX, 6);
        Assert.Equal(60, b.MaxY, 6);
    }

    [Fact]
    public void SnapshotRestoreKeepsIdentifiers()
    {
        var original = Line(0, 0, 10, 0);
        var doc = Doc(original, Line(0, 0, 0, 10));
        var id = original.Id;
        var snapshot = doc.Entities.Snapshot();

        doc.Entities.Clear();
        doc.Entities.Restore(snapshot);

        Assert.Equal(2, doc.Entities.Count);
        Assert.Equal(id, doc.Entities[0].Id);
        // Снапшот — копии: исходный объект в документ больше не вернулся.
        Assert.NotSame(original, doc.Entities[0]);
    }

    // ---------- команды ----------

    [Fact]
    public void AddCommandUndoRedo()
    {
        var doc = Doc();
        var history = new UndoRedoManager();
        var line = Line(0, 0, 10, 0);

        history.Execute(new AddEntityCommand(doc, line, "Линия"));
        Assert.Single(doc.Entities);
        Assert.True(history.CanUndo);

        history.Undo();
        Assert.Empty(doc.Entities);
        Assert.True(history.CanRedo);

        history.Redo();
        Assert.Single(doc.Entities);
        Assert.Equal("Линия", history.LastAction);
    }

    [Fact]
    public void RemoveCommandRestoresPosition()
    {
        var a = Line(0, 0, 10, 0);
        var b = Line(0, 0, 0, 10);
        var c = Line(0, 0, 5, 5);
        var doc = Doc(a, b, c);
        var history = new UndoRedoManager();

        history.Execute(new RemoveEntityCommand(doc, b, "Удалить"));
        Assert.Equal(2, doc.Entities.Count);
        Assert.Same(a, doc.Entities[0]);
        Assert.Same(c, doc.Entities[1]);

        history.Undo();
        Assert.Equal(3, doc.Entities.Count);
        Assert.Same(b, doc.Entities[1]);
    }

    [Fact]
    public void EditCommandMovesAndUndoes()
    {
        var line = Line(0, 0, 10, 0);
        var doc = Doc(line);
        var history = new UndoRedoManager();

        history.Execute(new EditEntityCommand(doc, line,
            e => CadGeometry.MoveEntity(e, new Point2D(5, 5)), "Переместить"));

        var moved = Assert.IsType<LineEntity>(doc.Entities[0]);
        Assert.Equal(5, moved.Start.X, 6);
        Assert.Equal(5, moved.Start.Y, 6);

        history.Undo();
        var back = Assert.IsType<LineEntity>(doc.Entities[0]);
        Assert.Equal(0, back.Start.X, 6);
        Assert.Equal(0, back.Start.Y, 6);
        Assert.Equal(line.Id, back.Id);
    }

    [Fact]
    public void ReplaceCommandTrimsAndUndoes()
    {
        var line = Line(0, 0, 100, 0);
        var doc = Doc(line);
        var history = new UndoRedoManager();
        var trimmed = Line(10, 0, 100, 0);

        history.Execute(new ReplaceEntityCommand(doc, line, trimmed, "Обрезать"));

        var inDoc = Assert.IsType<LineEntity>(doc.Entities[0]);
        Assert.Equal(10, inDoc.Start.X, 6);
        Assert.Equal(100, inDoc.End.X, 6);
        history.Undo();
        var restored = Assert.IsType<LineEntity>(doc.Entities[0]);
        Assert.Equal(0, restored.Start.X, 6);
        Assert.Equal(line.Id, restored.Id);
    }

    [Fact]
    public void CompositeCommandUndoesAsOneStep()
    {
        var a = Line(0, 0, 10, 0);
        var b = Line(0, 0, 0, 10);
        var doc = Doc(a, b);
        var history = new UndoRedoManager();

        var batch = new CompositeCommand(doc, "Удаление")
            .Add(new RemoveEntityCommand(doc, a, "Удалить"))
            .Add(new RemoveEntityCommand(doc, b, "Удалить"));
        history.Execute(batch);
        Assert.Empty(doc.Entities);

        history.Undo();
        Assert.Equal(2, doc.Entities.Count);
        Assert.Same(a, doc.Entities[0]);
        Assert.Same(b, doc.Entities[1]);
    }

    [Fact]
    public void ExecuteMarksDocumentDirty()
    {
        var doc = Doc();
        var history = new UndoRedoManager();
        doc.IsDirty = false;

        history.Execute(new AddEntityCommand(doc, Line(0, 0, 1, 1)));

        Assert.True(doc.IsDirty);
    }

    [Fact]
    public void ClearDropsHistory()
    {
        var doc = Doc(Line(0, 0, 10, 0));
        var history = new UndoRedoManager();
        history.Execute(new AddEntityCommand(doc, Line(0, 0, 0, 10)));

        history.Clear();

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.Null(history.LastAction);
    }

    // ---------- сериализация ----------

    [Fact]
    public void DocumentRoundTripKeepsEverything()
    {
        string path = Path.Combine(Path.GetTempPath(), $"kenga_doc_{Guid.NewGuid():N}.kengacad");
        try
        {
            var doc = new CadDocument { Name = "Фланец" };
            doc.Entities.AddRange(new CadEntity[]
            {
                Line(0, 0, 100, 0),
                new CircleEntity(new Point2D(50, 50), 25, CadColor.Parse("red"), "Контур"),
                new PolylineEntity(new List<Point2D> { new(0, 0), new(10, 0), new(10, 10) },
                    CadColor.FromRgb(0, 255, 0), "0", isClosed: true),
                new ArcEntity(new Point2D(0, 0), 40, 30, 90),
                new RectangleEntity(new Point2D(10, 10), new Point2D(40, 30)),
                new TextEntity(new Point2D(5, 5), "Отверстие Ø12", CadColor.FromRgb(255, 255, 0), "Размеры", 7.5),
                new DimLinearEntity(new Point2D(0, 0), new Point2D(100, 0), new Point2D(50, 20)),
                new DimRadiusEntity(new Point2D(50, 50), 25, new Point2D(70, 70))
            });
            doc.Blocks.Add(new CadBlockDefinition
            {
                Name = "Болт",
                BasePoint = new Point2D(1, 2),
                Entities = new List<CadEntity> { Line(0, 0, 5, 0) }
            });

            DocumentSerializer.Save(path, doc);
            var back = DocumentSerializer.Load(path);

            Assert.Equal("3.2.0", DocumentSerializer.CurrentVersion);
            Assert.Equal("Фланец", back.Name);
            Assert.Equal(doc.Entities.Count, back.Entities.Count);
            for (int i = 0; i < doc.Entities.Count; i++)
                Assert.Equal(doc.Entities[i].Id, back.Entities[i].Id);
            Assert.Equal(doc.Entities[1].Color, back.Entities[1].Color);
            Assert.Equal("Контур", back.Entities[1].Layer);

            var poly = Assert.IsType<PolylineEntity>(back.Entities[2]);
            Assert.True(poly.IsClosed);
            Assert.Equal(3, poly.Points.Count);

            var text = Assert.IsType<TextEntity>(back.Entities[5]);
            Assert.Equal("Отверстие Ø12", text.Text);
            Assert.Equal(7.5, text.Height, 6);

            var dim = Assert.IsType<DimLinearEntity>(back.Entities[6]);
            Assert.Equal(50, dim.DimLinePoint.X, 6);
            Assert.Equal(20, dim.DimLinePoint.Y, 6);

            Assert.Single(back.Blocks);
            Assert.Equal("Болт", back.Blocks[0].Name);
            Assert.Equal(1, back.Blocks[0].Entities.Count);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void UnknownEntityTypeIsSkippedNotThrown()
    {
        var json = """
        {"Version":"3.0.0","Name":"x","Entities":[{"Type":"UNKNOWN_ENTITY","Layer":"0","Color":"White"}],"Blocks":[]}
        """;
        var doc = DocumentSerializer.Deserialize(json);
        Assert.Empty(doc.Entities);
    }

    [Fact]
    public void OldVersionFileIsReadableAndGetsIds()
    {
        string path = Path.Combine(Path.GetTempPath(), $"kenga_old_{Guid.NewGuid():N}.kengacad");
        try
        {
            // Формат 2.1.0: та же структура, но у сущностей нет Id.
            File.WriteAllText(path, """
            {"Version":"2.1.0","Name":"Старый","Entities":[{"Type":"LINE","Layer":"0","Color":"White","X0":0,"Y0":0,"X1":10,"Y1":0}],"Blocks":[]}
            """);

            Assert.Equal("2.1.0", DocumentMigration.NeedsMigration(File.ReadAllText(path)));
            var doc = DocumentMigration.LoadAny(path);

            Assert.Single(doc.Entities);
            var line = Assert.IsType<LineEntity>(doc.Entities[0]);
            Assert.Equal(10, line.End.X, 6);
            Assert.NotEqual(default(EntityId), line.Id);
            Assert.Null(DocumentMigration.NeedsMigration(DocumentSerializer.Serialize(doc)));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void ColorParsesPaletteNamesAndHex()
    {
        Assert.Equal(CadColor.FromRgb(255, 0, 0), CadColor.Parse("red"));
        Assert.Equal(CadColor.FromRgb(0, 255, 255), CadColor.Parse("CYAN"));
        Assert.Equal(CadColor.FromRgb(18, 52, 86), CadColor.Parse("#123456"));
        Assert.Equal("red", CadColor.FromRgb(255, 0, 0).NameOrHex());
        Assert.Equal("#123456", CadColor.FromRgb(18, 52, 86).NameOrHex());
    }
}