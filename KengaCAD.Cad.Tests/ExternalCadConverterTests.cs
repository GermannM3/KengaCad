using System;
using System.IO;
using Xunit;

namespace KengaCAD.CadTests;

/// <summary>
/// ExternalCadConverter: DWG → DXF (ODA File Converter) и STEP/IGES → STL (FreeCAD).
/// Без внешних инструментов конвертация должна честно возвращать null,
/// а не падать и не выдавать пустой файл.
/// </summary>
public class ExternalCadConverterTests
{
    [Fact]
    public void TryConvertToDxf_MissingFileReturnsNull()
    {
        var result = ExternalCadConverter.TryConvertToDxf("Z:\\no_such_file_12345.dwg");
        Assert.Null(result);
    }

    [Fact]
    public void TryConvertToDxf_ExistingFileWithoutConverterReturnsNull()
    {
        // Файл есть, но ODA/FreeCAD не настроены — честный отказ (null), без исключения.
        string path = Path.Combine(Path.GetTempPath(), $"kenga_dwg_{Guid.NewGuid():N}.dwg");
        File.WriteAllText(path, "not a real dwg");
        try
        {
            var result = ExternalCadConverter.TryConvertToDxf(path);
            Assert.Null(result);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void TryConvertStepToStl_MissingFileReturnsNull()
    {
        var result = ExternalCadConverter.TryConvertStepToStl("Z:\\no_such_file_12345.step");
        Assert.Null(result);
    }

    [Fact]
    public void DependencyStatus_IsReadable()
    {
        var status = ExternalCadConverter.GetDependencyStatus();
        Assert.False(string.IsNullOrWhiteSpace(status.Summary));
        Assert.Contains("FreeCAD", status.Summary);
        Assert.Contains("ODA", status.Summary);
        // Detail объясняет, где взять инструменты.
        Assert.Contains("freecad.org", status.Detail, StringComparison.OrdinalIgnoreCase);
    }
}