// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Application.Workspaces;
using AnyaAssistant.Infrastructure.Security;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AnyaAssistant.Runtime;

/// <summary>
/// Тонкая оболочка Studio/Desktop над единым <see cref="ChatSession"/>.
/// Здесь осталась только сборка зависимостей, отображение и журналирование.
/// </summary>
public sealed partial class StudioSession : IDisposable
{
    public const string DefaultChat = ChatSession.DefaultChat;

    private readonly ServiceProvider _services;
    private readonly ChatSession _session;
    private readonly ICloudRuntime _cloud;
    private readonly ISearchRuntime _search;

    public StudioSession(string? directory = null, string? workspace = null,
        IApplicationCatalog? catalog = null, bool? saveHistory = null, ISecretStore? secrets = null)
    {
        string resolvedDirectory = ResolveDataDirectory(directory);
        DataDirectory = resolvedDirectory;
        Directory.CreateDirectory(resolvedDirectory);
        _preferences = new PreferenceStore(resolvedDirectory);
        bool persist = saveHistory ?? (Environment.GetEnvironmentVariable("ANYA_SAVE_HISTORY") == null
            ? _preferences.Value.Behavior?.SaveHistory : null) ?? ChatSession.ReadSaveHistory();
        LegacyDataMigration.Migrate(resolvedDirectory, persist);

        string? configPath = Environment.GetEnvironmentVariable("ANYA_CONFIG");
        IConfigurationRoot config = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile(configPath == null ? "appsettings.json" : Path.GetFullPath(configPath),
                optional: configPath == null)
            .AddInMemoryCollection(_preferences.Value.Configuration())
            .AddEnvironmentVariables("ANYA_").Build();
        _configuration = config;

        string workspaceRoot = new WorkspaceManager().OpenOrCreate(
            workspace ?? config["Workspace:Root"] ?? Path.Combine(resolvedDirectory, "Workspace"));
        ServiceCollection services = new();
        services.AddLogging(builder => builder.AddProvider(new StudioFileLoggerProvider(resolvedDirectory)));
        services.AddSingleton<ISecretStore>(secrets ?? new WindowsSecretStore());
        RuntimeServices.Add(services, config, workspaceRoot, catalog, resolvedDirectory, persist, preferSavedProfiles: true);
        _services = services.BuildServiceProvider();
        // Запуск без модели позволяет исправить настройки, если ключ или плагин больше недоступен.
        var mode = config["Brain:Provider"] ?? BrainModes.CommandOnly;
        var fallback = config["Brain:Fallback"];
        config["Brain:Provider"] = BrainModes.CommandOnly;
        config["Brain:Fallback"] = null;
        _session = _services.GetRequiredService<ChatSession>();
        config["Brain:Provider"] = mode;
        config["Brain:Fallback"] = fallback;
        if (mode != BrainModes.CommandOnly || !string.IsNullOrEmpty(fallback))
        {
            var result = _session.ConfigureMode(mode, out var applied);
            if (!applied) StartupWarning = result.Text;
        }
        _cloud = _services.GetRequiredService<ICloudRuntime>();
        _search = _services.GetRequiredService<ISearchRuntime>();
        Commands = _services.GetRequiredService<ICommandSettings>();
    }

    public string Mode => _session.Mode;
    public string DataDirectory { get; }
    public string? StartupWarning { get; private set; }
    public IReadOnlyList<string> Modes => _services.GetRequiredService<IBrainRuntime>().AvailableModes;
    public ICommandSettings Commands { get; }
    public IReadOnlyList<string> SearchProviders => _search.AvailableProviders;
    public string Model => _session.Model;
    public Profile User => _session.User;
    public string Workspace => _session.Workspace;
    public string? UndoPath => _session.UndoPath;
    public string[] Tools => _session.Tools;
    public string[] Chats => _session.Chats;
    public IReadOnlyList<Turn> History => _session.History;
    public void AuditRejection() => _session.AuditRejection();

    /// <summary>Несекретные настройки облака для интерфейса; ключ API не возвращается.</summary>
    public CloudSettings? CloudInfo
    {
        get
        {
            try
            {
                return _cloud.Load();
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
            {
                return null;
            }
        }
    }

    public SearchSettings? SearchInfo
    {
        get
        {
            try
            {
                return _search.Load();
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
            {
                return null;
            }
        }
    }

    public Task<Reply> Ask(string input, Func<string, Task<bool>> confirm, CancellationToken token,
        Func<string, Task>? onText = null, bool autoOpen = false, bool unlimitedIterations = false)
        => _session.Ask(input, confirm, token, onText, autoOpen, unlimitedIterations);

    public Reply ConfigureSearch(string provider, string? endpoint)
        => _session.ConfigureSearch(provider, endpoint);

    public SearchSettings ConfigureSearch(string provider, string? endpoint, bool? allowInsecureHttp)
        => _search.Save(provider, endpoint, allowInsecureHttp);

    public Reply ConfigureMode(string mode)
    {
        var result = _session.ConfigureMode(mode, out var applied);
        if (applied) RememberMode();
        return result;
    }

    /// <summary>Сохраняет настройки OpenAI-совместимого облака и применяет их в текущем сеансе.</summary>
    public Reply ConfigureCloud(string provider, string? endpoint, string model, string? apiKey)
    {
        CheckOverride("Brain:Cloud:Provider", provider);
        CheckOverride("Brain:Cloud:Endpoint", endpoint ?? CloudProfiles.DefaultEndpoint(provider));
        CheckOverride("Brain:Cloud:Model", model);
        var result = _session.ConfigureCloud(provider, endpoint, model, apiKey);
        if (Mode == BrainModes.Cloud && Model.Length != 0) RememberMode();
        return result;
    }

    /// <summary>Единый каталог данных для всех оболочек.</summary>
    public static string ResolveDataDirectory(string? directory = null)
        => ChatSession.ResolveDataDirectory(directory);

    public void Dispose()
    {
        _session.Dispose();
        _services.Dispose();
    }
}
