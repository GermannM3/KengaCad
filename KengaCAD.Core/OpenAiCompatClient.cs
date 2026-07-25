using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace KengaCAD;

/// <summary>OpenAI-compatible Chat Completions → OpenSCAD (CADAM-inspired, без их кода).</summary>
public static class OpenAiCompatClient
{
    public const string SystemPrompt =
        "You are an OpenSCAD expert for industrial fixtures and robot workcell parts. " +
        "Reply with ONLY valid OpenSCAD code (no markdown fences, no commentary). " +
        "Use millimeters. Prefer parametric variables at the top. " +
        "Keep geometry manufacturable and simple enough for OpenSCAD CGAL.";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(120) };

    public static async Task<(bool Ok, string Text, string Error)> GenerateOpenScadAsync(
        AiCadSettings settings,
        string userPrompt,
        CancellationToken ct = default)
    {
        if (settings == null || !settings.HasCredentials)
            return (false, "", "Укажите Base URL, API Key и Model в «AI CAD → Настройки».");

        if (string.IsNullOrWhiteSpace(userPrompt))
            return (false, "", "Пустой запрос.");

        var baseUrl = settings.BaseUrl.TrimEnd('/');
        if (!baseUrl.EndsWith("/v1", StringComparison.OrdinalIgnoreCase) &&
            !baseUrl.Contains("/chat/completions", StringComparison.OrdinalIgnoreCase))
        {
            // allow both https://host/v1 and https://host/v1/chat/completions roots
        }

        var url = baseUrl.Contains("/chat/completions", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : baseUrl + "/chat/completions";

        var body = new
        {
            model = settings.Model,
            temperature = 0.2,
            messages = new object[]
            {
                new { role = "system", content = SystemPrompt },
                new { role = "user", content = userPrompt.Trim() }
            }
        };

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey.Trim());
            req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

            using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
            var raw = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return (false, "", $"HTTP {(int)resp.StatusCode}: {Trim(raw, 400)}");

            using var doc = JsonDocument.Parse(raw);
            var content = doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString() ?? "";

            content = StripFences(content);
            if (string.IsNullOrWhiteSpace(content))
                return (false, "", "Модель вернула пустой ответ.");

            return (true, content.Trim(), "");
        }
        catch (TaskCanceledException)
        {
            return (false, "", "Таймаут запроса к API.");
        }
        catch (Exception ex)
        {
            return (false, "", ex.Message);
        }
    }

    public static async Task<(bool Ok, string Message)> TestConnectionAsync(
        AiCadSettings settings,
        CancellationToken ct = default)
    {
        var (ok, text, err) = await GenerateOpenScadAsync(
            settings,
            "Create a 20mm cube: cube([20,20,20], center=true);",
            ct).ConfigureAwait(false);
        if (!ok) return (false, err);
        if (!text.Contains("cube", StringComparison.OrdinalIgnoreCase) &&
            !text.Contains("square", StringComparison.OrdinalIgnoreCase))
            return (true, "Ответ получен (не похож на cube — проверьте модель).");
        return (true, "Связь OK · модель ответила OpenSCAD.");
    }

    private static string StripFences(string s)
    {
        s = s.Trim();
        if (s.StartsWith("```", StringComparison.Ordinal))
        {
            var nl = s.IndexOf('\n');
            if (nl > 0) s = s[(nl + 1)..];
            var end = s.LastIndexOf("```", StringComparison.Ordinal);
            if (end >= 0) s = s[..end];
        }
        return s.Trim();
    }

    private static string Trim(string s, int max) =>
        s.Length <= max ? s : s[..max] + "…";
}
