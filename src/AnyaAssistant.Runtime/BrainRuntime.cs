// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Application.Plugins;
using AnyaAssistant.Brains.CommandOnly;
using AnyaAssistant.Brains.Local;

using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Runtime;

/// <summary>Создаёт CommandOnly/Local/Cloud мозг по текущим настройкам и переключает его в ChatSession.</summary>
public sealed class BrainRuntime(
    IConfiguration configuration,
    IApplicationCatalog catalog,
    HttpClient httpClient,
    ICloudRuntime cloud, PluginLoader? plugins = null, Func<CommandRegistry>? loadCommands = null) : IBrainRuntime
{
    private readonly IConfiguration _configuration = configuration
        ?? throw new ArgumentNullException(nameof(configuration));
    private readonly IApplicationCatalog _catalog = catalog
        ?? throw new ArgumentNullException(nameof(catalog));
    private readonly HttpClient _httpClient = httpClient
        ?? throw new ArgumentNullException(nameof(httpClient));
    private readonly ICloudRuntime _cloud = cloud
        ?? throw new ArgumentNullException(nameof(cloud));

    public IReadOnlyList<string> AvailableModes => [.. BrainModes.All, .. plugins?.ProviderNames<IBrainPlugin>() ?? []];

    public IBrain CreateBrain(string mode)
    {
        string normalized = BrainModes.Normalize(mode);
        return normalized switch
        {
            BrainModes.CommandOnly => CreateCommandOnly(),
            BrainModes.Local => CreateLocal(),
            BrainModes.Cloud => _cloud.CreateBrain(),
            _ => Plugin(normalized).CreateBrain()
        };
    }

    public string ModelFor(string mode)
    {
        string normalized = BrainModes.Normalize(mode);
        return normalized switch
        {
            BrainModes.Local => Setting("Brain:Local:Model") ?? string.Empty,
            BrainModes.Cloud => _cloud.Load().Model,
            BrainModes.CommandOnly => CommandOnlyModel(),
            _ => Plugin(normalized).Model
        };
    }

    private IBrainPlugin Plugin(string name) =>
        plugins?.ResolveProvider<IBrainPlugin>(name)
        ?? throw new InvalidOperationException($"Провайдер {name} недоступен.");

    public HttpClient? CreateLocalChatClient()
    {
        Uri baseAddress = ParseEndpoint(Setting("Brain:Local:Endpoint"), "Brain:Local:Endpoint")
            ?? new Uri("http://localhost:11434/");
        return new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = baseAddress,
            Timeout = TimeSpan.FromMinutes(4)
        };
    }

    private CommandOnlyBrain CreateCommandOnly()
    {
        string? fallback = Setting("Brain:Fallback")?.ToLowerInvariant();
        IBrain? fallbackBrain = fallback switch
        {
            null or "" => null,
            "local" or "cloud" => CreateBrain(fallback!),
            _ => throw new InvalidOperationException("Brain:Fallback должен быть local или cloud.")
        };
        return new CommandOnlyBrain(_catalog, fallbackBrain, loadCommands);
    }

    private LocalOllamaBrain CreateLocal()
    {
        string model = RequireSetting("Brain:Local:Model");
        Uri? endpoint = ParseEndpoint(Setting("Brain:Local:Endpoint"), "Brain:Local:Endpoint");
        return new LocalOllamaBrain(_httpClient, model, endpoint);
    }

    private string CommandOnlyModel()
    {
        string? fallback = Setting("Brain:Fallback")?.ToLowerInvariant();
        try
        {
            return fallback is "local" or "cloud" ? ModelFor(fallback) : string.Empty;
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            return string.Empty;
        }
    }

    private string? Setting(string key)
    {
        string? value = _configuration[key]?.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private string RequireSetting(string key) =>
        Setting(key) ?? throw new InvalidOperationException($"Не задан параметр настроек {key}.");

    private static Uri? ParseEndpoint(string? value, string key)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? endpoint))
            throw new InvalidOperationException($"{key} должен быть абсолютным URI: {value}");
        return endpoint;
    }
}
