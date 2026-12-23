using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Тесты датчиков: срабатывание по расстоянию, проверка объектов конвейера и TCP робота.
/// </summary>
public class SensorTests
{
    [Fact]
    public void SensorTriggeredWithinRange()
    {
        var sensor = new Sensor { Name = "S1", X = 0, Y = 0, Z = 0, RangeMm = 100 };

        bool triggered = sensor.IsTriggered(50, 0, 0); // расстояние 50 мм < 100 мм

        Assert.True(triggered);
    }

    [Fact]
    public void SensorNotTriggeredOutsideRange()
    {
        var sensor = new Sensor { Name = "S1", X = 0, Y = 0, Z = 0, RangeMm = 100 };

        bool triggered = sensor.IsTriggered(150, 0, 0); // расстояние 150 мм > 100 мм

        Assert.False(triggered);
    }

    [Fact]
    public void SensorTriggeredAtExactRange()
    {
        var sensor = new Sensor { Name = "S1", X = 0, Y = 0, Z = 0, RangeMm = 100 };

        bool triggered = sensor.IsTriggered(100, 0, 0); // расстояние ровно 100 мм

        Assert.True(triggered);
    }

    [Fact]
    public void Sensor3DDistance()
    {
        var sensor = new Sensor { Name = "S1", X = 0, Y = 0, Z = 0, RangeMm = 100 };

        // Точка (60, 80, 0) имеет расстояние 100 мм (60-80-100 треугольник)
        bool triggered = sensor.IsTriggered(60, 80, 0);

        Assert.True(triggered);
    }

    [Fact]
    public void SensorNotTriggeredIn3D()
    {
        var sensor = new Sensor { Name = "S1", X = 0, Y = 0, Z = 0, RangeMm = 100 };

        // Точка (60, 80, 60) имеет расстояние ~120 мм > 100 мм
        bool triggered = sensor.IsTriggered(60, 80, 60);

        Assert.False(triggered);
    }

    [Fact]
    public void SensorTriggeredByConveyorItem()
    {
        var sensor = new Sensor { Name = "S1", X = 100, Y = 0, Z = 0, RangeMm = 50 };
        var item = new ConveyorItem { Name = "Part1", X = 120, Y = 0, Z = 0 };

        bool triggered = sensor.IsTriggeredBy(item);

        Assert.True(triggered);
    }

    [Fact]
    public void SensorNotTriggeredByConveyorItem()
    {
        var sensor = new Sensor { Name = "S1", X = 100, Y = 0, Z = 0, RangeMm = 50 };
        var item = new ConveyorItem { Name = "Part1", X = 200, Y = 0, Z = 0 };

        bool triggered = sensor.IsTriggeredBy(item);

        Assert.False(triggered);
    }

    [Fact]
    public void SensorTriggeredByTcp()
    {
        var sensor = new Sensor { Name = "S1", X = 500, Y = 300, Z = 200, RangeMm = 100 };
        var tcp = (X: 550.0, Y: 300.0, Z: 200.0);

        bool triggered = sensor.IsTriggeredByTcp(tcp);

        Assert.True(triggered);
    }

    [Fact]
    public void SensorNotTriggeredByNullItem()
    {
        var sensor = new Sensor { Name = "S1", X = 0, Y = 0, Z = 0, RangeMm = 100 };

        bool triggered = sensor.IsTriggeredBy(null!);

        Assert.False(triggered);
    }

    [Fact]
    public void MultipleSensorsSamePosition()
    {
        var sensor1 = new Sensor { Name = "S1", X = 0, Y = 0, Z = 0, RangeMm = 100 };
        var sensor2 = new Sensor { Name = "S2", X = 0, Y = 0, Z = 0, RangeMm = 100 };

        bool triggered1 = sensor1.IsTriggered(50, 0, 0);
        bool triggered2 = sensor2.IsTriggered(50, 0, 0);

        Assert.True(triggered1);
        Assert.True(triggered2);
    }
}