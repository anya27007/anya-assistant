using AnyaAssistant.Infrastructure.Persistence;
using AnyaAssistant.Infrastructure.Security;
// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Plugins;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Application.Workspaces;
using AnyaAssistant.Brains.Cloud;
using AnyaAssistant.Brains.CommandOnly;
using AnyaAssistant.Brains.Local;
using AnyaAssistant.Cli.Commands;
using AnyaAssistant.Cli.Input;
using AnyaAssistant.Cli.Ui;
using AnyaAssistant.Platform.Applications;
using AnyaAssistant.Plugins.Code.Tools;
using AnyaAssistant.Plugins.System.Tools;
using AnyaAssistant.Plugins.Web.Tools;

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
    public static ServiceProvider Build (CliOptions options)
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
            settings.DataDirectory, configuration["Session:Name"]));

        services.AddLogging (builder => builder
            .AddProvider (new StderrLoggerProvider ())
            .AddDebug ()
            .SetMinimumLevel (settings.LogLevel));

        AddApplicationServices (services, configuration);

        services.AddSingleton<IChatBackend, ApplicationChatBackend> ();

        services.AddTransient<ICliCommand, AskCommand> ();
        services.AddTransient<ICliCommand, ToolsCommand> ();
        services.AddTransient<ICliCommand, ToolCommand> ();
        services.AddTransient<ICliCommand, ConfigCommand> ();
        services.AddTransient<ICliCommand, WorkspaceCommand> ();
        services.AddTransient<ICliCommand, StatusCommand> ();

        services.AddSingleton<IChatCommand, ClearCommand> ();
        services.AddSingleton<IChatCommand, CloseCommand> ();
        services.AddSingleton<IChatCommand, HelpCommand> ();
        services.AddSingleton<IChatCommand, ToolsChatCommand> ();
        services.AddSingleton<IChatCommand, ConfigChatCommand> ();
        services.AddSingleton<IChatCommand, WorkspaceChatCommand> ();
        services.AddSingleton<IChatCommand, StatusChatCommand> ();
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

        // Загружаем плагины сразу при старте: ошибки манифестов попадают в лог,
        // а не откладываются до первого обращения к инструментам.
        provider.GetRequiredService<ToolRegistry> ();

        return provider;
    }

    private static void AddApplicationServices (
        ServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSingleton (_ => new HttpClient (new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds (100)
        });

        services.AddSingleton<IApplicationCatalog> (_ => ApplicationCatalog.CreateForWindows ());
        services.AddSingleton<IApplicationLauncher, ProcessApplicationLauncher> ();

        services.AddSingleton<ITool, GetDateTimeTool> ();
        services.AddSingleton<ITool, GetEnvironmentTool> ();
        services.AddSingleton<ITool, GetSystemInfoTool> ();
        services.AddSingleton<ITool, ListProcessesTool> ();
        services.AddSingleton<ITool, OpenAppTool> ();
        services.AddSingleton<ITool, OpenYouTubeTool> ();
        services.AddSingleton<ITool> (_ => new WebFetchTool ());

        WorkspaceManager workspaceManager = new ();
        string workspaceRoot = WorkspaceResolver.Resolve (configuration, workspaceManager);

        services.AddSingleton (workspaceManager);
        services.AddSingleton<ITool> (_ => new ListFilesTool (workspaceRoot));
        services.AddSingleton<ITool> (_ => new ReadFileTool (workspaceRoot));
        services.AddSingleton<ITool> (_ => new SearchFilesTool (workspaceRoot));
        services.AddSingleton<ITool> (_ => new WriteFileTool (workspaceRoot));

        string? searchEndpoint = configuration["WebSearch:Endpoint"];
        if (!string.IsNullOrWhiteSpace (searchEndpoint))
        {
            if (!Uri.TryCreate (searchEndpoint, UriKind.Absolute, out Uri? endpoint))
            {
                throw new InvalidOperationException (
                    $"WebSearch:Endpoint должен быть абсолютным URI: {searchEndpoint}");
            }

            bool allowInsecureHttp = bool.TryParse (
                configuration["WebSearch:AllowInsecureHttp"],
                out bool allowed)
                && allowed;

            services.AddSingleton<ITool> (provider => new WebSearchTool (
                new SearXngSearchProvider (
                    provider.GetRequiredService<HttpClient> (),
                    endpoint,
                    allowInsecureHttp)));
        }

        services.AddSingleton<IBrain> (provider => CreateBrain (provider, configuration));
        services.AddSingleton<RiskClassifier> ();
        services.AddSingleton<IPermissionService, PermissionService> ();
        services.AddSingleton (_ => new PluginLoader (
            ResolvePluginsDirectory (configuration),
            PluginsEnabled (configuration)));

        services.AddSingleton (provider =>
        {
            ToolRegistry registry = new ();

            foreach (ITool tool in provider.GetServices<ITool> ())
            {
                registry.Register (tool);
            }

            PluginLoader pluginLoader = provider.GetRequiredService<PluginLoader> ();
            PluginLoadReport report = pluginLoader.LoadInto (registry);

            if (report.HasFailures)
            {
                ILogger logger = provider
                    .GetRequiredService<ILoggerFactory> ()
                    .CreateLogger ("AnyaAssistant.Plugins");

                foreach (PluginLoadFailure failure in report.Failures)
                {
                    logger.LogWarning (
                        "Плагин не загружен из {Directory}: {Message}",
                        failure.Directory,
                        failure.Message);
                }
            }

            return registry;
        });

        // Один интерактивный пользователь и один Agent на процесс. Отложенные
        // подтверждения хранятся в потокобезопасном словаре внутри AgentService.
        services.AddSingleton<AgentService> ();
    }

    private static bool PluginsEnabled (IConfiguration configuration) =>
        !bool.TryParse (configuration["Plugins:Enabled"], out bool enabled)
        || enabled;

    private static string ResolvePluginsDirectory (IConfiguration configuration)
    {
        string? configuredDirectory = configuration["Plugins:Directory"];

        return string.IsNullOrWhiteSpace (configuredDirectory)
            ? PluginLoader.GetDefaultDirectory ()
            : Path.GetFullPath (configuredDirectory);
    }

    private static IBrain CreateBrain (
        IServiceProvider provider,
        IConfiguration configuration)
    {
        string mode = configuration["Brain:Provider"]?.Trim () ?? string.Empty;

        if (mode.Length == 0
            || mode.Equals ("command-only", StringComparison.OrdinalIgnoreCase)
            || mode.Equals ("commandonly", StringComparison.OrdinalIgnoreCase)
            || mode.Equals ("command", StringComparison.OrdinalIgnoreCase))
        {
            return new CommandOnlyBrain ();
        }

        HttpClient httpClient = provider.GetRequiredService<HttpClient> ();

        if (mode.Equals ("local", StringComparison.OrdinalIgnoreCase))
        {
            string model = RequireSetting (configuration, "Brain:Local:Model");
            Uri? endpoint = ParseEndpoint (configuration["Brain:Local:Endpoint"], "Brain:Local:Endpoint");

            return new LocalOllamaBrain (httpClient, model, endpoint);
        }

        if (mode.Equals ("cloud", StringComparison.OrdinalIgnoreCase))
        {
            string model = RequireSetting (configuration, "Brain:Cloud:Model");


            Uri endpoint = ParseEndpoint (
                configuration["Brain:Cloud:Endpoint"] ?? "https://api.openai.com/v1/chat/completions",
                "Brain:Cloud:Endpoint")
                ?? throw new InvalidOperationException ("Brain:Cloud:Endpoint не задан.");

            if (endpoint.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(endpoint.UserInfo))
                throw new InvalidOperationException ("Для облачной модели нужен HTTPS.");
            string apiKey = provider.GetRequiredService<ISecretStore> ().Read ("AnyaAssistant/" + endpoint.Authority)
                ?? Environment.GetEnvironmentVariable ("ANYA_Brain__Cloud__ApiKey")
                ?? throw new InvalidOperationException ("Добавьте ключ в диспетчер учётных данных Windows.");
            return new CloudOpenAiCompatibleBrain (httpClient, endpoint, model, apiKey);
        }

        throw new InvalidOperationException (
            $"Неизвестный режим мозга: {mode}. Допустимо: command-only, local, cloud.");
    }

    private static string RequireSetting (IConfiguration configuration, string key)
    {
        string? value = configuration[key];

        if (string.IsNullOrWhiteSpace (value))
        {
            throw new InvalidOperationException ($"Не задана настройка {key}.");
        }

        return value.Trim ();
    }

    private static Uri? ParseEndpoint (string? value, string key)
    {
        if (string.IsNullOrWhiteSpace (value))
        {
            return null;
        }

        if (!Uri.TryCreate (value, UriKind.Absolute, out Uri? endpoint))
        {
            throw new InvalidOperationException ($"{key} должен быть абсолютным URI: {value}");
        }

        return endpoint;
    }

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
