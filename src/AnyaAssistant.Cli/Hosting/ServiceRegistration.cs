// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Infrastructure.Persistence;
using AnyaAssistant.Infrastructure.Security;
using AnyaAssistant.Runtime;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Application.Workspaces;
using AnyaAssistant.Cli.Commands;
using AnyaAssistant.Cli.Input;
using AnyaAssistant.Cli.Ui;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AnyaAssistant.Cli.Hosting;

/// <summary>
/// Корень композиции CLI-хоста: конфигурация, логирование и регистрация сервисов.
/// </summary>
internal static class ServiceRegistration
{
    /// <summary>
    /// Собирает DI-контейнер CLI-хоста.
    /// </summary>
    /// <param name="options">Глобальные опции, разобранные из аргументов.</param>
    public static ServiceProvider Build (CliOptions options, bool warnOnDefaultWorkspace = true)
    {
        ArgumentNullException.ThrowIfNull (options);

        IConfigurationRoot configuration = BuildConfiguration (options);
        CliSettings settings = CliSettingsResolver.Resolve (
            options,
            configuration,
            Console.IsOutputRedirected);

        ServiceCollection services = new ();

        services.AddSingleton<IConfiguration> (configuration);
        services.AddSingleton (settings);
        services.AddSingleton<ISecretStore, WindowsSecretStore> ();
        services.AddSingleton<IConversationStore> (new ConversationStore (
            settings.DataDirectory,
            ResolveHistorySession (configuration["Session:Name"])));

        services.AddLogging (builder => builder
            .AddProvider (new StderrLoggerProvider ())
            .AddDebug ()
            .SetMinimumLevel (settings.LogLevel));

        string workspaceRoot = WorkspaceResolver.Resolve (
            configuration,
            new WorkspaceManager (),
            warnOnDefaultWorkspace,
            Console.Error);
        RuntimeServices.Add (
            services,
            configuration,
            workspaceRoot,
            dataDirectory: settings.DataDirectory,
            saveHistory: ChatSession.ReadSaveHistory ());

        services.AddSingleton<IChatBackend> (
            provider => new ApplicationChatBackend (provider.GetRequiredService<ChatSession> ()));

        services.AddTransient<ICliCommand, AskCommand> ();
        services.AddTransient<ICliCommand, ToolsCommand> ();
        services.AddTransient<ICliCommand, ToolCommand> ();
        services.AddTransient<ICliCommand, ConfigCommand> ();
        services.AddTransient<ICliCommand, CloudCommand> ();
        services.AddTransient<ICliCommand, SearchCommand> ();
        services.AddTransient<ICliCommand, CommandsCommand> ();
        services.AddTransient<ICliCommand, WorkspaceCommand> ();
        services.AddTransient<ICliCommand, StatusCommand> ();

        services.AddSingleton<IChatCommand, ClearCommand> ();
        services.AddSingleton<IChatCommand, CloseCommand> ();
        services.AddSingleton<IChatCommand, HelpCommand> ();
        services.AddSingleton<IChatCommand, ToolsChatCommand> ();
        services.AddSingleton<IChatCommand, ConfigChatCommand> ();
        services.AddSingleton<IChatCommand, WorkspaceChatCommand> ();
        services.AddSingleton<IChatCommand, StatusChatCommand> ();
        services.AddSingleton<IChatCommand, ExitCommand> ();
        services.AddSingleton<IChatCommand> (_ => new BackendChatCommand (
            "/mode", "Показать или переключить режим: CommandOnly|Local|Cloud|plugin.ID"));
        services.AddSingleton<IChatCommand> (_ => new BackendChatCommand (
            "/cloud", "Облако: /cloud use <openai|openrouter|custom> <модель> [адрес], /cloud set-key <ключ>, /cloud clear-key"));
        services.AddSingleton<IChatCommand> (_ => new BackendChatCommand (
            "/search", "Поиск: /search query <запрос>, /search use <duckduckgo|google|bing|searxng|custom|plugin.ID> [адрес]"));
        services.AddSingleton<IChatCommand> (_ => new BackendChatCommand (
            "/commands", "Команды без ИИ: /commands [add <фраза> => <действие> + <действие>]"));
        services.AddSingleton<IChatCommand> (_ => new BackendChatCommand (
            "/name", "Задать имя пользователя"));
        services.AddSingleton<IChatCommand> (_ => new BackendChatCommand (
            "/memory", "Запомнить предпочтения"));
        services.AddSingleton<IChatCommand> (_ => new BackendChatCommand (
            "/chat", "Переключить чат"));
        services.AddSingleton<IChatCommand> (_ => new BackendChatCommand (
            "/forget", "Сбросить имя и память"));
        services.AddSingleton<IChatCommand> (_ => new BackendChatCommand (
            "/history", "Показать последние сообщения"));
        services.AddSingleton<IChatCommand> (_ => new BackendChatCommand (
            "/undo", "Отменить последнюю правку файла"));
        services.AddSingleton<IChatCommand> (_ => new BackendChatCommand (
            "/agent", "Принудительно отправить запрос агенту"));
        services.AddSingleton<IChatCommand> (_ => new BackendChatCommand (
            "/write", "Записать файл: /write <путь> <текст>"));
        services.AddSingleton (provider => new ChatCommandRegistry (
            provider.GetServices<IChatCommand> ()));

        services.AddTransient (provider => new CliCommandRouter (
            provider.GetServices<ICliCommand> ()));

        services.AddSingleton<InteractiveChatRunner> ();
        services.AddTransient<CliApplication> ();

        ServiceProvider provider = services.BuildServiceProvider (new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });

        // ToolRegistry создаётся лениво из фабрики RuntimeServices: только при первом
        // обращении к инструментам или агенту. --help, version и ошибки разбора
        // не запускают сканирование приложений и загрузку плагинов.
        return provider;
    }

    /// <summary>
    /// Определяет сессию для сохранения истории: выбранный чат сохраняется всегда,
    /// чат по умолчанию — только при <c>ANYA_SAVE_HISTORY=1</c>.
    /// </summary>
    internal static string? ResolveHistorySession (string? configuredSession)
        => ChatSession.ResolveHistorySession (configuredSession);

    /// <summary>
    /// Определяет JSON-режим до создания DI. Нужен для ошибок разбора, когда
    /// <c>--json</c> задан в конфигурации или переменной окружения.
    /// </summary>
    /// <param name="options">Опции, разобранные из аргументов.</param>
    public static bool ShouldUseJson (CliOptions options)
    {
        ArgumentNullException.ThrowIfNull (options);

        if (options.Json)
        {
            return true;
        }

        try
        {
            IConfigurationRoot configuration = BuildConfiguration (options);
            return CliSettingsResolver.ResolveJson (options, configuration);
        }
        catch (Exception)
        {
            // Ошибка конфигурации будет показана при обычном запуске.
            return false;
        }
    }

    private static IConfigurationRoot BuildConfiguration (CliOptions options)
    {
        string? configPath = options.ConfigPath;

        if (string.IsNullOrWhiteSpace (configPath))
        {
            configPath = Environment.GetEnvironmentVariable ("ANYA_CONFIG");
        }

        ConfigurationBuilder builder = new ();
        builder.SetBasePath (AppContext.BaseDirectory);

        if (!options.NoConfig)
        {
            bool optional = string.IsNullOrWhiteSpace (configPath);

            builder.AddJsonFile (
                optional ? "appsettings.json" : Path.GetFullPath (configPath!),
                optional: optional,
                reloadOnChange: false);
        }

        builder.AddEnvironmentVariables (prefix: "ANYA_");

        return builder.Build ();
    }
}
