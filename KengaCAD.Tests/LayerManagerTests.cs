using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Менеджер слоёв и сериализация 3.1.0: имена, видимость, заморозка,
/// блокировка, текущий слой, перенос при открытии файла.
/// </summary>
public class LayerManagerTests
{
    private static LineEntity Line(string layer) =>
        new(new Point2D(0, 0), new Point2D(10, 0), CadColor.FromRgb(255, 255, 255), layer);

    [Fact]
    public void ZeroLayerExistsByDefault()
    {
        var layers = new LayerManager();
        Assert.Equal(1, layers.Count);
        Assert.True(layers.Exists("0"));
        Assert.Equal("0", layers.Current);
    }

    [Fact]
    public void AddDuplicateLayerReturnsNull()
    {
        var layers = new LayerManager();
        Assert.NotNull(layers.Add("Контур"));
        Assert.Null(layers.Add("Контур"));
        Assert.Equal(2, layers.Count);
    }

    [Fact]
    public void ZeroLayerCannotBeRemoved()
    {
        var layers = new LayerManager();
        Assert.False(layers.Remove("0"));
        Assert.True(layers.Exists("0"));
    }

    [Fact]
    public void LayerWithEntitiesCannotBeRemoved()
    {
        var doc = new CadDocument();
        doc.Layers.Add("Контур");
        doc.Entities.Add(Line("Контур"));

        Assert.False(doc.Layers.Remove("Контур", doc));
        Assert.True(doc.Layers.Exists("Контур"));
    }

    [Fact]
    public void EmptyLayerIsRemovedAndCurrentFallsBackToZero()
    {
        var doc = new CadDocument();
        doc.Layers.Add("Разовый");
        doc.Layers.SetCurrent("Разовый");

        Assert.True(doc.Layers.Remove("Разовый", doc));
        Assert.Equal("0", doc.Layers.Current);
    }

    [Fact]
    public void SetCurrentUnknownLayerThrows()
    {
        var layers = new LayerManager();
        Assert.Throws<KeyNotFoundException>(() => layers.SetCurrent("Нет такого"));
    }

    [Fact]
    public void FrozenAndOffLayersAreInvisible()
    {
        var layers = new LayerManager();
        var frozen = layers.Add("Заморожен")!;
        frozen.Frozen = true;
        var hidden = layers.Add("Скрыт")!;
        hidden.Visible = false;

        Assert.True(layers.IsVisible(Line("0")));
        Assert.False(layers.IsVisible(Line("Заморожен")));
        Assert.False(layers.IsVisible(Line("Скрыт")));
    }

    [Fact]
    public void LockedLayerIsNotEditable()
    {
        var layers = new LayerManager();
        layers.Add("Блок")!.Locked = true;

        Assert.True(layers.IsVisible(Line("Блок")));
        Assert.False(layers.IsEditable(Line("Блок")));
        Assert.True(layers.IsEditable(Line("0")));
    }

    [Fact]
    public void VisibleEntitiesFiltersByLayer()
    {
        var layers = new LayerManager();
        layers.Add("Скрыт")!.Visible = false;

        var all = new List<CadEntity> { Line("0"), Line("Скрыт"), Line("0") };
        Assert.Equal(2, layers.VisibleEntities(all).Count);
    }

    [Fact]
    public void ChangedEventFiresOnLayerOperations()
    {
        var layers = new LayerManager();
        int raised = 0;
        layers.Changed += () => raised++;

        layers.Add("Один");
        layers.SetCurrent("Один");
        layers.Remove("Один");

        Assert.Equal(3, raised);
    }

    [Fact]
    public void LayerPropertiesRoundTrip()
    {
        var doc = new CadDocument();
        doc.Layers.Add("Контур")!
            .Visible = false;
        doc.Layers.Add("Оси")!.Frozen = true;
        doc.Layers.Add("Болт")!.Locked = true;
        doc.Layers["Болт"].Color = CadColor.FromRgb(255, 0, 0);
        doc.Layers["Болт"].Linetype = "Dashed";
        doc.Layers["Болт"].Lineweight = 0.5;
        doc.Layers.SetCurrent("Оси");

        string json = DocumentSerializer.Serialize(doc);
        Assert.Contains("\"3.1.0\"", json);

        var back = DocumentSerializer.Deserialize(json);
        Assert.Equal(4, back.Layers.Count);
        Assert.False(back.Layers["Контур"].Visible);
        Assert.True(back.Layers["Оси"].Frozen);
        Assert.True(back.Layers["Болт"].Locked);
        Assert.Equal(CadColor.FromRgb(255, 0, 0), back.Layers["Болт"].Color);
        Assert.Equal("Dashed", back.Layers["Болт"].Linetype);
        Assert.Equal(0.5, back.Layers["Болт"].Lineweight, 6);
        Assert.Equal("Оси", back.Layers.Current);
    }

    [Fact]
    public void OldFileWithoutLayersGetsLayersFromEntities()
    {
        string path = Path.Combine(Path.GetTempPath(), $"kenga_layers_{Guid.NewGuid():N}.kengacad");
        try
        {
            var doc = new CadDocument();
            doc.Entities.Add(Line("Контур"));
            doc.Entities.Add(Line("Размеры"));
            DocumentSerializer.Save(path, doc);

            // Убираем блок слоёв из файла: имитация документа, записанного в 3.0.0.
            string json = File.ReadAllText(path);
            json = System.Text.RegularExpressions.Regex.Replace(json,
                @"""Layers"":\s*\[[\s\S]*?\],\s*""CurrentLayer""", "\"CurrentLayer\"");

            var back = DocumentSerializer.Deserialize(json);
            Assert.True(back.Layers.Exists("Контур"));
            Assert.True(back.Layers.Exists("Размеры"));
            // «0» + два слоя из сущностей.
            Assert.Equal(3, back.Layers.Count);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void EntityOnUnknownLayerIsVisibleByDefault()
    {
        var layers = new LayerManager();
        // Слой не описан в менеджере (файл записан до слоёв): рисуем как «0».
        Assert.True(layers.IsVisible(Line("Нет такого")));
    }
}