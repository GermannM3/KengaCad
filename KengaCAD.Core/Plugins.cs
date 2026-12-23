using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace KengaCAD.Core;

/// <summary>Версия публичного API ядра для плагинов (SDK).</summary>
public static class KengaCadSdk
{
    /// <summary>Семантическая версия SDK. Меняется при ломающих изменениях IPlugin.</summary>
    public const string Version = "5.0.0";

    /// <summary>Версия контракта плагинов: плагин объявляет совместимую версию.</summary>
    public const int PluginApiVersion = 1;
}

/// <summary>
/// Контракт плагина KengaCAD. Плагин — сборка (.dll) с классом,
/// реализующим этот интерфейс и имеющим публичный конструктор без параметров.
/// </summary>
public interface IPlugin
{
    /// <summary>Имя плагина (уникальное).</summary>
    string Name { get; }

    /// <summary>Версия плагина.</summary>
    string Version { get; }

    /// <summary>Версия API плагинов, под которую написан плагин.</summary>
    int ApiVersion { get; }

    /// <summary>Инициализация: регистрация команд, настройка. Вызывается один раз.</summary>
    void Initialize(PluginContext context);
}

/// <summary>Контекст, который хост передаёт плагину при инициализации.</summary>
public sealed class PluginContext
{
    /// <summary>Реестр команд ядра: плагин может регистрировать свои команды.</summary>
    public CommandRegistry Commands { get; }

    /// <summary>Каталог, из которого загружен плагин (для ресурсов).</summary>
    public string PluginDirectory { get; }

    /// <summary>Версия API плагинов, ожидаемая хостом.</summary>
    public int ApiVersion { get; }

    public PluginContext(CommandRegistry commands, string pluginDirectory, int apiVersion)
    {
        Commands = commands ?? throw new ArgumentNullException(nameof(commands));
        PluginDirectory = pluginDirectory ?? "";
        ApiVersion = apiVersion;
    }
}

/// <summary>Итог загрузки одного плагина.</summary>
public sealed class PluginInfo
{
    public string Name { get; init; } = "";
    public string Version { get; init; } = "";
    public string Path { get; init; } = "";
    public bool Loaded { get; init; }
    public string? Error { get; init; }
}

/// <summary>
/// Хост плагинов: загружает сборки из каталога, находит типы <see cref="IPlugin"/>,
/// вызывает <see cref="IPlugin.Initialize"/> и регистрирует команды в ядре.
/// Ошибка одного плагина не ломает загрузку остальных.
/// </summary>
public sealed class PluginHost
{
    private readonly List<PluginInfo> _plugins = new();

    /// <summary>Реестр команд ядра, в который регистрируются плагины.</summary>
    public CommandRegistry Commands { get; }

    /// <summary>Результаты загрузки (в порядке обработки).</summary>
    public IReadOnlyList<PluginInfo> Plugins => _plugins;

    public PluginHost(CommandRegistry? commands = null)
    {
        Commands = commands ?? new CommandRegistry();
    }

    /// <summary>
    /// Загрузить все .dll из каталога. Неизвестные сборки (без IPlugin)
    /// пропускаются; ошибки фиксируются в <see cref="Plugins"/>.
    /// </summary>
    public IReadOnlyList<PluginInfo> LoadFromDirectory(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            return Array.Empty<PluginInfo>();

        foreach (var dll in Directory.GetFiles(directory, "*.dll"))
            LoadAssembly(dll);

        return _plugins;
    }

    /// <summary>Загрузить плагины из одной сборки.</summary>
    public IReadOnlyList<PluginInfo> LoadAssembly(string path)
    {
        var added = new List<PluginInfo>();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return added;

        System.Reflection.Assembly assembly;
        try
        {
            assembly = System.Reflection.Assembly.LoadFrom(path);
        }
        catch (Exception ex)
        {
            var info = new PluginInfo
            {
                Path = path,
                Loaded = false,
                Error = $"Не удалось загрузить сборку: {ex.Message}"
            };
            _plugins.Add(info);
            added.Add(info);
            return added;
        }

        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            types = ex.Types.Where(t => t != null).ToArray()!;
        }

        foreach (var type in types)
        {
            if (type.IsAbstract || type.IsInterface) continue;
            if (!typeof(IPlugin).IsAssignableFrom(type)) continue;

            added.Add(LoadPluginType(type, path));
        }

        return added;
    }

    /// <summary>Зарегистрировать готовый экземпляр плагина (для тестов и встроенных плагинов).</summary>
    public PluginInfo Register(IPlugin plugin, string path = "")
    {
        if (plugin == null) throw new ArgumentNullException(nameof(plugin));

        if (plugin.ApiVersion != KengaCadSdk.PluginApiVersion)
        {
            var mismatch = new PluginInfo
            {
                Name = plugin.Name,
                Version = plugin.Version,
                Path = path,
                Loaded = false,
                Error = $"Несовместимая версия API плагина: {plugin.ApiVersion}, ожидается {KengaCadSdk.PluginApiVersion}"
            };
            _plugins.Add(mismatch);
            return mismatch;
        }

        try
        {
            var ctx = new PluginContext(Commands, Path.GetDirectoryName(path) ?? "", KengaCadSdk.PluginApiVersion);
            plugin.Initialize(ctx);
            var info = new PluginInfo
            {
                Name = plugin.Name,
                Version = plugin.Version,
                Path = path,
                Loaded = true
            };
            _plugins.Add(info);
            return info;
        }
        catch (Exception ex)
        {
            var info = new PluginInfo
            {
                Name = plugin.Name,
                Version = plugin.Version,
                Path = path,
                Loaded = false,
                Error = ex.Message
            };
            _plugins.Add(info);
            return info;
        }
    }

    private PluginInfo LoadPluginType(Type type, string path)
    {
        IPlugin? plugin;
        try
        {
            plugin = (IPlugin?)Activator.CreateInstance(type);
        }
        catch (Exception ex)
        {
            var fail = new PluginInfo
            {
                Name = type.Name,
                Path = path,
                Loaded = false,
                Error = $"Не удалось создать плагин: {ex.Message}"
            };
            _plugins.Add(fail);
            return fail;
        }

        if (plugin == null)
        {
            var fail = new PluginInfo { Name = type.Name, Path = path, Loaded = false, Error = "Конструктор вернул null" };
            _plugins.Add(fail);
            return fail;
        }

        return Register(plugin, path);
    }
}