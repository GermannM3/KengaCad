using System;
using System.Collections.Generic;

using System.Linq;

namespace KengaCAD.Tests;

/// <summary>
/// Маппинг панели UI в настройки рабочей плоскости.
///
/// Логика вынесена в ядро, поэтому проверяется без WPF: какой пункт комбобокса какому
/// значению соответствует и как читается число, набранное оператором.
/// </summary>
public class WorkplaneUiMappingTests
{
    [Theory]
    [InlineData(0, WorkPlane.XY)]
    [InlineData(1, WorkPlane.XZ)]
    [InlineData(2, WorkPlane.YZ)]
    [InlineData(3, WorkPlane.XY)]   // неизвестный индекс → безопасное значение по умолчанию
    [InlineData(-1, WorkPlane.XY)]
    [InlineData(null, WorkPlane.XY)]
    public void PlaneFromIndex_MapsKnownAndFallsBack(int? index, WorkPlane expected)
        => Assert.Equal(expected, WorkplaneUiMapping.PlaneFromIndex(index));

    [Theory]
    [InlineData(0, ToolAttitude.Perpendicular)]
    [InlineData(1, ToolAttitude.Down)]
    [InlineData(2, ToolAttitude.Custom)]
    [InlineData(9, ToolAttitude.Perpendicular)]
    [InlineData(null, ToolAttitude.Perpendicular)]
    public void AttitudeFromIndex_MapsKnownAndFallsBack(int? index, ToolAttitude expected)
        => Assert.Equal(expected, WorkplaneUiMapping.AttitudeFromIndex(index));

    [Theory]
    [InlineData("0", 0.0)]
    [InlineData("400", 400.0)]
    [InlineData(" 400 ", 400.0)]
    [InlineData("-12.5", -12.5)]
    [InlineData("0,5", 0.5)]        // запятая как десятичный разделитель
    [InlineData("1.25", 1.25)]
    [InlineData("1 250", 1250.0)]   // пробел как разделитель тысяч
    [InlineData("1.234,5", 1234.5)] // европейский стиль: точка — тысячи, запятая — разделитель
    public void NumberFromText_AcceptsDotAndComma(string text, double expected)
        => Assert.Equal(expected, WorkplaneUiMapping.NumberFromText(text, -999), 9);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("--")]
    [InlineData("1.2.3")]
    public void NumberFromText_GarbageFallsBack(string? text)
        => Assert.Equal(7.5, WorkplaneUiMapping.NumberFromText(text, 7.5), 9);

    [Fact]
    public void StepFromText_RejectsZeroAndNegative()
    {
        Assert.Equal(10.0, WorkplaneUiMapping.StepFromText("0", 10.0), 9);
        Assert.Equal(10.0, WorkplaneUiMapping.StepFromText("-5", 10.0), 9);
        Assert.Equal(10.0, WorkplaneUiMapping.StepFromText("", 10.0), 9);
        Assert.Equal(25.0, WorkplaneUiMapping.StepFromText("25", 10.0), 9);
    }

    [Fact]
    public void MappingDrivesRealTrajectory()
    {
        // Связка «индекс комбобокса → настройки → траектория» должна давать разные результаты,
        // иначе панель есть, а на траекторию не влияет.
        var contour = new[] { ContourPrimitive.Line(0, 0, 100, 0) };

        var xy = WorkplaneToolpath.Build(contour, 10, new WorkplaneSettings
        {
            Plane = WorkplaneUiMapping.PlaneFromIndex(0),
            Attitude = WorkplaneUiMapping.AttitudeFromIndex(0)
        });
        var xz = WorkplaneToolpath.Build(contour, 10, new WorkplaneSettings
        {
            Plane = WorkplaneUiMapping.PlaneFromIndex(1),
            Attitude = WorkplaneUiMapping.AttitudeFromIndex(0),
            Offset = 300
        });

        Assert.All(xy, p => Assert.Equal(0, p.Z, 9));
        Assert.All(xz, p => Assert.Equal(300, p.Y, 9));
        Assert.Equal(180, xy[0].Rx, 9);
        Assert.Equal(90, xz[0].Rx, 9);
    }
}
