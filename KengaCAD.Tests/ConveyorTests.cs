using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Тесты конвейера: добавление/удаление объектов, движение, удаление за концом.
/// </summary>
public class ConveyorTests
{
    [Fact]
    public void AddItemStartsAtStartX()
    {
        var conveyor = new Conveyor { StartX = 0, EndX = 1000, CenterY = 50 };
        var item = conveyor.AddItem("Part1", sizeMm: 50);

        Assert.Equal("Part1", item.Name);
        Assert.Equal(0, item.X);
        Assert.Equal(50, item.Y);
        Assert.Equal(50, item.SizeMm);
    }

    [Fact]
    public void AdvanceMovesItemsAlongX()
    {
        var conveyor = new Conveyor { StartX = 0, EndX = 1000, SpeedMmS = 100 };
        conveyor.AddItem("Part1");

        conveyor.Advance(1000); // 1 секунда при 100 мм/с = 100 мм

        var item = conveyor.FindItem("Part1");
        Assert.NotNull(item);
        Assert.Equal(100, item!.X, 1);
    }

    [Fact]
    public void AdvanceRemovesItemsPastEnd()
    {
        var conveyor = new Conveyor { StartX = 0, EndX = 100, SpeedMmS = 100 };
        conveyor.AddItem("Part1");

        conveyor.Advance(2000); // 2 секунды при 100 мм/с = 200 мм, но конвейер кончается на 100

        var item = conveyor.FindItem("Part1");
        Assert.Null(item); // объект удалён, так как X > EndX
        Assert.Empty(conveyor.Items);
    }

    [Fact]
    public void RemoveItemByName()
    {
        var conveyor = new Conveyor();
        conveyor.AddItem("Part1");
        conveyor.AddItem("Part2");

        bool removed = conveyor.RemoveItem("Part1");

        Assert.True(removed);
        Assert.Single(conveyor.Items);
        Assert.Equal("Part2", conveyor.Items[0].Name);
    }

    [Fact]
    public void RemoveNonexistentItemReturnsFalse()
    {
        var conveyor = new Conveyor();
        conveyor.AddItem("Part1");

        bool removed = conveyor.RemoveItem("Part2");

        Assert.False(removed);
        Assert.Single(conveyor.Items);
    }

    [Fact]
    public void ClearRemovesAllItems()
    {
        var conveyor = new Conveyor();
        conveyor.AddItem("Part1");
        conveyor.AddItem("Part2");

        conveyor.Clear();

        Assert.Empty(conveyor.Items);
    }

    [Fact]
    public void FindItemReturnsNullForNonexistent()
    {
        var conveyor = new Conveyor();
        conveyor.AddItem("Part1");

        var item = conveyor.FindItem("Part2");

        Assert.Null(item);
    }

    [Fact]
    public void EmptyNameThrows()
    {
        var conveyor = new Conveyor();
        Assert.Throws<ArgumentException>(() => conveyor.AddItem("", 50));
    }

    [Fact]
    public void MultipleItemsMoveIndependently()
    {
        var conveyor = new Conveyor { StartX = 0, EndX = 1000, SpeedMmS = 50 };
        var item1 = conveyor.AddItem("Part1");
        var item2 = conveyor.AddItem("Part2");

        // Продвинем конвейер на 2 секунды: 50 мм/с * 2 с = 100 мм
        conveyor.Advance(2000);

        Assert.Equal(100, item1.X, 1);
        Assert.Equal(100, item2.X, 1);
    }
}