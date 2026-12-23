// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Brains.Cloud;

using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Runtime;

/// <summary>
/// Облачная конфигурация OpenAI/OpenRouter: провайдер, модель и адрес хранятся
/// в cloud.json, ключ — в диспетчере учётных данных Windows (или переменной окружения).
/// </summary>
public sealed class CloudRuntime : ICloudRuntime
{
    private static readonly JsonSerializerOptions FileJson = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _filePath;
    private readonly IConfiguration _configuration;
    private readonly ISecretStore _secrets;
    private readonly HttpClient _httpClient;
    private readonly bool _preferSaved;

    public CloudRuntime(
        string dataDirectory,
        IConfiguration configuration,
        ISecretStore secrets,
        HttpClient httpClient, bool preferSaved = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(secrets);
        ArgumentNullException.ThrowIfNull(httpClient);

        _filePath = Path.Combine(dataDirectory, "cloud.json");
        _configuration = configuration;
        _secrets = secrets;
        _httpClient = httpClient;
        _preferSaved = preferSaved;
    }

    public CloudSettings Load() => ResolveSettings(ReadFile());

    private CloudSettings ResolveSettings(StoredCloud stored)
    {
        string? Config(string name) => _preferSaved && stored.Provider != null
            ? Environment.GetEnvironmentVariable($"ANYA_Brain__Cloud__{name}")?.Trim()
            : Setting("Brain:Cloud:" + name);
        string? configProvider = Config("Provider");
        string? configEndpoint = Config("Endpoint");
        string? configModel = Config("Model");

        string? providerRaw = configProvider ?? stored.Provider;
        string? endpointRaw;
        if (configEndpoint != null)
        {
            endpointRaw = configEndpoint;
        }
        else if (configProvider != null
            && !string.Equals(configProvider, stored.Provider, StringComparison.OrdinalIgnoreCase))
        {
            endpointRaw = null;
        }
        else
        {
            endpointRaw = stored.Endpoint;
        }

        string provider = CloudProfiles.NormalizeProvider(providerRaw, endpointRaw);
        Uri endpoint = CloudProfiles.ResolveEndpoint(provider, endpointRaw);
        string model = configModel ?? stored.Model?.Trim() ?? string.Empty;
        bool hasKey = ReadKey(endpoint) != null;
        return new CloudSettings(provider, endpoint.ToString(), model, hasKey);
    }

    public CloudSettings Save(string provider, string? endpoint, string model)
    {
        string normalizedProvider = CloudProfiles.NormalizeProvider(provider, endpoint);
        Uri resolved = CloudProfiles.ResolveEndpoint(normalizedProvider, endpoint);
        string normalizedModel = CloudProfiles.NormalizeModel(model);

        var stored = new StoredCloud
        {
            Provider = normalizedProvider,
            Endpoint = resolved.ToString(),
            Model = normalizedModel
        };
        CloudSettings settings = ResolveSettings(stored);
        WriteFile(stored);
        return settings;
    }

    public void SaveKey(string provider, string? endpoint, string apiKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        string key = apiKey.Trim();
        if (key.Length > 512 || key.Any(char.IsControl))
            throw new InvalidOperationException("Некорректный ключ API.");
        string normalizedProvider = CloudProfiles.NormalizeProvider(provider, endpoint);
        Uri resolved = CloudProfiles.ResolveEndpoint(normalizedProvider, endpoint);
        _secrets.Write(CloudProfiles.SecretTarget(resolved), key);
    }

    public void ClearKey(string provider, string? endpoint)
    {
        string normalizedProvider = CloudProfiles.NormalizeProvider(provider, endpoint);
        Uri resolved = CloudProfiles.ResolveEndpoint(normalizedProvider, endpoint);
        _secrets.Delete(CloudProfiles.SecretTarget(resolved));
    }

    public IBrain CreateBrain()
    {
        CloudSettings settings = Load();
        if (string.IsNullOrWhiteSpace(settings.Model))
            throw new InvalidOperationException("Не задана настройка Brain:Cloud:Model.");

        Uri endpoint = new(settings.Endpoint);
        string key = ReadKey(endpoint)
            ?? throw new InvalidOperationException(
                "Ключ API не найден. Добавьте его в настройках Desktop или командой anya-assistant cloud set-key <ключ>.");

        Dictionary<string, string>? headers = null;
        if (settings.Provider == CloudProfiles.OpenRouter)
        {
            headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["X-Title"] = Setting("Brain:Cloud:Title") ?? "Anya Assistant"
            };
            string? referer = Setting("Brain:Cloud:Referer");
            if (referer != null)
                headers["HTTP-Referer"] = referer;
        }

        return new CloudOpenAiCompatibleBrain(
            _httpClient, endpoint, settings.Model, key, headers);
    }

    private string? ReadKey(Uri endpoint)
    {
        string target = CloudProfiles.SecretTarget(endpoint);
        string? stored = _secrets.Read(target);
        return string.IsNullOrWhiteSpace(stored)
            ? Environment.GetEnvironmentVariable("ANYA_Brain__Cloud__ApiKey")
            : stored;
    }

    private string? Setting(string key)
    {
        string? value = _configuration[key]?.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private StoredCloud ReadFile()
    {
        try
        {
            if (!File.Exists(_filePath)) return new StoredCloud();
            return JsonSerializer.Deserialize<StoredCloud>(File.ReadAllText(_filePath), FileJson)
                ?? new StoredCloud();
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            return new StoredCloud();
        }
    }

    private void WriteFile(StoredCloud stored)
    {
        string directory = Path.GetDirectoryName(_filePath)!;
        Directory.CreateDirectory(directory);
        string temp = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(stored, FileJson));
            File.Move(temp, _filePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private sealed class StoredCloud
    {
        public string? Provider { get; set; }
        public string? Endpoint { get; set; }
        public string? Model { get; set; }
    }
}
