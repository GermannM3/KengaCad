using System;
using System.IO;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>Тестовый плагин: регистрирует команду PLUGTEST.</summary>
public sealed class TestPlugin : IPlugin
{
    public string Name => "TestPlugin";
    public string Version => "1.0.0";
    public int ApiVersion => KengaCadSdk.PluginApiVersion;
    public bool Initialized { get; private set; }

    public void Initialize(PluginContext context)
    {
        context.Commands.Register("PLUGTEST", _ => new NoopCommand(_), "PT");
        Initialized = true;
    }
}

/// <summary>Плагин с несовместимой версией API.</summary>
public sealed class BadVersionPlugin : IPlugin
{
    public string Name => "BadVersionPlugin";
    public string Version => "1.0.0";
    public int ApiVersion => 99;
    public void Initialize(PluginContext context) { }
}

/// <summary>Плагин, падающий при инициализации.</summary>
public sealed class ThrowingPlugin : IPlugin
{
    public string Name => "ThrowingPlugin";
    public string Version => "1.0.0";
    public int ApiVersion => KengaCadSdk.PluginApiVersion;
    public void Initialize(PluginContext context) => throw new InvalidOperationException("Плагин сломался");
}

/// <summary>Заглушка-команда для тестов плагина.</summary>
public sealed class NoopCommand : InteractiveCommand
{
    public NoopCommand(CommandContext context) : base(context, "PLUGTEST") { }
}

/// <summary>
/// Хост плагинов: регистрация, несовместимая версия, падение при инициализации,
/// загрузка из каталога/сборки.
/// </summary>
public class PluginHostTests
{
    [Fact]
    public void Register_PluginRegistersCommand()
    {
        var registry = new CommandRegistry();
        var host = new PluginHost(registry);
        var plugin = new TestPlugin();

        var info = host.Register(plugin);

        Assert.True(info.Loaded);
        Assert.Equal("TestPlugin", info.Name);
        Assert.True(plugin.Initialized);
        Assert.True(registry.IsKnown("PLUGTEST"));
        Assert.True(registry.IsKnown("PT"));
    }

    [Fact]
    public void Register_IncompatibleApiVersionIsRejected()
    {
        var host = new PluginHost();
        var info = host.Register(new BadVersionPlugin());

        Assert.False(info.Loaded);
        Assert.Contains("API", info.Error ?? "");
    }

    [Fact]
    public void Register_InitializeThrowsIsRecorded()
    {
        var host = new PluginHost();
        var info = host.Register(new ThrowingPlugin());

        Assert.False(info.Loaded);
        Assert.Contains("Плагин сломался", info.Error ?? "");
    }

    [Fact]
    public void LoadFromDirectory_MissingDirectoryIsEmpty()
    {
        var host = new PluginHost();
        var plugins = host.LoadFromDirectory(Path.Combine(Path.GetTempPath(), "kengacad-no-such-dir"));
        Assert.Empty(plugins);
    }

    [Fact]
    public void LoadFromDirectory_EmptyDirectoryIsEmpty()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kengacad-empty-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var host = new PluginHost();
            var plugins = host.LoadFromDirectory(dir);
            Assert.Empty(plugins);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void LoadAssembly_MissingFileIsEmpty()
    {
        var host = new PluginHost();
        var plugins = host.LoadAssembly(Path.Combine(Path.GetTempPath(), "kengacad-no-such.dll"));
        Assert.Empty(plugins);
    }

    [Fact]
    public void LoadAssembly_NonDllFileIsRecorded()
    {
        var file = Path.Combine(Path.GetTempPath(), "kengacad-notdll-" + Guid.NewGuid().ToString("N") + ".dll");
        File.WriteAllText(file, "не dll");
        try
        {
            var host = new PluginHost();
            var plugins = host.LoadAssembly(file);
            Assert.Single(plugins);
            Assert.False(plugins[0].Loaded);
            Assert.NotNull(plugins[0].Error);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void LoadAssembly_FindsPluginInTestAssembly()
    {
        // Тестовая сборка содержит TestPlugin — хост должен его найти и зарегистрировать
        var path = typeof(PluginHostTests).Assembly.Location;
        var host = new PluginHost();
        var plugins = host.LoadAssembly(path);

        var testPlugin = plugins.FirstOrDefault(p => p.Name == "TestPlugin");
        Assert.NotNull(testPlugin);
        Assert.True(testPlugin!.Loaded);
        Assert.True(host.Commands.IsKnown("PLUGTEST"));
    }

    [Fact]
    public void ScriptSessionUsesPluginRegistry()
    {
        var host = new PluginHost();
        host.Register(new TestPlugin());
        var session = new ScriptSession(new CadDocument(), host.Commands);

        var result = session.Execute("PLUGTEST 0,0");

        Assert.NotEqual(CommandOutcome.Unknown, result.Outcome);
    }
}