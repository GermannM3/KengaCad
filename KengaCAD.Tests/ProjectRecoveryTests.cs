using System;
using System.IO;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Аварийное восстановление: файл пишется атомарно, читается старым десериализатором
/// и удаляется после успешного открытия.
/// </summary>
public class ProjectRecoveryTests : IDisposable
{
    private readonly string _oldDir = ProjectRecovery.RecoveryDirectory;

    public ProjectRecoveryTests()
    {
        ProjectRecovery.RecoveryDirectory = Path.Combine(Path.GetTempPath(), $"kenga_rec_{Guid.NewGuid():N}");
    }

    public void Dispose()
    {
        try { if (Directory.Exists(ProjectRecovery.RecoveryDirectory)) Directory.Delete(ProjectRecovery.RecoveryDirectory, true); }
        catch (IOException) { }
        ProjectRecovery.RecoveryDirectory = _oldDir;
    }

    private static CadDocument Doc(string name)
    {
        var doc = new CadDocument { Name = name };
        doc.Entities.Add(new LineEntity(new Point2D(0, 0), new Point2D(100, 0), CadColor.FromRgb(255, 0, 0), "0"));
        doc.Entities.Add(new CircleEntity(new Point2D(50, 50), 25));
        doc.Blocks.Add(new CadBlockDefinition
        {
            Name = "Болт",
            BasePoint = new Point2D(1, 2),
            Entities = { new LineEntity(new Point2D(0, 0), new Point2D(5, 0)) }
        });
        return doc;
    }

    [Fact]
    public void AutoSaveThenRecoverKeepsEntitiesAndBlocks()
    {
        var doc = Doc("Фланец");
        ProjectRecovery.AutoSave(doc);

        Assert.True(ProjectRecovery.HasRecovery("", "Фланец"));
        var back = ProjectRecovery.TryRecover("", "Фланец");

        Assert.NotNull(back);
        Assert.Equal(2, back!.Entities.Count);
        Assert.Single(back.Blocks);
        Assert.Equal("Болт", back.Blocks[0].Name);
    }

    [Fact]
    public void AutoSaveUsesDocumentPathWhenPresent()
    {
        var doc = Doc("Деталь");
        doc.FilePath = @"D:\work\деталь.kengacad";
        ProjectRecovery.AutoSave(doc);

        string path = ProjectRecovery.AutoSavePath(doc.FilePath, doc.Name);
        Assert.True(File.Exists(path));
        Assert.Contains("деталь", Path.GetFileName(path));
    }

    [Fact]
    public void AutoSaveReplacesPreviousState()
    {
        var doc = Doc("Один");
        ProjectRecovery.AutoSave(doc);

        doc.Entities.Clear();
        doc.Entities.Add(new LineEntity(new Point2D(0, 0), new Point2D(7, 0)));
        ProjectRecovery.AutoSave(doc);

        var back = ProjectRecovery.TryRecover("", "Один");
        Assert.NotNull(back);
        Assert.Single(back!.Entities);
        // Временный файл не остаётся — иначе каталог засоряется.
        Assert.Empty(Directory.GetFiles(ProjectRecovery.RecoveryDirectory, "*.tmp"));
    }

    [Fact]
    public void ClearRecoveryRemovesFile()
    {
        ProjectRecovery.AutoSave(Doc("Временный"));
        Assert.True(ProjectRecovery.HasRecovery("", "Временный"));

        ProjectRecovery.ClearRecovery("", "Временный");

        Assert.False(ProjectRecovery.HasRecovery("", "Временный"));
        Assert.Null(ProjectRecovery.TryRecover("", "Временный"));
    }

    [Fact]
    public void CorruptedFileIsIgnoredNotThrown()
    {
        Directory.CreateDirectory(ProjectRecovery.RecoveryDirectory);
        File.WriteAllText(ProjectRecovery.AutoSavePath("", "Битый"), "{ не json");

        Assert.Null(ProjectRecovery.TryRecover("", "Битый"));
    }
}