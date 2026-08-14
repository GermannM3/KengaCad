using System.Text;

namespace KengaCAD;

/// <summary>
/// Цеховой сценарий: ноут → флешка → терминал контроллера (без сети).
/// </summary>
public static class UsbProgramPack
{
    public sealed record PackInfo(
        string BrandKey,
        string FileName,
        string SuggestedSubfolder,
        string PendantHintRu);

    public static PackInfo ForBrand(string brand)
    {
        var key = (brand ?? "yaskawa").Trim().ToLowerInvariant();
        return key switch
        {
            "abb" => new PackInfo("abb", "KengaCAD_Cell.mod", "ABB",
                "ABB: USB → Load Module → выберите .mod → SoftStart / Play на пульте."),
            "fanuc" => new PackInfo("fanuc", "KengaCAD_Cell.ls", "FANUC",
                "Fanuc: USB (UD1) → SELECT → копировать .LS в MD: → выбрать программу → CYCLE START."),
            "yaskawa" => new PackInfo("yaskawa", "KengaCAD_Cell.jbi", "YASKAWA",
                "Yaskawa YRC1000: USB → Ex. Memory → Load → файл .JBI → вызовите JOB на пульте (T1 сначала)."),
            "ur" => new PackInfo("ur", "KengaCAD_Cell.script", "UR",
                "UR: скопируйте .script на USB → на планшете File Manager → Program → Load."),
            "kuka" => new PackInfo("kuka", "KengaCAD_Cell.src", "KUKA",
                "KUKA: USB → Configuration → USB → скопируйте .src в R1/Program → Select → Start."),
            _ => new PackInfo("yaskawa", "KengaCAD_Cell.jbi", "YASKAWA",
                "Yaskawa YRC1000: USB → Ex. Memory → Load → файл .JBI → вызовите JOB на пульте (T1 сначала).")
        };
    }

    public static IReadOnlyList<(string Root, string Label)> ListCandidateRoots()
    {
        var list = new List<(string, string)>();
        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                if (!d.IsReady) continue;
                if (d.DriveType is not (DriveType.Removable or DriveType.Fixed)) continue;
                // Скрываем системный C: как «флешку», но оставляем в списке с пометкой
                var vol = string.IsNullOrWhiteSpace(d.VolumeLabel) ? d.DriveType.ToString() : d.VolumeLabel;
                var tag = d.DriveType == DriveType.Removable ? "USB" : "диск";
                var free = d.AvailableFreeSpace / (1024.0 * 1024.0);
                list.Add((d.RootDirectory.FullName, $"{d.Name.TrimEnd('\\')} ({tag}, {vol}, свободно {free:0} МБ)"));
            }
        }
        catch
        {
            // ignore — UI покажет «выберите папку»
        }

        return list
            .OrderByDescending(x => x.Item2.Contains("USB", StringComparison.Ordinal))
            .ThenBy(x => x.Item1, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static string BuildReadme(string brandDisplay, PackInfo pack, string programFileName)
    {
        var sb = new StringBuilder();
        sb.AppendLine("KengaCAD — программа для контроллера");
        sb.AppendLine("====================================");
        sb.AppendLine($"Бренд: {brandDisplay}");
        sb.AppendLine($"Файл:  {programFileName}");
        sb.AppendLine();
        sb.AppendLine(pack.PendantHintRu);
        sb.AppendLine();
        sb.AppendLine("Чеклист:");
        sb.AppendLine("1. Безопасно извлеките флешку из ноутбука.");
        sb.AppendLine("2. Вставьте в USB-порт шкафа / пульта (YRC1000).");
        sb.AppendLine("3. Ex. Memory → Load → выберите .JBI (или штатное меню бренда выше).");
        sb.AppendLine("4. Проверьте Tool 0 / Base и номера DO на ячейке.");
        sb.AppendLine("5. Первый пуск — в T1 / медленной скорости.");
        sb.AppendLine();
        sb.AppendLine($"Создано: {DateTime.Now:yyyy-MM-dd HH:mm}");
        return sb.ToString();
    }

    /// <summary>
    /// Пишет программу и README.txt в выбранный корень (флешка или папка).
    /// </summary>
    public static (bool Ok, string Message, string ProgramPath) WritePack(
        string rootOrFolder,
        string brand,
        string brandDisplay,
        Func<string, bool> writeProgramToPath)
    {
        if (string.IsNullOrWhiteSpace(rootOrFolder))
            return (false, "Не выбран диск/папка.", "");

        var pack = ForBrand(brand);
        try
        {
            var destDir = Path.Combine(rootOrFolder.TrimEnd('\\', '/'), pack.SuggestedSubfolder);
            Directory.CreateDirectory(destDir);
            var programPath = Path.Combine(destDir, pack.FileName);
            if (!writeProgramToPath(programPath))
                return (false, "Не удалось записать программу.", "");

            var readmePath = Path.Combine(destDir, "README_KengaCAD.txt");
            File.WriteAllText(readmePath, BuildReadme(brandDisplay, pack, pack.FileName), Encoding.UTF8);
            return (true,
                $"На флешку: {programPath}\n{pack.PendantHintRu}",
                programPath);
        }
        catch (Exception ex)
        {
            return (false, "Ошибка записи: " + ex.Message, "");
        }
    }
}
