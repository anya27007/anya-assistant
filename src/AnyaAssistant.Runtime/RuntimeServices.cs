// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Plugins;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Application.Workspaces;
using AnyaAssistant.Brains.Cloud;
using AnyaAssistant.Brains.CommandOnly;
using AnyaAssistant.Brains.Local;
using AnyaAssistant.Platform.Applications;
using AnyaAssistant.Platform.Files;
using AnyaAssistant.Platform.Process;
using AnyaAssistant.Platform.Terminal;
using AnyaAssistant.Plugins.Code.Git;
using AnyaAssistant.Plugins.Code.Tools;
using AnyaAssistant.Plugins.System.Tools;
using AnyaAssistant.Plugins.Web.Tools;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AnyaAssistant.Runtime;

public static class RuntimeServices
{
    public static void Add (
        ServiceCollection services,
        IConfiguration configuration, string workspaceRoot, ReviewedWriter? writer = null,
        IApplicationCatalog? catalog = null, string? dataDirectory = null, bool? saveHistory = null)
    {
        string resolvedDirectory = ChatSession.ResolveDataDirectory(dataDirectory);
        ReviewedWriter effectiveWriter = writer ?? new ReviewedWriter(workspaceRoot);
        services.AddSingleton (_ => new HttpClient (new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromMinutes(4)
        });

        services.AddSingleton<IApplicationCatalog> (_ => catalog ?? ApplicationCatalog.CreateForWindows ());
        services.AddSingleton<IApplicationLauncher, ProcessApplicationLauncher> ();
        services.AddSingleton<IProcessRunner, ProcessRunner> ();
        services.AddSingleton<ITerminalService> (p => new PlatformTerminal (p.GetRequiredService<IProcessRunner> ()));
        services.AddSingleton<IFileSystemService, PlatformFileSystem> ();
        services.AddSingleton<IGitService> (p => new GitClient (workspaceRoot, p.GetRequiredService<IProcessRunner> ()));

        services.AddSingleton<ITool, GetDateTimeTool> ();
        services.AddSingleton<ITool, GetEnvironmentTool> ();
        services.AddSingleton<ITool, GetSystemInfoTool> ();
        services.AddSingleton<ITool, ListProcessesTool> ();
        services.AddSingleton<ITool, OpenAppTool> ();
        services.AddSingleton<ITool>(_ => new OpenSiteTool());
        services.AddSingleton<WebFetchTool>(_ => new WebFetchTool());
        services.AddSingleton<ITool>(p => p.GetRequiredService<WebFetchTool>());

        services.AddSingleton<WorkspaceManager>();
        services.AddSingleton<ITool> (_ => new ListFilesTool (workspaceRoot));
        services.AddSingleton<ITool> (_ => new ReadFileTool (workspaceRoot));
        services.AddSingleton<ITool> (_ => new SearchFilesTool (workspaceRoot));
        services.AddSingleton(effectiveWriter);
        services.AddSingleton<IUndoableWriter>(effectiveWriter);
        services.AddSingleton<ITool>(effectiveWriter);
        services.AddSingleton<ITool>(_ => new EditFileTool(workspaceRoot));
        services.AddSingleton<ITool>(p => new DeleteFileTool(workspaceRoot, p.GetRequiredService<IFileSystemService>()));
        services.AddSingleton<ITool>(p => new GitStatusTool(workspaceRoot, p.GetRequiredService<IGitService>()));
        services.AddSingleton<ITool>(p => new GitLogTool(workspaceRoot, p.GetRequiredService<IGitService>()));
        services.AddSingleton<ITool>(p => new GitDiffTool(workspaceRoot, p.GetRequiredService<IGitService>()));
        services.AddSingleton<ITool>(p => new GitBranchTool(workspaceRoot, p.GetRequiredService<IGitService>()));
        services.AddSingleton<ITool>(p => new GitCommitTool(workspaceRoot, p.GetRequiredService<IGitService>()));
        services.AddSingleton<ITool>(p => new RunCommandTool(p.GetRequiredService<ITerminalService>(), workspaceRoot));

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

            services.AddSingleton<IWebSearchProvider>(p =>
                new SearXngSearchProvider(p.GetRequiredService<HttpClient>(), endpoint, allowInsecureHttp));
            services.AddSingleton<ITool, WebSearchTool>();
        }
        else
            services.AddSingleton<IWebSearchProvider, BingRssProvider>();

        services.AddSingleton<ITool>(p => new FindSiteTool(p.GetRequiredService<IWebSearchProvider>(),
            string.IsNullOrWhiteSpace(searchEndpoint) ? "Bing" : "SearXNG"));

        services.AddSingleton<ICloudRuntime>(p => new CloudRuntime(
            resolvedDirectory, configuration,
            p.GetRequiredService<ISecretStore>(), p.GetRequiredService<HttpClient>()));
        services.AddSingleton<IBrain>(p => CreateBrain(p, configuration));
        services.AddSingleton<RiskClassifier> ();
        services.AddSingleton<IPermissionService, PermissionService> ();
        services.AddSingleton (_ => new PluginLoader (
            ResolvePluginsDirectory (configuration),
            PluginsEnabled (configuration),
            configuration["Plugins:Trusted"]));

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
        // До четырёх команд по два шага (поиск, открытие) и итоговый ответ.
        services.AddSingleton(new AgentOptions { MaxIterations = 9 });
        services.AddSingleton<AgentService> ();

        services.AddSingleton(provider => CreateChatSession(
            provider, configuration, workspaceRoot, effectiveWriter, dataDirectory, saveHistory));
    }

    private static ChatSession CreateChatSession(
        IServiceProvider provider,
        IConfiguration configuration,
        string workspaceRoot,
        ReviewedWriter writer,
        string? dataDirectory,
        bool? saveHistory)
    {
        string directory = ChatSession.ResolveDataDirectory(dataDirectory);
        bool persist = saveHistory ?? ChatSession.ReadSaveHistory();
        LegacyDataMigration.Migrate(directory, persist);
        IBrain brain = provider.GetRequiredService<IBrain>();
        ToolRegistry registry = provider.GetRequiredService<ToolRegistry>();
        IPermissionService permissions = provider.GetRequiredService<IPermissionService>();
        AgentOptions options = provider.GetRequiredService<AgentOptions>();
        string mode = brain is CommandOnlyBrain ? "CommandOnly" : brain is LocalOllamaBrain ? "Local" : "Cloud";
        string profile = mode == "CommandOnly"
            ? configuration["Brain:Fallback"]?.Trim().ToLowerInvariant() ?? string.Empty
            : mode.ToLowerInvariant();
        ICloudRuntime cloud = provider.GetRequiredService<ICloudRuntime>();
        string model = string.IsNullOrEmpty(profile)
            ? string.Empty
            : profile == "cloud"
                ? cloud.Load().Model
                : configuration[$"Brain:{profile}:Model"] ?? string.Empty;
        HttpClient? local = null;
        if (profile == "local")
        {
            local = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            {
                BaseAddress = new Uri(configuration["Brain:Local:Endpoint"] ?? "http://localhost:11434/"),
                Timeout = TimeSpan.FromMinutes(4)
            };
        }

        return new ChatSession(
            new FileChatSessionStorage(directory), brain, registry, permissions, options,
            mode, model, workspaceRoot, persist, local, writer, configuration["Session:Name"], cloud);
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
        IConfiguration configuration, string? selected = null)
    {
        string mode = selected ?? configuration["Brain:Provider"]?.Trim () ?? string.Empty;

        if (mode.Length == 0
            || mode.Equals ("command-only", StringComparison.OrdinalIgnoreCase)
            || mode.Equals ("commandonly", StringComparison.OrdinalIgnoreCase)
            || mode.Equals ("command", StringComparison.OrdinalIgnoreCase))
        {
            var fallback = configuration["Brain:Fallback"]?.Trim().ToLowerInvariant();
            IBrain? model = fallback switch
            {
                null or "" => null,
                "local" or "cloud" => CreateBrain(provider, configuration, fallback),
                _ => throw new InvalidOperationException("Brain:Fallback допускает local или cloud.")
            };
            return new CommandOnlyBrain(provider.GetRequiredService<IApplicationCatalog>(), model);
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
            return provider.GetRequiredService<ICloudRuntime>().CreateBrain();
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
}
