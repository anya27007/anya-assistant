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
public sealed class StudioSession : IDisposable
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
        Directory.CreateDirectory(resolvedDirectory);
        bool persist = saveHistory ?? ChatSession.ReadSaveHistory();
        LegacyDataMigration.Migrate(resolvedDirectory, persist);

        string? configPath = Environment.GetEnvironmentVariable("ANYA_CONFIG");
        IConfigurationRoot config = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile(configPath == null ? "appsettings.json" : Path.GetFullPath(configPath),
                optional: configPath == null)
            .AddEnvironmentVariables("ANYA_").Build();

        string workspaceRoot = new WorkspaceManager().OpenOrCreate(
            workspace ?? config["Workspace:Root"] ?? Path.Combine(resolvedDirectory, "Workspace"));
        ServiceCollection services = new();
        services.AddLogging(builder => builder.AddProvider(new StudioFileLoggerProvider(resolvedDirectory)));
        services.AddSingleton<ISecretStore>(secrets ?? new WindowsSecretStore());
        RuntimeServices.Add(services, config, workspaceRoot, catalog, resolvedDirectory, persist);
        _services = services.BuildServiceProvider();
        _session = _services.GetRequiredService<ChatSession>();
        _cloud = _services.GetRequiredService<ICloudRuntime>();
        _search = _services.GetRequiredService<ISearchRuntime>();
        Commands = _services.GetRequiredService<ICommandSettings>();
    }

    public string Mode => _session.Mode;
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
        Func<string, Task>? onText = null, bool autoOpen = false)
        => _session.Ask(input, confirm, token, onText, autoOpen);

    public Reply ConfigureSearch(string provider, string? endpoint)
        => _session.ConfigureSearch(provider, endpoint);

    public Reply ConfigureMode(string mode)
        => _session.ConfigureMode(mode);

    /// <summary>Сохраняет настройки OpenAI-совместимого облака и применяет их в текущем сеансе.</summary>
    public Reply ConfigureCloud(string provider, string? endpoint, string model, string? apiKey)
        => _session.ConfigureCloud(provider, endpoint, model, apiKey);

    /// <summary>Единый каталог данных для всех оболочек.</summary>
    public static string ResolveDataDirectory(string? directory = null)
        => ChatSession.ResolveDataDirectory(directory);

    public void Dispose()
    {
        _session.Dispose();
        _services.Dispose();
    }
}
