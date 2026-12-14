// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Plugins.Web.Tools;

using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Runtime;

/// <summary>
/// Хранит выбор провайдера поиска в search.json и создаёт нужный IWebSearchProvider по требованию.
/// Позволяет менять провайдера без перезапуска приложения.
/// </summary>
public sealed class SearchRuntime : ISearchRuntime, IWebSearchProvider, ISearchRequestDescriber
{
    private static readonly JsonSerializerOptions FileJson = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _filePath;
    private readonly IConfiguration _configuration;
    private readonly HttpClient _httpClient;
    private readonly WebFetchTool _fetchTool;
    private readonly object _sync = new();
    private IWebSearchProvider? _provider;
    private string? _providerKey;

    public SearchRuntime(
        string dataDirectory,
        IConfiguration configuration,
        HttpClient httpClient,
        WebFetchTool fetchTool)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(fetchTool);
        _filePath = Path.Combine(dataDirectory, "search.json");
        _configuration = configuration;
        _httpClient = httpClient;
        _fetchTool = fetchTool;
    }

    public IReadOnlyList<string> AvailableProviders => SearchProviders.All;

    public SearchSettings Load()
    {
        StoredSearch stored = ReadFile();
        string? configuredProvider = Setting("WebSearch:Provider");
        string? configuredEndpoint = Setting("WebSearch:Endpoint");
        bool configuredInsecure = bool.TryParse(Setting("WebSearch:AllowInsecureHttp"), out bool allowed) && allowed;
        bool allowInsecureHttp = configuredInsecure || stored.AllowInsecureHttp;

        string provider = SearchProviders.NormalizeProvider(configuredProvider ?? stored.Provider);
        if (!SearchProviders.NeedsEndpoint(provider))
            return new SearchSettings(provider, string.Empty, allowInsecureHttp);

        string? endpointSource;
        if (configuredProvider is not null)
        {
            endpointSource = configuredEndpoint;
        }
        else
        {
            endpointSource = stored.Endpoint;
        }
        string endpoint = SearchProviders.NormalizeEndpoint(endpointSource, allowInsecureHttp);
        return new SearchSettings(provider, endpoint, allowInsecureHttp);
    }

    public SearchSettings Save(string provider, string? endpoint, bool? allowInsecureHttp = null)
    {
        string normalizedProvider = SearchProviders.NormalizeProvider(provider);
        StoredSearch stored = ReadFile();
        bool allowInsecure = allowInsecureHttp ?? CurrentAllowInsecureHttp(stored);
        string normalizedEndpoint = SearchProviders.NeedsEndpoint(normalizedProvider)
            ? SearchProviders.NormalizeEndpoint(endpoint, allowInsecure)
            : string.Empty;

        WriteFile(new StoredSearch
        {
            Provider = normalizedProvider,
            Endpoint = normalizedEndpoint,
            AllowInsecureHttp = allowInsecure
        });
        Invalidate();
        return Load();
    }

    public async Task<IReadOnlyList<WebSearchResult>> SearchAsync(
        string query,
        int maxResults,
        CancellationToken cancellationToken = default)
    {
        IWebSearchProvider provider = ResolveProvider();
        return await provider.SearchAsync(query, maxResults, cancellationToken);
    }

    public Uri DescribeRequestUri(string query, int maxResults)
    {
        IWebSearchProvider provider = ResolveProvider();
        if (provider is ISearchRequestDescriber describer)
            return describer.DescribeRequestUri(query, maxResults);
        throw new InvalidOperationException("Выбранный провайдер поиска не поддерживает описание запроса.");
    }

    private IWebSearchProvider ResolveProvider()
    {
        SearchSettings settings = Load();
        string key = $"{settings.Provider}\n{settings.Endpoint}\n{settings.AllowInsecureHttp}";
        lock (_sync)
        {
            if (_provider is not null && _providerKey == key)
                return _provider;
            _provider = settings.Provider switch
            {
                SearchProviders.Bing => new BingRssProvider(_fetchTool),
                SearchProviders.SearXng => new SearXngSearchProvider(
                    _httpClient,
                    new Uri(settings.Endpoint),
                    settings.AllowInsecureHttp),
                _ => throw new InvalidOperationException(
                    $"Провайдер поиска не поддерживается: {settings.Provider}.")
            };
            _providerKey = key;
            return _provider;
        }
    }

    private void Invalidate()
    {
        lock (_sync)
        {
            _provider = null;
            _providerKey = null;
        }
    }

    private bool CurrentAllowInsecureHttp(StoredSearch stored)
    {
        if (bool.TryParse(Setting("WebSearch:AllowInsecureHttp"), out bool configured) && configured)
            return true;
        return stored.AllowInsecureHttp;
    }

    private string? Setting(string key)
    {
        string? value = _configuration[key]?.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private StoredSearch ReadFile()
    {
        try
        {
            if (!File.Exists(_filePath)) return new StoredSearch();
            return JsonSerializer.Deserialize<StoredSearch>(File.ReadAllText(_filePath), FileJson)
                ?? new StoredSearch();
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            return new StoredSearch();
        }
    }

    private void WriteFile(StoredSearch stored)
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

    private sealed class StoredSearch
    {
        public string? Provider { get; set; }
        public string? Endpoint { get; set; }
        public bool AllowInsecureHttp { get; set; }
    }
}
