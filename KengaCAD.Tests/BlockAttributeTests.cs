using System.Collections.Generic;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Атрибуты блоков (ATTDEF/ATTREF): определения, значения вставок,
/// сериализация .kenga и Clone.
/// </summary>
public class BlockAttributeTests
{
    [Fact]
    public void BlockAttributeDefinition_CloneKeepsAll()
    {
        var a = new BlockAttributeDefinition
        {
            Tag = "NAME",
            DefaultValue = "Door",
            Position = new Point2D(5, 6),
            Height = 14
        };
        var c = a.Clone();
        Assert.Equal("NAME", c.Tag);
        Assert.Equal("Door", c.DefaultValue);
        Assert.Equal(5, c.Position.X, 6);
        Assert.Equal(6, c.Position.Y, 6);
        Assert.Equal(14, c.Height, 6);
    }

    [Fact]
    public void BlockReference_CloneCopiesAttributeValues()
    {
        var b = new BlockReferenceEntity("Door", new Point2D(10, 20), 0.5, 2.0);
        b.AttributeValues["NAME"] = "MainDoor";
        b.AttributeValues["QTY"] = "1";
        var c = (BlockReferenceEntity)b.Clone();
        Assert.Equal("MainDoor", c.AttributeValues["NAME"]);
        Assert.Equal("1", c.AttributeValues["QTY"]);
        Assert.NotSame(b.AttributeValues, c.AttributeValues);
    }

    [Fact]
    public void BlockAttributes_RoundTrip()
    {
        var doc = new CadDocument();
        doc.Blocks.Add(new CadBlockDefinition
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
                },
                new BlockAttributeDefinition
                {
                    Tag = "QTY",
                    DefaultValue = "1",
                    Position = new Point2D(2, 4),
                    Height = 10
                }
            }
        });
        var br = new BlockReferenceEntity("Door", new Point2D(30, 40), 0, 1.0);
        br.AttributeValues["NAME"] = "MainDoor";
        doc.Entities.Add(br);

        var json = DocumentSerializer.Serialize(doc);
        var restored = DocumentSerializer.Deserialize(json);

        var blk = Assert.Single(restored.Blocks);
        Assert.Equal(2, blk.Attributes.Count);
        var name = blk.Attributes.First(a => a.Tag == "NAME");
        Assert.Equal("Door", name.DefaultValue);
        Assert.Equal(2, name.Position.X, 6);
        Assert.Equal(1, name.Position.Y, 6);
        Assert.Equal(12, name.Height, 6);

        var rb = Assert.Single(restored.Entities.OfType<BlockReferenceEntity>());
        Assert.Equal("MainDoor", rb.AttributeValues["NAME"]);
    }
}