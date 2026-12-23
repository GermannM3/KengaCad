using System;
using System.Collections.Generic;
using System.Text;

namespace KengaCAD.Core;

/// <summary>
/// Программная сессия ядра: документ + история + processor.
/// Основа скриптового и Python API: команды выполняются тем же
/// CommandProcessor, что и командная строка UI.
/// </summary>
public sealed class ScriptSession
{
    public CadDocument Document { get; }
    public UndoRedoManager History { get; }
    public CommandProcessor Processor { get; }
    public CommandContext Context { get; }

    public ScriptSession() : this(new CadDocument(), null) { }

    public ScriptSession(CadDocument document) : this(document, null) { }

    public ScriptSession(CadDocument document, CommandRegistry? registry)
    {
        Document = document ?? throw new ArgumentNullException(nameof(document));
        History = new UndoRedoManager();
        Processor = new CommandProcessor(registry);
        Context = new CommandContext(Document, History);
    }

    /// <summary>Выполнить одну строку команды.</summary>
    public CommandResult Execute(string? command) => Processor.Process(command, Context);

    /// <summary>Выполнить список строк; ошибки не прерывают выполнение.</summary>
    public List<CommandResult> ExecuteAll(IEnumerable<string> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        var results = new List<CommandResult>();
        foreach (var command in commands)
            results.Add(Execute(command));
        return results;
    }

    /// <summary>Экспорт документа в JSON (тот же формат, что сохраняет UI).</summary>
    public string ExportJson() => DocumentSerializer.Serialize(Document);

    /// <summary>Импорт документа из JSON (создаёт новую сессию).</summary>
    public static ScriptSession ImportJson(string json, CommandRegistry? registry = null)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new ArgumentException("Пустой JSON документа", nameof(json));
        return new ScriptSession(DocumentSerializer.Deserialize(json), registry);
    }
}

/// <summary>
/// Генератор Python-модуля для работы с KengaCAD.
/// Модуль вызывает консольный раннер KengaScript через subprocess и
/// передаёт JSON-скрипты (протокол: {"commands":[...]}, ответ: {"ok":...}).
/// </summary>
public static class PythonApiGenerator
{
    /// <summary>Имя модуля, который генерируется.</summary>
    public const string ModuleName = "kengacad.py";

    /// <summary>Имя консольного раннера, который вызывает модуль.</summary>
    public const string RunnerName = "KengaScript";

    /// <summary>Сгенерировать текст модуля kengacad.py.</summary>
    public static string GenerateModule(string runnerPath = RunnerName)
    {
        var sb = new StringBuilder();
        sb.AppendLine("\"\"\"kengacad — Python API KengaCAD.");
        sb.AppendLine();
        sb.AppendLine("Работает через консольный раннер KengaScript (JSON-протокол):");
        sb.AppendLine("  pip не нужен, только Python 3.8+.");
        sb.AppendLine();
        sb.AppendLine("Пример:");
        sb.AppendLine("    from kengacad import KengaCAD");
        sb.AppendLine("    cad = KengaCAD(r'C:\\KengaCAD\\KengaScript.exe')");
        sb.AppendLine("    cad.line(0, 0, 100, 0)");
        sb.AppendLine("    cad.circle(50, 50, 25)");
        sb.AppendLine("    doc = cad.export_json()");
        sb.AppendLine();
        sb.AppendLine("Требования к раннеру:");
        sb.AppendLine("    KengaScript.exe --script -   читает JSON из stdin, пишет JSON в stdout");
        sb.AppendLine("    вход:  {\"commands\": [\"LINE 0,0 100,0\", ...]}");
        sb.AppendLine("    выход: {\"ok\": true, \"results\": [{\"command\":..., \"outcome\":..., \"message\":..., \"added\":...}],");
        sb.AppendLine("            \"entities\": N, \"json\": \"<документ JSON>\"}");
        sb.AppendLine("\"\"\"");
        sb.AppendLine("import json");
        sb.AppendLine("import subprocess");
        sb.AppendLine();
        sb.AppendLine();
        sb.AppendLine("class KengaCAD:");
        sb.AppendLine("    \"\"\"Документ KengaCAD: каждый вызов запускает KengaScript,");
        sb.AppendLine("    документ переносится между вызовами через JSON (self._document).\"\"\"");
        sb.AppendLine();
        sb.AppendLine("    def __init__(self, runner=r'" + runnerPath + "'):");
        sb.AppendLine("        self.runner = runner");
        sb.AppendLine("        self._document = None");
        sb.AppendLine();
        sb.AppendLine("    def run_script(self, commands, select_all=False):");
        sb.AppendLine("        payload = {'commands': list(commands)}");
        sb.AppendLine("        if self._document is not None:");
        sb.AppendLine("            payload['document'] = self._document");
        sb.AppendLine("        if select_all:");
        sb.AppendLine("            payload['selectAll'] = True");
        sb.AppendLine("        proc = subprocess.run([self.runner, '--script', '-'], input=json.dumps(payload),");
        sb.AppendLine("                              capture_output=True, text=True)");
        sb.AppendLine("        if proc.returncode != 0:");
        sb.AppendLine("            raise RuntimeError(f'KengaScript завершился с ошибкой: {proc.stderr.strip()}')");
        sb.AppendLine("        result = json.loads(proc.stdout)");
        sb.AppendLine("        if not result.get('ok'):");
        sb.AppendLine("            raise RuntimeError(result.get('error', 'Неизвестная ошибка KengaScript'))");
        sb.AppendLine("        self._document = result.get('json')");
        sb.AppendLine("        return result");
        sb.AppendLine();
        sb.AppendLine("    def execute(self, command):");
        sb.AppendLine("        return self.run_script([command])");
        sb.AppendLine();
        sb.AppendLine("    # ---- геометрические команды ----");
        sb.AppendLine("    def line(self, x1, y1, x2, y2):");
        sb.AppendLine("        return self.execute(f'LINE {x1},{y1} {x2},{y2}')");
        sb.AppendLine();
        sb.AppendLine("    def circle(self, cx, cy, radius):");
        sb.AppendLine("        # CIRCLE в ядре: центр + точка на окружности");
        sb.AppendLine("        return self.execute(f'CIRCLE {cx},{cy} {cx + radius},{cy}')");
        sb.AppendLine();
        sb.AppendLine("    def rect(self, x, y, width, height):");
        sb.AppendLine("        return self.execute(f'RECTANGLE {x},{y} {x + width},{y + height}')");
        sb.AppendLine();
        sb.AppendLine("    def polyline(self, *points):");
        sb.AppendLine("        pts = ' '.join(f'{p[0]},{p[1]}' for p in points)");
        sb.AppendLine("        return self.execute(f'POLYLINE {pts}')");
        sb.AppendLine();
        sb.AppendLine("    def arc(self, x1, y1, x2, y2, x3, y3):");
        sb.AppendLine("        # ARC в ядре: три точки на дуге");
        sb.AppendLine("        return self.execute(f'ARC {x1},{y1} {x2},{y2} {x3},{y3}')");
        sb.AppendLine();
        sb.AppendLine("    # ---- редактирование (по всем объектам документа) ----");
        sb.AppendLine("    def move_all(self, dx, dy):");
        sb.AppendLine("        return self.run_script([f'MOVE 0,0 {dx},{dy}'], select_all=True)");
        sb.AppendLine();
        sb.AppendLine("    def copy_all(self, dx, dy):");
        sb.AppendLine("        return self.run_script([f'COPY 0,0 {dx},{dy}'], select_all=True)");
        sb.AppendLine();
        sb.AppendLine("    # ---- документ ----");
        sb.AppendLine("    def export_json(self):");
        sb.AppendLine("        if self._document is None:");
        sb.AppendLine("            self.run_script([])");
        sb.AppendLine("        return self._document");
        sb.AppendLine();
        sb.AppendLine("    def entity_count(self):");
        sb.AppendLine("        return self.run_script([])['entities']");
        sb.AppendLine();
        sb.AppendLine();
        sb.AppendLine("if __name__ == '__main__':");
        sb.AppendLine("    cad = KengaCAD()");
        sb.AppendLine("    cad.line(0, 0, 100, 0)");
        sb.AppendLine("    cad.line(100, 0, 100, 100)");
        sb.AppendLine("    cad.circle(50, 50, 25)");
        sb.AppendLine("    print(cad.export_json())");
        return sb.ToString();
    }
}