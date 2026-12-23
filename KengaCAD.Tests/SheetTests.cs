using System;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Листы (Sheet): формат, масштаб, сериализация.
/// </summary>
public class SheetTests
{
    [Fact]
    public void SheetDefaultFormat()
    {
        var sheet = new Sheet();
        Assert.Equal(SheetFormat.A3, sheet.Format);
        Assert.Equal(420, sheet.WidthMm, 6);
        Assert.Equal(297, sheet.HeightMm, 6);
        Assert.Equal(1.0, sheet.Scale, 6);
    }

    [Fact]
    public void SheetFormatsHaveSizes()
    {
        Assert.Equal(297, new Sheet { Format = SheetFormat.A4 }.WidthMm, 6);
        Assert.Equal(594, new Sheet { Format = SheetFormat.A2 }.WidthMm, 6);
        Assert.Equal(841, new Sheet { Format = SheetFormat.A1 }.WidthMm, 6);
        Assert.Equal(1189, new Sheet { Format = SheetFormat.A0 }.WidthMm, 6);
    }

    [Fact]
    public void DocumentHasEmptySheetsByDefault()
    {
        var doc = new CadDocument();
        Assert.Empty(doc.Sheets);
    }

    [Fact]
    public void SheetRoundTrip()
    {
        var doc = new CadDocument();
        doc.Sheets.Add(new Sheet
        {
            Name = "Лист 1",
            Format = SheetFormat.A2,
            Scale = 0.5,
            Title = "Сборочный чертёж",
            Author = "Kenga",
            Number = "Ч-001"
        });
        var json = DocumentSerializer.Serialize(doc);
        var restored = DocumentSerializer.Deserialize(json);
        var s = Assert.Single(restored.Sheets);
        Assert.Equal("Лист 1", s.Name);
        Assert.Equal(SheetFormat.A2, s.Format);
        Assert.Equal(0.5, s.Scale, 6);
        Assert.Equal("Сборочный чертёж", s.Title);
        Assert.Equal("Kenga", s.Author);
        Assert.Equal("Ч-001", s.Number);
    }

    [Fact]
    public void OldFileWithoutSheetsGetsDefault()
    {
        var json = """
        {"Version":"3.0.0","Name":"x","Entities":[],"Blocks":[]}
        """;
        var doc = DocumentSerializer.Deserialize(json);
        var s = Assert.Single(doc.Sheets);
        Assert.Equal("Лист 1", s.Name);
        Assert.Equal(SheetFormat.A3, s.Format);
    }
}