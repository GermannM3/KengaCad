using KengaCAD.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using SkiaSharp;

namespace KengaCAD.CadTests;

/// <summary>
/// Round-trip DXF: экспорт сущностей → импорт обязан вернуть ту же геометрию,
/// слои и цвета. Это путь «открыть чертёж из AutoCAD / сохранить обратно».
/// </summary>
public class DxfRoundTripTests
{
    private static string TempDxf() => Path.Combine(Path.GetTempPath(), $"kenga_{Guid.NewGuid():N}.dxf");

    /// <summary>Экспортирует и тут же читает обратно.</summary>
    private static List<CadEntity> RoundTrip(IEnumerable<CadEntity> entities)
    {
        string path = TempDxf();
        try
        {
            NetDxfIO.Export(path, entities);
            return NetDxfIO.Import(path);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    private static readonly CadColor Red = CadColor.FromRgb(255, 0, 0);
    private static readonly CadColor Green = CadColor.FromRgb(0, 200, 0);

    [Fact]
    public void Line_GeometrySurvives()
    {
        var back = RoundTrip(new List<CadEntity>
        {
            new LineEntity(new Point2D(10, 20), new Point2D(130.5f, -45.25f), Red, "0")
        });
        var line = Assert.IsType<LineEntity>(Assert.Single(back));
        Assert.Equal(10, line.Start.X, 3);
        Assert.Equal(20, line.Start.Y, 3);
        Assert.Equal(130.5f, line.End.X, 3);
        Assert.Equal(-45.25f, line.End.Y, 3);
    }

    [Fact]
    public void Line_LayerSurvives()
    {
        var back = RoundTrip(new List<CadEntity>
        {
            new LineEntity(new Point2D(0, 0), new Point2D(10, 0), Red, "Контур")
        });
        var line = Assert.IsType<LineEntity>(Assert.Single(back));
        Assert.Equal("Контур", line.Layer);
    }

    [Fact]
    public void Line_ColorSurvives()
    {
        var back = RoundTrip(new List<CadEntity>
        {
            new LineEntity(new Point2D(0, 0), new Point2D(10, 0), Red, "0")
        });
        var line = Assert.IsType<LineEntity>(Assert.Single(back));
        Assert.Equal(Red, line.Color);
    }

    [Fact]
    public void Circle_GeometryAndColorSurvive()
    {
        var back = RoundTrip(new List<CadEntity>
        {
            new CircleEntity(new Point2D(25, -7.5f), 12.25f, Green, "0")
        });
        var c = Assert.IsType<CircleEntity>(Assert.Single(back));
        Assert.Equal(25, c.Center.X, 3);
        Assert.Equal(-7.5f, c.Center.Y, 3);
        Assert.Equal(12.25f, c.Radius, 3);
        Assert.Equal(Green, c.Color);
    }

    [Fact]
    public void Arc_AnglesSurvive()
    {
        var back = RoundTrip(new List<CadEntity>
        {
            new ArcEntity(new Point2D(0, 0), 50, 30, 90, Red, "0")
        });
        var a = Assert.IsType<ArcEntity>(Assert.Single(back));
        Assert.Equal(50, a.Radius, 3);
        Assert.Equal(30, a.StartAngle, 2);
        Assert.Equal(90, a.SweepAngle, 2);
    }

    [Fact]
    public void Arc_ClockwiseSurvives()
    {
        // Дуга «по часовой» (отрицательный sweep). В DXF дуга всегда CCW, поэтому
        // после round-trip сохраняется тот же сектор (концы и радиус), но обход
        // становится против часовой. Проверяем именно геометрию, а не знак sweep.
        var src = new ArcEntity(new Point2D(0, 0), 40, 120, -90, Red, "0");
        var back = RoundTrip(new List<CadEntity> { src });
        var a = Assert.IsType<ArcEntity>(Assert.Single(back));

        Assert.Equal(40, a.Radius, 3);

        // Концы исходной и восстановленной дуги совпадают как множество.
        static double Norm(double deg) => ((deg % 360) + 360) % 360;
        var srcEnds = new[] { Norm(src.StartAngle), Norm(src.StartAngle + src.SweepAngle) };
        var backEnds = new[] { Norm(a.StartAngle), Norm(a.StartAngle + a.SweepAngle) };
        Array.Sort(srcEnds);
        Array.Sort(backEnds);
        Assert.Equal(srcEnds[0], backEnds[0], 2);
        Assert.Equal(srcEnds[1], backEnds[1], 2);
    }

    [Fact]
    public void Polyline_PointsSurvive()
    {
        var pts = new List<Point2D> { new(0, 0), new(10, 0), new(10, 10), new(0, 10) };
        var back = RoundTrip(new List<CadEntity> { new PolylineEntity(pts, Red, "0") });
        var pl = Assert.IsType<PolylineEntity>(Assert.Single(back));
        Assert.Equal(4, pl.Points.Count);
        Assert.Equal(10, pl.Points[2].Y, 3);
    }

    [Fact]
    public void Polyline_ClosedFlagSurvives()
    {
        var pts = new List<Point2D> { new(0, 0), new(10, 0), new(10, 10) };
        var src = new PolylineEntity(pts, Red, "0") { IsClosed = true };
        var back = RoundTrip(new List<CadEntity> { src });
        var pl = Assert.IsType<PolylineEntity>(Assert.Single(back));
        Assert.True(pl.IsClosed, "замкнутость полилинии потеряна при записи DXF");
    }

    [Fact]
    public void Polyline_WidthSurvives()
    {
        var pts = new List<Point2D> { new(0, 0), new(10, 0), new(10, 10) };
        var back = RoundTrip(new List<CadEntity> { new PolylineEntity(pts, Red, "0", false, 7.5) });
        var pl = Assert.IsType<PolylineEntity>(Assert.Single(back));
        Assert.Equal(7.5, pl.Width, 2);
    }

    [Fact]
    public void Rectangle_GeometrySurvives()
    {
        var back = RoundTrip(new List<CadEntity>
        {
            new RectangleEntity(new Point2D(100, 200), new Point2D(300, 450), Red, "0")
        });
        // Прямоугольник в DXF — замкнутая полилиния (как RECTANG в AutoCAD).
        var pl = Assert.IsType<PolylineEntity>(Assert.Single(back));
        Assert.True(pl.IsClosed);
        var b = pl.GetBounds(); float minX = (float)b.MinX, minY = (float)b.MinY, maxX = (float)b.MaxX, maxY = (float)b.MaxY;
        Assert.Equal(100, minX, 2);
        Assert.Equal(200, minY, 2);
        Assert.Equal(300, maxX, 2);
        Assert.Equal(450, maxY, 2);
    }

    [Fact]
    public void Text_ContentPositionHeightAndLayerSurvive()
    {
        var back = RoundTrip(new List<CadEntity>
        {
            new TextEntity(new Point2D(50, 60), "Отверстие Ø12", Red, "Размеры", 7.5f)
        });
        var t = Assert.IsType<TextEntity>(Assert.Single(back));
        Assert.Equal("Отверстие Ø12", t.Text);
        Assert.Equal(50, t.Position.X, 3);
        Assert.Equal(60, t.Position.Y, 3);
        Assert.Equal(7.5f, t.Height, 2);
        Assert.Equal("Размеры", t.Layer);
    }

    [Fact]
    public void Dimensions_AreNotSilentlyDropped()
    {
        var back = RoundTrip(new List<CadEntity>
        {
            new DimLinearEntity(new Point2D(0, 0), new Point2D(100, 0), new Point2D(50, 20), Red, "Размеры"),
            new DimRadiusEntity(new Point2D(200, 0), 25, new Point2D(220, 20), Red, "Размеры"),
        });
        // Линейный и радиусный размеры должны остаться размерами, а не исчезнуть.
        Assert.Contains(back, e => e is DimLinearEntity);
        Assert.Contains(back, e => e is DimRadiusEntity);
    }

    [Fact]
    public void ManyEntities_AllSurviveAndLayersAreNotDuplicated()
    {
        string path = TempDxf();
        try
        {
            var entities = new List<CadEntity>();
            for (int i = 0; i < 40; i++)
                entities.Add(new LineEntity(new Point2D(i, 0), new Point2D(i, 10), Red, $"Layer{i % 4}"));
            entities.Add(new CircleEntity(new Point2D(0, 0), 5, Green, "Layer0"));

            NetDxfIO.Export(path, entities);
            var back = NetDxfIO.Import(path);
            Assert.Equal(entities.Count, back.Count);
            Assert.Equal(4, back.Select(e => e.Layer).Distinct().Count());
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void EmptyDocument_IsValid()
    {
        string path = TempDxf();
        try
        {
            NetDxfIO.Export(path, new List<CadEntity>());
            Assert.True(File.Exists(path));
            Assert.Empty(NetDxfIO.Import(path));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void LayerProperties_SurviveExportImport()
    {
        var doc = new CadDocument();
        doc.Layers.Add("Скрытый");
        var hidden = doc.Layers.Get("Скрытый")!;
        hidden.Color = Red;
        hidden.Visible = false;
        hidden.Frozen = true;
        hidden.Locked = true;
        doc.Layers.Add("Толстый");
        var thick = doc.Layers.Get("Толстый")!;
        thick.Lineweight = 0.5;

        doc.Entities.Add(new LineEntity(new Point2D(0, 0), new Point2D(10, 0), Red, "Скрытый"));
        doc.Entities.Add(new LineEntity(new Point2D(0, 0), new Point2D(0, 10), Green, "Толстый"));

        string path = TempDxf();
        try
        {
            NetDxfIO.Export(path, doc.Entities, doc.Layers);
            var back = NetDxfIO.ImportDocument(path);

            var backHidden = back.Layers.Get("Скрытый");
            Assert.NotNull(backHidden);
            Assert.False(backHidden!.Visible);
            Assert.True(backHidden.Frozen);
            Assert.True(backHidden.Locked);
            Assert.Equal(Red, backHidden.Color);

            var backThick = back.Layers.Get("Толстый");
            Assert.NotNull(backThick);
            // 0.5 мм → ближайшее стандартное значение DXF (0.50 мм).
            Assert.Equal(0.5, backThick!.Lineweight, 2);

            // Слой «0» присутствует всегда.
            Assert.NotNull(back.Layers.Get("0"));

            // Сущности вернулись и привязаны к своим слоям.
            Assert.Equal(2, back.Entities.Count);
            Assert.Contains(back.Entities, e => e.Layer == "Скрытый");
            Assert.Contains(back.Entities, e => e.Layer == "Толстый");
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void LayerWithoutManager_DoesNotBreakExport()
    {
        // Обратная совместимость: экспорт без LayerManager работает как раньше.
        string path = TempDxf();
        try
        {
            NetDxfIO.Export(path, new List<CadEntity>
            {
                new LineEntity(new Point2D(0, 0), new Point2D(10, 0), Red, "Мой слой")
            });
            var back = NetDxfIO.Import(path);
            var line = Assert.IsType<LineEntity>(Assert.Single(back));
            Assert.Equal("Мой слой", line.Layer);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void Ellipse_GeometrySurvives()
    {
        var back = RoundTrip(new List<CadEntity>
        {
            new EllipseEntity(new Point2D(50, 50), 30, 15, 0, Red, "0")
        });
        var e = Assert.IsType<EllipseEntity>(Assert.Single(back));
        Assert.Equal(50, e.Center.X, 3);
        Assert.Equal(50, e.Center.Y, 3);
        Assert.Equal(30, e.MajorRadius, 3);
        Assert.Equal(15, e.MinorRadius, 3);
    }

    [Fact]
    public void Spline_SurvivesAsPoints()
    {
        var back = RoundTrip(new List<CadEntity>
        {
            new SplineEntity(new[] { new Point2D(0, 0), new Point2D(10, 5), new Point2D(20, 0) }, Red, "0")
        });
        // netDxf Spline при чтении даёт fit-points; главное — что файл читается и сущность есть
        Assert.NotEmpty(back);
        Assert.IsType<SplineEntity>(back[0]);
    }

    [Fact]
    public void Hatch_ExportProducesLines()
    {
        var boundary = new PolylineEntity(new List<Point2D>
        {
            new(0, 0), new(100, 0), new(50, 80)
        }, isClosed: true);
        var back = RoundTrip(new List<CadEntity>
        {
            new HatchEntity(boundary, 45, 10, HatchPattern.Lines, Red, "0")
        });
        // Штриховка → полилиния границы + линии штриховки
        Assert.Contains(back, e => e is PolylineEntity);
        Assert.Contains(back, e => e is LineEntity);
    }

    [Fact]
    public void AllEntityTypes_ExportTogether()
    {
        var entities = new List<CadEntity>
        {
            new LineEntity(new Point2D(0, 0), new Point2D(10, 0), Red, "0"),
            new EllipseEntity(new Point2D(5, 5), 20, 10, 0, Green, "1"),
            new SplineEntity(new[] { new Point2D(0, 0), new Point2D(10, 5), new Point2D(20, 0) }, Red, "2"),
        };
        var back = RoundTrip(entities);
        Assert.Equal(3, back.Count);
        Assert.Contains(back, e => e is LineEntity);
        Assert.Contains(back, e => e is EllipseEntity);
        Assert.Contains(back, e => e is SplineEntity);
    }

    [Fact]
    public void NativeFile_AllEntityTypesRoundTrip()
    {
        var entities = new List<CadEntity>
        {
            new EllipseEntity(new Point2D(10, 10), 25, 12, 0, Red, "0"),
            new SplineEntity(new[] { new Point2D(0, 0), new Point2D(5, 8), new Point2D(12, 2) }, Green, "1"),
            new BlockReferenceEntity("Door", new Point2D(30, 30), 0.5, 1.0, Red, "2"),
        };
        string path = Path.Combine(Path.GetTempPath(), $"kenga_{Guid.NewGuid():N}.kenga");
        try
        {
            CadDocumentIO.SaveNative(path, entities, new List<CadBlockDefinition>());
            var (back, _) = CadDocumentIO.LoadNative(path);
            Assert.Equal(3, back.Count);
            Assert.Contains(back, e => e is EllipseEntity);
            Assert.Contains(back, e => e is SplineEntity);
            Assert.Contains(back, e => e is BlockReferenceEntity);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void MText_RoundTrip()
    {
        var back = RoundTrip(new List<CadEntity>
        {
            new MTextEntity(new Point2D(15, 25), "Первая\nВторая", Red, "0", 18, 100)
        });
        var mt = Assert.IsType<MTextEntity>(Assert.Single(back));
        Assert.Equal(15, mt.Position.X, 3);
        Assert.Equal(25, mt.Position.Y, 3);
        Assert.Equal(18, mt.Height, 3);
        Assert.Equal(2, mt.Lines.Count);
        Assert.Equal("Вторая", mt.Lines[1]);
    }

    [Fact]
    public void DimDiameter_RoundTrip()
    {
        var back = RoundTrip(new List<CadEntity>
        {
            new DimDiameterEntity(new Point2D(10, 20), 30, new Point2D(40, 20), Red, "0")
        });
        var dd = Assert.IsType<DimDiameterEntity>(Assert.Single(back));
        Assert.Equal(10, dd.Center.X, 2);
        Assert.Equal(20, dd.Center.Y, 2);
        Assert.Equal(30, dd.Radius, 2);
        Assert.Equal(60, dd.Diameter, 2);
    }

    [Fact]
    public void DimAngular_RoundTrip()
    {
        var back = RoundTrip(new List<CadEntity>
        {
            new DimAngularEntity(new Point2D(0, 0), new Point2D(100, 0),
                new Point2D(0, 100), new Point2D(40, 40), Red, "0")
        });
        var da = Assert.IsType<DimAngularEntity>(Assert.Single(back));
        Assert.Equal(90, da.AngleDeg, 1);
        Assert.Equal(100, da.P1.X, 2);
        Assert.Equal(100, da.P2.Y, 2);
    }

    [Fact]
    public void BlockAttributes_RoundTrip()
    {
        // Блок с определениями атрибутов (ATTDEF) + вставка с значением (ATTREF).
        string path = TempDxf();
        try
        {
            var blocks = new List<CadBlockDefinition>
            {
                new CadBlockDefinition
                {
                    Name = "Door",
                    BasePoint = new Point2D(0, 0),
                    Entities = { new LineEntity(new Point2D(0, 0), new Point2D(10, 0)) },
                    Attributes =
                    {
                        new BlockAttributeDefinition
                        {
                            Tag = "NAME",
                            DefaultValue = "Door",
                            Position = new Point2D(2, 1),
                            Height = 12
                        }
                    }
                }
            };
            var br = new BlockReferenceEntity("Door", new Point2D(30, 40), 0, 1.0, Red, "0");
            br.AttributeValues["NAME"] = "MainDoor";

            NetDxfIO.Export(path, new List<CadEntity> { br }, blocks: blocks);
            var doc = NetDxfIO.ImportDocument(path);

            var blk = Assert.Single(doc.Blocks);
            Assert.Equal(1, blk.Attributes.Count);
            Assert.Equal("NAME", blk.Attributes[0].Tag);
            Assert.Equal("Door", blk.Attributes[0].DefaultValue);

            var rb = Assert.Single(doc.Entities.OfType<BlockReferenceEntity>());
            Assert.Equal("Door", rb.BlockName);
            Assert.Equal("MainDoor", rb.AttributeValues["NAME"]);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
