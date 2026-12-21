using System;
using System.IO;

namespace KengaCAD.Core;

/// <summary>
/// Аварийное сохранение документа. Если приложение упало, чертёж восстанавливается
/// из каталога восстановления при следующем запуске — оператор не теряет работу.
///
/// Файл пишется во временный файл и переименовывается: так падение посреди записи
/// не оставляет полуписанного .kengacad.
/// </summary>
public static class ProjectRecovery
{
    /// <summary>Каталог автосохранений. Путь можно переопределить — это нужно тестам.</summary>
    public static string RecoveryDirectory { get; set; } = DefaultDirectory();

    private static string DefaultDirectory()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(root)) root = Path.GetTempPath();
        return Path.Combine(root, "KengaCAD", "recovery");
    }

    /// <summary>Путь файла автосохранения для документа. Пустое имя → recovery-файл по времени.</summary>
    public static string AutoSavePath(string documentPath, string documentName)
    {
        string stem = !string.IsNullOrWhiteSpace(documentPath)
            ? Path.GetFileNameWithoutExtension(documentPath)
            : (!string.IsNullOrWhiteSpace(documentName) ? documentName : "drawing");
        foreach (var c in Path.GetInvalidFileNameChars()) stem = stem.Replace(c, '_');
        return Path.Combine(RecoveryDirectory, stem + ".autorecover.kengacad");
    }

    /// <summary>Записать автосохранение. Бросает исключение только если каталог не создаётся.</summary>
    public static void AutoSave(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Directory.CreateDirectory(RecoveryDirectory);

        string path = AutoSavePath(document.FilePath, document.Name);
        string tmp = path + ".tmp";
        DocumentSerializer.Save(tmp, document);
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Есть ли сохранённый чертёж для этого документа.</summary>
    public static bool HasRecovery(string documentPath, string documentName) =>
        File.Exists(AutoSavePath(documentPath, documentName));

    /// <summary>Прочитать автосохранение. Null — файла нет или он не читается.</summary>
    public static CadDocument? TryRecover(string documentPath, string documentName)
    {
        string path = AutoSavePath(documentPath, documentName);
        if (!File.Exists(path)) return null;
        try
        {
            return DocumentMigration.LoadAny(path);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException
                                      or System.Text.Json.JsonException)
        {
            // Битый файл не должен ронять запуск: оператор просто продолжит без восстановления.
            return null;
        }
    }

    /// <summary>Удалить автосохранение после успешного открытия или сохранения.</summary>
    public static void ClearRecovery(string documentPath, string documentName)
    {
        string path = AutoSavePath(documentPath, documentName);
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { /* не критично: файл чистится при следующем автосохранении */ }
    }
}