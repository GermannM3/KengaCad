using System;
using System.IO;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Cad.Tests;

/// <summary>
/// PdfExporter.ExportSheet: лист с рамкой и штампом.
/// </summary>
public class PdfSheetTests
{
    [Fact]
    public void ExportSheetCreatesPdf()
    {
        string path = Path.Combine(Path.GetTempPath(), $"kenga_sheet_{Guid.NewGuid():N}.pdf");
        try
        {
            var doc = new CadDocument();
            doc.Entities.Add(new LineEntity(new Point2D(0, 0), new Point2D(100, 0)));
            doc.Sheets.Add(new Sheet
            {
                Name = "Лист 1",
                Format = SheetFormat.A3,
                Scale = 1.0,
                Title = "Тест",
                Author = "Kenga",
                Number = "Ч-001"
            });

            Assert.True(PdfExporter.ExportSheet(doc.Entities, doc.Sheets[0], path));
            Assert.True(File.Exists(path));
            Assert.True(new FileInfo(path).Length > 100);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void ExportSheetWithoutTitleBlock()
    {
        string path = Path.Combine(Path.GetTempPath(), $"kenga_sheet_{Guid.NewGuid():N}.pdf");
        try
        {
            var doc = new CadDocument();
            doc.Entities.Add(new CircleEntity(new Point2D(0, 0), 50));
            doc.Sheets.Add(new Sheet
            {
                Format = SheetFormat.A4,
                ShowTitleBlock = false,
                ShowFrame = false
            });

            Assert.True(PdfExporter.ExportSheet(doc.Entities, doc.Sheets[0], path));
            Assert.True(File.Exists(path));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}