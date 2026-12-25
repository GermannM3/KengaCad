using System.Text.Json;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>Панель свойств слоя: стиль слоя и его сериализация.</summary>
public class LayerStyleTests
{
    [Fact]
    public void SetStyleChangesLayerColorLinetypeLineweight()
    {
        var doc = new CadDocument();
        doc.Layers.Add("Dimensions");
        var layer = doc.Layers["Dimensions"];
        var ok = doc.Layers.SetStyle("Dimensions",
            CadColor.FromRgb(255, 0, 0), "Dashed", 0.5);

        Assert.True(ok);
        Assert.Equal(CadColor.FromRgb(255, 0, 0), layer.Color);
        Assert.Equal("Dashed", layer.Linetype);
        Assert.Equal(0.5, layer.Lineweight);
    }

    [Fact]
    public void SetStyleWithNullsKeepsOtherProperties()
    {
        var doc = new CadDocument();
        var layer = doc.Layers["0"];
        layer.Color = CadColor.FromRgb(10, 20, 30);
        var ok = doc.Layers.SetStyle("0", null, "Dotted", null);

        Assert.True(ok);
        Assert.Equal(CadColor.FromRgb(10, 20, 30), layer.Color);
        Assert.Equal("Dotted", layer.Linetype);
    }

    [Fact]
    public void SetStyleUnknownLayerReturnsFalse()
    {
        var doc = new CadDocument();
        Assert.False(doc.Layers.SetStyle("Нет", null, "Dashed", null));
    }

    [Fact]
    public void EntityLinetypeLineweightSurviveRoundTrip()
    {
        var doc = new CadDocument();
        var line = new LineEntity(new Point2D(0, 0), new Point2D(10, 0),
            CadColor.FromRgb(255, 0, 0), "Dimensions");
        line.Linetype = "Dashed";
        line.Lineweight = 0.7;
        doc.Entities.Add(line);

        var json = DocumentSerializer.Serialize(doc);
        var restored = DocumentSerializer.Deserialize(json);
        var r = Assert.IsType<LineEntity>(Assert.Single(restored.Entities));

        Assert.Equal("Dashed", r.Linetype);
        Assert.Equal(0.7, r.Lineweight);
    }

    [Fact]
    public void OldFileWithoutLinetypeStillLoads()
    {
        // Файл 3.2.0 без Linetype/Lineweight — свойства остаются пустыми/нулём.
        var json = """
        {
          "Version": "3.2.0",
          "Entities": [
            { "Type": "LINE", "X0": 0, "Y0": 0, "X1": 5, "Y1": 5, "Color": "White", "Layer": "0" }
          ],
          "Layers": [],
          "CurrentLayer": "0"
        }
        """;
        var doc = DocumentSerializer.Deserialize(json);
        var line = Assert.IsType<LineEntity>(Assert.Single(doc.Entities));
        Assert.Equal("", line.Linetype);
        Assert.Equal(0, line.Lineweight);
    }

    [Fact]
    public void CloneCopiesLinetypeAndLineweight()
    {
        var line = new LineEntity(new Point2D(0, 0), new Point2D(1, 1),
            CadColor.FromRgb(1, 2, 3), "0");
        line.Linetype = "Dotted";
        line.Lineweight = 0.35;

        var copy = line.Clone();
        Assert.Equal("Dotted", copy.Linetype);
        Assert.Equal(0.35, copy.Lineweight);
    }

    [Fact]
    public void LinetypeIsWrittenToCurrentVersion()
    {
        var doc = new CadDocument();
        var line = new LineEntity(new Point2D(0, 0), new Point2D(1, 1),
            CadColor.FromRgb(255, 255, 255), "0");
        line.Linetype = "Dashed";
        doc.Entities.Add(line);

        var json = DocumentSerializer.Serialize(doc);
        Assert.Contains("\"Linetype\": \"Dashed\"", json);
        Assert.Contains("\"Lineweight\": 0", json);
    }
}