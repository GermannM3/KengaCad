using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD.Core;

/// <summary>Что реестр умеет вернуть по имени команды.</summary>
public enum CommandKind
{
    /// <summary>Неизвестное имя.</summary>
    Unknown,

    /// <summary>Интерактивная команда: ждёт точек/Enter.</summary>
    Interactive,

    /// <summary>Одноразовая команда: сработала и закончила.</summary>
    Immediate
}

/// <summary>Результат разбора строки команд.</summary>
public class CommandRequest
{
    public CommandKind Kind { get; init; }

    /// <summary>Имя команды в верхнем регистре (LINE, MOVE, ...).</summary>
    public string Name { get; init; } = "";

    /// <summary>Аргументы после имени (то, что после первого пробела).</summary>
    public string Arguments { get; init; } = "";

    /// <summary>Созданная интерактивная команда (Kind == Interactive).</summary>
    public InteractiveCommand? Command { get; init; }

    /// <summary>Текст ошибки для неизвестной команды.</summary>
    public string? Error { get; init; }
}

/// <summary>
/// Реестр команд: имя и алиасы → фабрика. Одно и то же имя работает из ленты,
/// из командной строки и из теста — разбор в одном месте, а не в switch окна.
/// </summary>
public class CommandRegistry
{
    private readonly Dictionary<string, Func<CommandContext, InteractiveCommand>> _factories =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Одноразовые команды: работают по имени и не требуют точек.</summary>
    private readonly HashSet<string> _immediate = new(StringComparer.OrdinalIgnoreCase);

    public CommandRegistry()
    {
        Register("LINE", ctx => new LineCommand(ctx), "L");
        Register("CIRCLE", ctx => new CircleCommand(ctx), "C");
        Register("RECTANGLE", ctx => new RectangleCommand(ctx), "REC");
        Register("HATCH", ctx => new HatchCommand(ctx), "H");
        Register("POLYLINE", ctx => new PolylineCommand(ctx), "PL");
        Register("ARC", ctx => new ArcCommand(ctx), "A");
        Register("ELLIPSE", ctx => new EllipseCommand(ctx), "EL");
        Register("SPLINE", ctx => new SplineCommand(ctx), "SPL");
        Register("TEXT", ctx => new TextCommand(ctx), "T");
        Register("MTEXT", ctx => new MTextCommand(ctx), "MT");
        Register("MOVE", ctx => new MoveCommand(ctx), "M");
        Register("COPY", ctx => new CopyCommand(ctx), "CO");
        Register("ROTATE", ctx => new RotateCommand(ctx), "RO");
        Register("SCALE", ctx => new ScaleCommand(ctx), "SC");
        Register("MIRROR", ctx => new MirrorCommand(ctx), "MI");
        Register("TRIM", ctx => new TrimCommand(ctx), "TR");
        Register("EXTEND", ctx => new ExtendCommand(ctx), "EX");
        Register("FILLET", ctx => new FilletCommand(ctx), "F");
        Register("OFFSET", ctx => new OffsetCommand(ctx), "O");
        Register("CHAMFER", ctx => new ChamferCommand(ctx), "CHA");
        Register("STRETCH", ctx => new StretchCommand(ctx), "S");
        Register("ARRAY", ctx => new ArrayCommand(ctx), "AR");
        Register("POLARARRAY", ctx => new PolarArrayCommand(ctx), "PA", "ARRAYPOLAR");
        Register("PATHARRAY", ctx => new PathArrayCommand(ctx), "PATH");
        Register("PEDIT", ctx => new PeditCommand(ctx), "PE");
        Register("DIMLINEAR", ctx => new DimLinearCommand(ctx), "DIM", "DIMALIGNED", "DAL");
        Register("DIMRADIUS", ctx => new DimRadiusCommand(ctx), "DR");
        Register("DIMDIAMETER", ctx => new DimDiameterCommand(ctx), "DDI");
        Register("DIMANGULAR", ctx => new DimAngularCommand(ctx), "DAN");
    }

    /// <summary>Добавить интерактивную команду с алиасами.</summary>
    public CommandRegistry Register(string name, Func<CommandContext, InteractiveCommand> factory, params string[] aliases)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factories[name.ToUpperInvariant()] = factory;
        foreach (var alias in aliases)
            _factories[alias.ToUpperInvariant()] = factory;
        return this;
    }

    /// <summary>Пометить имя как одноразовую команду (UNDO, ZOOM E, ...).</summary>
    public CommandRegistry MarkImmediate(string name, params string[] aliases)
    {
        _immediate.Add(name.ToUpperInvariant());
        foreach (var alias in aliases) _immediate.Add(alias.ToUpperInvariant());
        return this;
    }

    public bool IsKnown(string name) => _factories.ContainsKey(name) || _immediate.Contains(name);

    public IEnumerable<string> Names => _factories.Keys.OrderBy(k => k);

    /// <summary>
    /// Разобрать строку: `LINE 0,0 100,0` → имя LINE, аргументы `0,0 100,0`,
    /// а для интерактивной команды — готовый объект с привязкой к контексту.
    /// </summary>
    public CommandRequest Parse(string? text, CommandContext context)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new CommandRequest { Kind = CommandKind.Unknown, Error = "Пустая команда" };

        string trimmed = text.Trim();
        int space = trimmed.IndexOfAny(new[] { ' ', '\t', ',' });
        string name = (space < 0 ? trimmed : trimmed[..space]).ToUpperInvariant();
        string args = space < 0 ? "" : trimmed[(space + 1)..].Trim();

        if (_factories.TryGetValue(name, out var factory))
            return new CommandRequest
            {
                Kind = CommandKind.Interactive,
                Name = name,
                Arguments = args,
                Command = factory(context ?? throw new ArgumentNullException(nameof(context)))
            };

        if (_immediate.Contains(name))
            return new CommandRequest { Kind = CommandKind.Immediate, Name = name, Arguments = args };

        return new CommandRequest
        {
            Kind = CommandKind.Unknown,
            Name = name,
            Arguments = args,
            Error = $"Неизвестная команда: {name}"
        };
    }
}