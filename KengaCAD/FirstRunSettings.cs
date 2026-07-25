using System;
using System.IO;
using System.Text.Json;

namespace KengaCAD;

/// <summary>First-run wizard state (%LocalAppData%\KengaCAD\first_run.json).</summary>
public static class FirstRunSettings
{
    private static string SettingsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KengaCAD", "first_run.json");

    public static bool ShouldShow()
    {
        try { return !File.Exists(SettingsPath); }
        catch { return false; }
    }

    public static FirstRunData Load()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return new FirstRunData();
            return JsonSerializer.Deserialize<FirstRunData>(File.ReadAllText(SettingsPath)) ?? new FirstRunData();
        }
        catch { return new FirstRunData(); }
    }

    public static void Save(FirstRunData data)
    {
        var dir = Path.GetDirectoryName(SettingsPath)!;
        Directory.CreateDirectory(dir);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static void MarkCompleted(FirstRunData data)
    {
        data.Completed = true;
        data.CompletedUtc = DateTime.UtcNow;
        Save(data);
    }
}

public sealed class FirstRunData
{
    public bool Completed { get; set; }
    public DateTime? CompletedUtc { get; set; }
    public string? RobotName { get; set; }
    public string? ShopBrand { get; set; }
    public string? RobotHost { get; set; }
}
