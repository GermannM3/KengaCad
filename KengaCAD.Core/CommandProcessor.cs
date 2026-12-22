using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD.Core;

/// <summary>Чем закончился разбор строки.</summary>
public enum CommandOutcome
{
    /// <summary>Команда выполнена и создала хотя бы один объект.</summary>
    Done,

    /// <summary>Команда разобрана, но ждёт продолжения (не хватило точек).</summary>
    NeedsMorePoints,

    /// <summary>Команда выполнена, но объектов не создала (ничего не выделено, нулевой радиус).</summary>
    NoEffect,

    /// <summary>Строка не разобрана.</summary>
    Unknown
}

/// <summary>Результат одной строки команды.</summary>
public class CommandResult
{
    public CommandOutcome Outcome { get; init; }

    public string Message { get; init; } = "";

    /// <summary>Сколько сущностей добавилось в документ.</summary>
    public int Added { get; init; }

    public CommandResult(CommandOutcome outcome, string message, int added = 0)
    {
        Outcome = outcome;
        Message = message;
        Added = added;
    }
}

/// <summary>
/// Разбор строки команды целиком: `LINE 0,0 100,0` создаёт линию, `MOVE 0,0 10,0`
/// перемещает выделенное. Точки из строки подаются той же интерактивной команде,
/// что и клики мышью — расхождения между «командной строкой» и «рисованием» нет.
/// </summary>
public class CommandProcessor
{
    private readonly CommandRegistry _registry;

    public CommandProcessor(CommandRegistry? registry = null) =>
        _registry = registry ?? DefaultRegistry();

    public CommandRegistry Registry => _registry;

    /// <summary>Реестр по умолчанию: чертёжные и редактирующие команды.</summary>
    public static CommandRegistry DefaultRegistry() => new CommandRegistry()
        .MarkImmediate("UNDO", "U")
        .MarkImmediate("REDO", "R")
        .MarkImmediate("ZOOM", "Z")
        .MarkImmediate("DELETE", "DEL");

    public CommandResult Process(string? text, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var request = _registry.Parse(text, context);

        switch (request.Kind)
        {
            case CommandKind.Unknown:
                return new CommandResult(CommandOutcome.Unknown, request.Error ?? "Неизвестная команда");

            case CommandKind.Immediate:
                return new CommandResult(CommandOutcome.Done,
                    $"{request.Name}: выполнено (обработчик в UI)");

            case CommandKind.Interactive:
            {
                var command = request.Command!;
                int before = context.Document.Entities.Count;

                if (command.AcceptsNumbers)
                {
                    var numbers = CommandPoints.ParseNumbers(request.Arguments);
                    if (numbers == null)
                        return new CommandResult(CommandOutcome.NoEffect,
                            $"{request.Name}: не удалось разобрать числа «{request.Arguments}»");

                    foreach (var number in numbers)
                    {
                        if (command.IsFinished) break;
                        if (!command.OnNumber(number))
                            return new CommandResult(CommandOutcome.NoEffect,
                                command.LastMessage ?? $"{request.Name}: число не принято");
                    }
                    if (!command.IsFinished)
                        return new CommandResult(CommandOutcome.NeedsMorePoints,
                            command.LastMessage ?? command.Prompt);
                }
                else
                {
                    var points = CommandPoints.Parse(request.Arguments);
                    if (points == null)
                        return new CommandResult(CommandOutcome.NoEffect,
                            $"{request.Name}: не удалось разобрать точки «{request.Arguments}»");

                    foreach (var point in points)
                    {
                        if (command.IsFinished) break;
                        if (!command.OnPoint(point))
                            return new CommandResult(CommandOutcome.NoEffect,
                                $"{request.Name}: точка не принята");
                    }

                    // Enter: для полилинии это «закончить», для остальных — добить минимум.
                    if (!command.IsFinished)
                    {
                        command.OnEnter();
                        if (!command.IsFinished && points.Count == 0)
                            return new CommandResult(CommandOutcome.NeedsMorePoints, command.Prompt);
                    }
                }

                int added = context.Document.Entities.Count - before;
                if (added == 0)
                    return new CommandResult(CommandOutcome.NoEffect,
                        command.LastMessage ?? $"{request.Name}: объект не создан");
                return new CommandResult(CommandOutcome.Done,
                    $"{request.Name}: добавлено объектов {added}", added);
            }

            default:
                return new CommandResult(CommandOutcome.Unknown, "Неизвестный тип команды");
        }
    }
}