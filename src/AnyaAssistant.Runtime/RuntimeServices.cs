// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Plugins;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Application.Workspaces;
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

        services.AddSingleton<SearchRuntime>(p => new SearchRuntime(
            resolvedDirectory, configuration,
            p.GetRequiredService<HttpClient>(), p.GetRequiredService<WebFetchTool>()));
        services.AddSingleton<ISearchRuntime>(p => p.GetRequiredService<SearchRuntime>());
        services.AddSingleton<IWebSearchProvider>(p => p.GetRequiredService<SearchRuntime>());
        services.AddSingleton<ITool, WebSearchTool>();
        services.AddSingleton<ITool>(p => new FindSiteTool(
            p.GetRequiredService<IWebSearchProvider>(),
            () => SearchProviders.DisplayName(p.GetRequiredService<ISearchRuntime>().Load().Provider)));

        services.AddSingleton<ICloudRuntime>(p => new CloudRuntime(
            resolvedDirectory, configuration,
            p.GetRequiredService<ISecretStore>(), p.GetRequiredService<HttpClient>()));
        services.AddSingleton(p => new ChatSettingsService(
            p.GetRequiredService<ICloudRuntime>(), p.GetRequiredService<ISearchRuntime>()));
        services.AddSingleton<IBrainRuntime>(p => new BrainRuntime(
            configuration, p.GetRequiredService<IApplicationCatalog>(),
            p.GetRequiredService<HttpClient>(), p.GetRequiredService<ICloudRuntime>()));
        services.AddSingleton<IBrain>(p => p.GetRequiredService<IBrainRuntime>()
            .CreateBrain(BrainModes.Normalize(configuration["Brain:Provider"])));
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
        IBrainRuntime brains = provider.GetRequiredService<IBrainRuntime>();
        string mode = BrainModes.Normalize(configuration["Brain:Provider"]);
        ICloudRuntime cloud = provider.GetRequiredService<ICloudRuntime>();
        string model = brains.ModelFor(mode);
        HttpClient? local = mode == BrainModes.Local ? brains.CreateLocalChatClient() : null;

        ISearchRuntime search = provider.GetRequiredService<ISearchRuntime>();
        ChatSettingsService settings = provider.GetRequiredService<ChatSettingsService>();
        return new ChatSession(
            new FileChatSessionStorage(directory), brain, registry, permissions, options,
            mode, model, workspaceRoot, persist, local, writer, configuration["Session:Name"],
            cloud, search, brains, settings);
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

}
