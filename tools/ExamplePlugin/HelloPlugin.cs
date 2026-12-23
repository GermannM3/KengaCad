using KengaCAD.Core;

namespace ExamplePlugin;

/// <summary>
/// Пример плагина KengaCAD (SDK 5.0.0).
/// Сборка кладётся в каталог плагинов; KengaScript подхватывает её
/// через --plugins и добавляет команду HELLO в реестр ядра.
/// </summary>
public sealed class HelloPlugin : IPlugin
{
    public string Name => "Example";
    public string Version => "1.0.0";
    public int ApiVersion => KengaCadSdk.PluginApiVersion;

    public void Initialize(PluginContext context)
    {
        context.Commands.Register("HELLO", ctx => new HelloCommand(ctx));
    }
}

/// <summary>Команда плагина: по Enter выводит приветствие в статусную строку.</summary>
public sealed class HelloCommand : InteractiveCommand
{
    public HelloCommand(CommandContext ctx) : base(ctx, "HELLO") { }

    public override string Prompt => "HELLO: Enter — приветствие плагина";

    public override bool OnEnter()
    {
        LastMessage = "Привет от плагина Example 1.0.0";
        IsFinished = true;
        return true;
    }
}