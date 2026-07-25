using System.Text.Json;

namespace KengaCAD;

/// <summary>Локальные настройки OpenAI-compatible API (ключ не в репозитории).</summary>
public sealed class AiCadSettings
{
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "gpt-4o-mini";
    public bool Enabled { get; set; } = true;
    /// <summary>Путь к openscad.exe (пусто = поиск в PATH).</summary>
    public string OpenScadPath { get; set; } = "";

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "KengaCAD", "ai_settings.json");

    public static AiCadSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (!File.Exists(path)) return new AiCadSettings();
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<AiCadSettings>(json) ?? new AiCadSettings();
        }
        catch
        {
            return new AiCadSettings();
        }
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
    }

    public bool HasCredentials =>
        !string.IsNullOrWhiteSpace(BaseUrl) &&
        !string.IsNullOrWhiteSpace(Model) &&
        !string.IsNullOrWhiteSpace(ApiKey);
}
