using System.Text.Json;
using System.Text.Json.Serialization;
using KengaCAD.Core;

// KengaScript — консольный раннер скриптов KengaCAD (основа Python API).
// Читает JSON-скрипт из файла или stdin, выполняет команды ядра,
// печатает JSON-результат. Протокол:
//   вход:  {"commands": ["LINE 0,0 100,0", ...],
//           "document": "<JSON документа, опционально>",
//           "selectAll": false}
//   выход: {"ok": true, "results": [{"command":..., "outcome":..., "message":..., "added":...}],
//           "entities": N, "json": "<документ JSON>"}

if (args.Length < 2 || args[0] != "--script")
{
    Console.Error.WriteLine("Использование: KengaScript --script <файл.json|-> [--plugins <каталог>]");
    Console.Error.WriteLine("  - : читать JSON-скрипт из stdin");
    return 1;
}

string source = args[1];
string? pluginsDirectory = null;
for (int i = 2; i + 1 < args.Length; i++)
{
    if (args[i] == "--plugins") pluginsDirectory = args[i + 1];
}

// Плагины: их команды добавляются в реестр сессии
PluginHost? pluginHost = null;
if (!string.IsNullOrWhiteSpace(pluginsDirectory))
{
    pluginHost = new PluginHost();
    pluginHost.LoadFromDirectory(pluginsDirectory!);
}
string json;
try
{
    json = source == "-"
        ? Console.In.ReadToEnd()
        : File.ReadAllText(source);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Ошибка чтения скрипта: {ex.Message}");
    return 2;
}

ScriptInput? input;
try
{
    input = JsonSerializer.Deserialize<ScriptInput>(json, new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true
    });
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Некорректный JSON скрипта: {ex.Message}");
    return 2;
}

if (input == null || input.Commands == null)
{
    Console.Error.WriteLine("Пустой скрипт: ожидается {\"commands\": [...]}");
    return 2;
}

ScriptSession session;
try
{
    session = string.IsNullOrWhiteSpace(input.Document)
        ? new ScriptSession(new CadDocument(), pluginHost?.Commands)
        : ScriptSession.ImportJson(input.Document!, pluginHost?.Commands);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Не удалось импортировать документ: {ex.Message}");
    return 2;
}

if (input.SelectAll)
{
    foreach (var entity in session.Document.Entities)
        entity.IsSelected = true;
}

var results = new List<CommandResultDto>();
foreach (var command in input.Commands)
{
    var result = session.Execute(command);
    results.Add(new CommandResultDto
    {
        Command = command,
        Outcome = result.Outcome.ToString(),
        Message = result.Message,
        Added = result.Added
    });
}

var output = new ScriptOutput
{
    Ok = true,
    Results = results,
    Entities = session.Document.Entities.Count,
    DocumentJson = session.ExportJson()
};

Console.WriteLine(JsonSerializer.Serialize(output, new JsonSerializerOptions
{
    WriteIndented = false,
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never
}));
return 0;

sealed class ScriptInput
{
    public List<string>? Commands { get; set; }
    public string? Document { get; set; }
    public bool SelectAll { get; set; }
}

sealed class CommandResultDto
{
    public string Command { get; set; } = "";
    public string Outcome { get; set; } = "";
    public string Message { get; set; } = "";
    public int Added { get; set; }
}

sealed class ScriptOutput
{
    public bool Ok { get; set; }
    public List<CommandResultDto>? Results { get; set; }
    public int Entities { get; set; }

    [JsonPropertyName("json")]
    public string DocumentJson { get; set; } = "";
}