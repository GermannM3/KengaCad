using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace KengaCAD;

/// <summary>Инструкция из секции //INST программы INFORM.</summary>
public sealed class InformInstruction
{
    /// <summary>Тип: MOVJ, MOVL, DOUT, TIMER, NOP, OTHER.</summary>
    public string Kind { get; init; } = "OTHER";

    /// <summary>Исходная строка (без пробелов по краям).</summary>
    public string Raw { get; init; } = "";

    /// <summary>Номер точки Cxxxxx (0-based), для MOVJ/MOVL.</summary>
    public int? PointIndex { get; init; }

    /// <summary>V= — скорость в мм/с (или % для MOVJ в V=).</summary>
    public double? Speed { get; init; }

    /// <summary>VJ= — скорость подхода в %.</summary>
    public double? SpeedJ { get; init; }

    /// <summary>Зона: "FINE" или "CNTn".</summary>
    public string? Zone { get; init; }

    public override string ToString() => Raw;
}

/// <summary>Разобранная программа Yaskawa INFORM (.jbi).</summary>
public sealed class InformJob
{
    /// <summary>Имя задачи из //NAME.</summary>
    public string Name { get; init; } = "";

    /// <summary>Точки из секции //POS (Cxxxxx=...), в порядке появления.</summary>
    public IReadOnlyList<ProgramWaypoint> Waypoints { get; init; } = Array.Empty<ProgramWaypoint>();

    /// <summary>Инструкции из секции //INST.</summary>
    public IReadOnlyList<InformInstruction> Instructions { get; init; } = Array.Empty<InformInstruction>();
}

/// <summary>
/// Импорт программ Yaskawa INFORM (.jbi) — обратный ход OLP:
/// программу с пульта/контроллера можно загрузить, посмотреть траекторию
/// и точки. Парсер намеренно терпимый: неизвестные инструкции не роняют разбор,
/// а попадают в Kind="OTHER" с исходной строкой.
/// </summary>
public static class InformImporter
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static readonly Regex PointRegex = new(
        @"^C(?<n>\d+)\s*=\s*(?<vals>.+)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex MotionRegex = new(
        @"^(?<kind>MOVJ|MOVL|MOVC|MOVS)\s+(?<point>C\d+)(?<rest>.*)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex SpeedRegex = new(@"V=(?<v>\d+(?:\.\d+)?)", RegexOptions.Compiled);
    private static readonly Regex SpeedJRegex = new(@"VJ=(?<v>\d+(?:\.\d+)?)", RegexOptions.Compiled);
    private static readonly Regex ZoneRegex = new(@"(?<zone>FINE|CNT\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Разобрать .jbi из файла. Возвращает false, если файл не читается или
    /// в нём нет ни одной точки.
    /// </summary>
    public static bool TryParse(string filePath, out InformJob? job)
    {
        job = null;
        if (!File.Exists(filePath)) return false;

        string text;
        try
        {
            text = File.ReadAllText(filePath, Encoding.UTF8);
        }
        catch
        {
            return false;
        }

        return TryParseText(text, out job);
    }

    /// <summary>Разобрать .jbi из текста (для тестов и строк из буфера).</summary>
    public static bool TryParseText(string text, out InformJob? job)
    {
        job = null;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var waypoints = new List<ProgramWaypoint>();
        var instructions = new List<InformInstruction>();
        string name = "";
        bool inPos = false;
        bool inInst = false;

        foreach (var rawLine in text.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0) continue;

            // Заголовки секций
            if (line.StartsWith("//POS", StringComparison.OrdinalIgnoreCase))
            {
                inPos = true;
                inInst = false;
                continue;
            }
            if (line.StartsWith("//INST", StringComparison.OrdinalIgnoreCase))
            {
                inPos = false;
                inInst = true;
                continue;
            }
            if (line.StartsWith("//NAME", StringComparison.OrdinalIgnoreCase))
            {
                name = line.Substring(6).Trim();
                continue;
            }

            // Точки секции //POS
            if (inPos)
            {
                var pm = PointRegex.Match(line);
                if (pm.Success)
                {
                    var vals = pm.Groups["vals"].Value.Split(',')
                        .Select(v => double.TryParse(v.Trim(), NumberStyles.Float, Inv, out var d) ? d : 0.0)
                        .ToArray();
                    waypoints.Add(new ProgramWaypoint
                    {
                        Index = waypoints.Count + 1,
                        X = vals.Length > 0 ? vals[0] : 0,
                        Y = vals.Length > 1 ? vals[1] : 0,
                        Z = vals.Length > 2 ? vals[2] : 0,
                        Rx = vals.Length > 3 ? vals[3] : 0,
                        Ry = vals.Length > 4 ? vals[4] : 0,
                        Rz = vals.Length > 5 ? vals[5] : 0
                    });
                }
                continue;
            }

            // Инструкции секции //INST
            if (inInst)
                ParseInstruction(line, instructions);
        }

        if (waypoints.Count == 0) return false;

        job = new InformJob
        {
            Name = name,
            Waypoints = waypoints,
            Instructions = instructions
        };
        return true;
    }

    private static void ParseInstruction(string line, List<InformInstruction> instructions)
    {
        string upper = line.ToUpperInvariant();

        if (upper == "NOP")
        {
            instructions.Add(new InformInstruction { Kind = "NOP", Raw = line });
            return;
        }

        if (upper.StartsWith("DOUT"))
        {
            var m = Regex.Match(line, @"OT#\((?<ch>\d+)\)\s*(?<state>ON|OFF)");
            instructions.Add(new InformInstruction
            {
                Kind = "DOUT",
                Raw = line,
                PointIndex = m.Success ? int.Parse(m.Groups["ch"].Value, Inv) : null,
                Speed = null
            });
            return;
        }

        if (upper.StartsWith("TIMER"))
        {
            var m = Regex.Match(line, @"T=(?<t>\d+(?:\.\d+)?)");
            instructions.Add(new InformInstruction
            {
                Kind = "TIMER",
                Raw = line,
                Speed = m.Success ? double.Parse(m.Groups["t"].Value, Inv) : null
            });
            return;
        }

        var mm = MotionRegex.Match(line);
        if (mm.Success)
        {
            string kind = mm.Groups["kind"].Value.ToUpperInvariant();
            var pointNum = int.Parse(mm.Groups["point"].Value.Substring(1), Inv);
            string rest = mm.Groups["rest"].Value;

            var zoneMatch = ZoneRegex.Match(rest);
            var speedMatch = SpeedRegex.Match(rest);
            var speedJMatch = SpeedJRegex.Match(rest);

            instructions.Add(new InformInstruction
            {
                Kind = kind,
                Raw = line,
                PointIndex = pointNum,
                Speed = speedMatch.Success ? double.Parse(speedMatch.Groups["v"].Value, Inv) : null,
                SpeedJ = speedJMatch.Success ? double.Parse(speedJMatch.Groups["v"].Value, Inv) : null,
                Zone = zoneMatch.Success ? zoneMatch.Groups["zone"].Value.ToUpperInvariant() : null
            });
            return;
        }

        instructions.Add(new InformInstruction { Kind = "OTHER", Raw = line });
    }
}
