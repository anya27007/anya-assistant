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
using AnyaAssistant.Plugins.Web.Tools;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AnyaAssistant.Runtime;

public static class RuntimeServices
{
    private static PluginLoader LoadedPlugins(IServiceProvider services)
    {
        // ToolRegistry loads DLLs and itself depends on SearchRuntime.
        _ = services.GetRequiredService<ToolRegistry>();
        return services.GetRequiredService<PluginLoader>();
    }

    public static void Add (
        ServiceCollection services,
        IConfiguration configuration, string workspaceRoot,
        IApplicationCatalog? catalog = null, string? dataDirectory = null, bool? saveHistory = null,
        bool preferSavedProfiles = false)
    {
        string resolvedDirectory = ChatSession.ResolveDataDirectory(dataDirectory);
        services.AddSingleton (_ => new HttpClient (new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = TimeSpan.FromMinutes(4)
        });

        services.AddSingleton<IApplicationCatalog> (_ => catalog ?? ApplicationCatalog.CreateForWindows ());
        services.AddSingleton<IProcessRunner, ProcessRunner> ();
        services.AddSingleton<ITerminalService> (p => new PlatformTerminal (p.GetRequiredService<IProcessRunner> ()));
        services.AddSingleton<IFileSystemService, PlatformFileSystem> ();
        services.AddSingleton<WorkspaceManager>();
        services.AddSingleton<SearchRuntime>(p => new SearchRuntime(
            resolvedDirectory, configuration,
            p.GetRequiredService<HttpClient>(), new Lazy<PluginLoader>(() => LoadedPlugins(p)), preferSavedProfiles));
        services.AddSingleton<ISearchRuntime>(p => p.GetRequiredService<SearchRuntime>());
        services.AddSingleton<IWebSearchProvider>(p => p.GetRequiredService<SearchRuntime>());
        services.AddSingleton<ICloudRuntime>(p => new CloudRuntime(
            resolvedDirectory, configuration,
            p.GetRequiredService<ISecretStore>(), p.GetRequiredService<HttpClient>(), preferSavedProfiles));
        services.AddSingleton(p => new ChatSettingsService(
            p.GetRequiredService<ICloudRuntime>(), p.GetRequiredService<ISearchRuntime>()));
        services.AddSingleton(p => new CommandRegistryStore(resolvedDirectory, configuration, p.GetRequiredService<ToolRegistry>()));
        services.AddSingleton<ICommandSettings>(p => p.GetRequiredService<CommandRegistryStore>());
        services.AddSingleton<IBrainRuntime>(p => new BrainRuntime(
            configuration, p.GetRequiredService<IApplicationCatalog>(),
            p.GetRequiredService<HttpClient>(), p.GetRequiredService<ICloudRuntime>(), LoadedPlugins(p),
            p.GetRequiredService<CommandRegistryStore>().LoadRegistry));
        services.AddSingleton<IBrain>(p => p.GetRequiredService<IBrainRuntime>()
            .CreateBrain(BrainModes.Normalize(configuration["Brain:Provider"])));
        services.AddSingleton<RiskClassifier> ();
        services.AddSingleton<IPermissionService, PermissionService> ();
        services.AddSingleton (p => new PluginLoader (
            ResolvePluginsDirectory (configuration),
            PluginsEnabled (configuration),
            configuration["Plugins:Trusted"])
            {
                BundledDirectory = Path.Combine(AppContext.BaseDirectory, "plugins", "bundled"),
                Context = new PluginContext(workspaceRoot, p.GetRequiredService<IApplicationCatalog>(),
                    p.GetRequiredService<IProcessRunner>(), p.GetRequiredService<ITerminalService>(),
                    p.GetRequiredService<IFileSystemService>(), p.GetRequiredService<IWebSearchProvider>(),
                    () => SearchProviders.DisplayName(p.GetRequiredService<ISearchRuntime>().Load().Provider))
            });

        services.AddSingleton(p => new ToolSettingsStore(resolvedDirectory, p.GetRequiredService<PluginLoader>(),
            p.GetRequiredService<SearchRuntime>()));
        services.AddSingleton (provider =>
        {
            ToolRegistry registry = new ();

            foreach (ITool tool in provider.GetServices<ITool> ())
            {
                registry.Register (tool);
            }

            PluginLoadReport report = provider.GetRequiredService<ToolSettingsStore>().LoadInto(registry);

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
        services.AddSingleton(new AgentOptions { MaxIterations = 32 });
        // Единое состояние для ручных инструментов и всех запросов ChatSession.
        services.AddSingleton<SessionSecurityState>();
        services.AddSingleton<AgentService> ();

        services.AddSingleton(new FileChatSessionStorage(resolvedDirectory));
        services.AddSingleton(provider => CreateChatSession(
            provider, configuration, workspaceRoot, dataDirectory, saveHistory));
    }

    private static ChatSession CreateChatSession(
        IServiceProvider provider,
        IConfiguration configuration,
        string workspaceRoot,
        string? dataDirectory,
        bool? saveHistory)
    {
        string directory = ChatSession.ResolveDataDirectory(dataDirectory);
        bool persist = saveHistory ?? ChatSession.ReadSaveHistory();
        LegacyDataMigration.Migrate(directory, persist);
        IBrain brain = provider.GetRequiredService<IBrain>();
        ToolRegistry registry = provider.GetRequiredService<ToolRegistry>();
        IUndoableWriter? writer = registry.GetAll().OfType<IUndoableWriter>().FirstOrDefault();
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
            provider.GetRequiredService<FileChatSessionStorage>(), brain, registry, permissions, options,
            mode, model, workspaceRoot, persist, local, writer, configuration["Session:Name"],
            cloud, search, brains, settings, provider.GetRequiredService<ICommandSettings>(),
            provider.GetRequiredService<SessionSecurityState>());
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
