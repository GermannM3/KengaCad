using System;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// MTEXT и новые размеры (DIMDIAMETER/DIMANGULAR): сущности, команды,
/// сериализация, Move/Scale.
/// </summary>
public class MTextAndDimsTests
{
    private static (CadDocument doc, UndoRedoManager history, CommandContext ctx) Ctx()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        return (doc, history, new CommandContext(doc, history));
    }

    [Fact]
    public void MTextCommand_CreatesMTextEntity()
    {
        var (doc, history, ctx) = Ctx();
        var mtext = new MTextCommand(ctx);

        Assert.True(mtext.OnPoint(new Point2D(10, 20)));
        Assert.True(mtext.OnText("Первая строка"));

        var created = Assert.IsType<MTextEntity>(Assert.Single(doc.Entities));
        Assert.Equal(10, created.Position.X);
        Assert.Equal(20, created.Position.Y);
        Assert.Equal("Первая строка", created.Text);
        Assert.True(history.CanUndo);
    }

    [Fact]
    public void MTextCommand_SplitsPipeLines()
    {
        var (doc, _, ctx) = Ctx();
        var mtext = new MTextCommand(ctx);

        mtext.OnPoint(new Point2D(0, 0));
        mtext.OnText("Строка1|Строка2|Строка3");

        var created = Assert.IsType<MTextEntity>(Assert.Single(doc.Entities));
        Assert.Equal(3, created.Lines.Count);
        Assert.Equal("Строка2", created.Lines[1]);
    }

    [Fact]
    public void MTextCommand_RejectsSecondPoint()
    {
        var (doc, _, ctx) = Ctx();
        var mtext = new MTextCommand(ctx);

        Assert.True(mtext.OnPoint(new Point2D(0, 0)));
        Assert.False(mtext.OnPoint(new Point2D(1, 1))); // вторая точка не принимается
        Assert.True(mtext.OnText("Текст"));

        // Сущность создана по ПЕРВОЙ точке — вторая не заменяет её.
        var created = Assert.IsType<MTextEntity>(Assert.Single(doc.Entities));
        Assert.Equal(0, created.Position.X);
        Assert.Equal(0, created.Position.Y);
    }

    [Fact]
    public void MTextBoundsAndHitTest()
    {
        var m = new MTextEntity(new Point2D(0, 0), "AB\nCD");
        var b = m.GetBounds();
        Assert.True(b.Width > 0);
        Assert.True(b.Height > 0);
        Assert.True(m.HitTest(new Point2D(b.MinX + 1, b.MinY + 1), 0.5));
        Assert.False(m.HitTest(new Point2D(b.MinX - 50, b.MinY), 0.5));
    }

    [Fact]
    public void DimDiameterCommand_PicksCircleThenLabel()
    {
        var (doc, history, ctx) = Ctx();
        var circle = new CircleEntity(new Point2D(0, 0), 50,
            CadColor.FromRgb(255, 255, 255), "0");
        doc.Entities.Add(circle);

        ctx.HitTest = point => point.DistanceTo(new Point2D(0, 0)) < 60 ? circle : null;

        var dim = new DimDiameterCommand(ctx);
        Assert.True(dim.OnPoint(new Point2D(10, 10)));
        Assert.True(dim.OnPoint(new Point2D(60, 60)));

        var created = Assert.IsType<DimDiameterEntity>(doc.Entities[1]);
        Assert.Equal(50, created.Radius);
        Assert.Equal(100, created.Diameter);
        Assert.Equal("Диаметральный размер добавлен", dim.LastMessage);
        Assert.True(history.CanUndo);
    }

    [Fact]
    public void DimDiameterCommand_RejectsNonCircle()
    {
        var (doc, _, ctx) = Ctx();
        var line = new LineEntity(new Point2D(0, 0), new Point2D(10, 0),
            CadColor.FromRgb(255, 255, 255), "0");
        doc.Entities.Add(line);

        ctx.HitTest = _ => line;

        var dim = new DimDiameterCommand(ctx);
        Assert.False(dim.OnPoint(new Point2D(5, 0)));
        Assert.Contains("окружность", dim.LastMessage);
        Assert.Equal(1, doc.Entities.Count);
    }

    [Fact]
    public void DimAngularCommand_ThreePointsCreatesEntity()
    {
        var (doc, history, ctx) = Ctx();
        var dim = new DimAngularCommand(ctx);

        Assert.True(dim.OnPoint(new Point2D(0, 0)));
        Assert.True(dim.OnPoint(new Point2D(100, 0)));
        Assert.True(dim.OnPoint(new Point2D(0, 100)));

        var created = Assert.IsType<DimAngularEntity>(Assert.Single(doc.Entities));
        Assert.Equal(90, created.AngleDeg, 6);
        Assert.Equal("Угловой размер добавлен", dim.LastMessage);
        Assert.True(history.CanUndo);
    }

    [Fact]
    public void DimAngular_AngleDeg45()
    {
        var d = new DimAngularEntity(new Point2D(0, 0), new Point2D(100, 0),
            new Point2D(70, 70), new Point2D(60, 60));
        Assert.Equal(45, d.AngleDeg, 6);
    }

    [Fact]
    public void DimAngular_HitTestOnRays()
    {
        var d = new DimAngularEntity(new Point2D(0, 0), new Point2D(100, 0),
            new Point2D(0, 100), new Point2D(50, 50));
        Assert.True(d.HitTest(new Point2D(50, 0), 1));
        Assert.True(d.HitTest(new Point2D(0, 50), 1));
        Assert.False(d.HitTest(new Point2D(90, 90), 1));
    }

    [Fact]
    public void Serializer_RoundTrip_NewTypes()
    {
        var doc = new CadDocument();
        doc.Entities.Add(new MTextEntity(new Point2D(5, 15), "A|B", CadColor.FromRgb(200, 100, 50), "0", 30, 120));
        doc.Entities.Add(new DimDiameterEntity(new Point2D(1, 2), 25, new Point2D(30, 40)));
        doc.Entities.Add(new DimAngularEntity(new Point2D(0, 0), new Point2D(10, 0),
            new Point2D(0, 10), new Point2D(7, 7)));

        var back = DocumentSerializer.Deserialize(DocumentSerializer.Serialize(doc));

        var mt = Assert.IsType<MTextEntity>(back.Entities.OfType<MTextEntity>().Single());
        Assert.Equal("A|B", mt.Text);
        Assert.Equal(30, mt.Height);
        Assert.Equal(120, mt.Width);

        var dd = Assert.IsType<DimDiameterEntity>(back.Entities.OfType<DimDiameterEntity>().Single());
        Assert.Equal(25, dd.Radius);
        Assert.Equal(30, dd.LabelPoint.X);

        var da = Assert.IsType<DimAngularEntity>(back.Entities.OfType<DimAngularEntity>().Single());
        Assert.Equal(10, da.P1.X);
        Assert.Equal(90, da.AngleDeg, 6);
    }

    [Fact]
    public void MoveAndScale_NewTypes()
    {
        var mt = new MTextEntity(new Point2D(0, 0), "X");
        CadGeometry.MoveEntity(mt, new Point2D(10, 20));
        Assert.Equal(10, mt.Position.X);
        Assert.Equal(20, mt.Position.Y);
        CadGeometry.ScaleEntity(mt, new Point2D(0, 0), 2);
        Assert.Equal(20, mt.Position.X);
        Assert.Equal(48, mt.Height);

        var dd = new DimDiameterEntity(new Point2D(0, 0), 10, new Point2D(10, 0));
        CadGeometry.MoveEntity(dd, new Point2D(5, 5));
        Assert.Equal(5, dd.Center.X);
        CadGeometry.ScaleEntity(dd, new Point2D(0, 0), 3);
        Assert.Equal(30, dd.Radius);

        var da = new DimAngularEntity(new Point2D(0, 0), new Point2D(10, 0),
            new Point2D(0, 10), new Point2D(7, 7));
        CadGeometry.MoveEntity(da, new Point2D(1, 2));
        Assert.Equal(1, da.Vertex.X);
        Assert.Equal(2, da.Vertex.Y);
        CadGeometry.ScaleEntity(da, new Point2D(0, 0), 2);
        Assert.Equal(22, da.P1.X); // (10 + 1) * 2
    }

    [Fact]
    public void Registry_HasNewCommands()
    {
        var registry = new CommandRegistry();

        Assert.True(registry.IsKnown("MTEXT"));
        Assert.True(registry.IsKnown("MT"));
        Assert.True(registry.IsKnown("DIMDIAMETER"));
        Assert.True(registry.IsKnown("DDI"));
        Assert.True(registry.IsKnown("DIMANGULAR"));
        Assert.True(registry.IsKnown("DAN"));
        Assert.True(registry.IsKnown("DIMALIGNED"));
    }
}