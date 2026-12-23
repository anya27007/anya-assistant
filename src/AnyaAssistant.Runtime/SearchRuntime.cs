// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Plugins;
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
    private readonly object _sync = new();
    private IWebSearchProvider? _provider;
    private string? _providerKey;
    private readonly Lazy<PluginLoader>? _plugins;
    private readonly bool _preferSavedSearch;
    private readonly string? _fixedProvider;
    private readonly string? _fixedEndpoint;
    private readonly bool? _fixedAllowHttp;

    public SearchRuntime(
        string dataDirectory,
        IConfiguration configuration,
        HttpClient httpClient, Lazy<PluginLoader>? plugins = null, bool preferSavedSearch = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(httpClient);
        _filePath = Path.Combine(dataDirectory, "search.json");
        _configuration = configuration;
        _httpClient = httpClient;
        _plugins = plugins;
        _preferSavedSearch = preferSavedSearch;
        if (preferSavedSearch)
        {
            // Desktop сохраняет выбор поверх appsettings, но не подменяет явные ANYA_*.
            static string? Override(string key) =>
                Environment.GetEnvironmentVariable($"ANYA_WebSearch__{key}")?.Trim() is { Length: > 0 } value ? value : null;
            _fixedProvider = Override("Provider");
            _fixedEndpoint = Override("Endpoint");
            _fixedAllowHttp = bool.TryParse(Override("AllowInsecureHttp"), out bool allow) ? allow : null;
        }
    }

    public bool ProviderLocked => _fixedProvider != null;
    public bool EndpointLocked => _fixedEndpoint != null;
    public bool? ForcedAllowInsecureHttp => _fixedAllowHttp;

    public IReadOnlyList<string> AvailableProviders =>
        [.. InstalledProviders(), .. _plugins?.Value.ProviderNames<ISearchPlugin>() ?? []];

    private IReadOnlyList<string> InstalledProviders()
    {
        return _plugins?.Value.SearchFactory == null ? [] : SearchProviders.All;
    }

    private string ValidateProvider(string? name)
    {
        string id = SearchProviders.NormalizeProvider(name);
        if (SearchProviders.All.Contains(id) && InstalledProviders().Count == 0)
            throw new InvalidOperationException("Плагин веб-поиска отсутствует или отключён.");
        if (!SearchProviders.All.Contains(id))
            _ = Plugin(id);
        return id;
    }

    private ISearchPlugin Plugin(string id) =>
        _plugins?.Value.ResolveProvider<ISearchPlugin>(id)
        ?? throw new InvalidOperationException($"Провайдер {id} недоступен.");

    public SearchSettings Load()
    {
        StoredSearch stored = ReadFile();
        bool saved = PreferStored(stored);
        string? configuredProvider = Setting("WebSearch:Provider");
        bool allowInsecureHttp = CurrentAllowInsecureHttp(stored);
        string provider = ValidateProvider(_fixedProvider ?? (saved ? stored.Provider : configuredProvider ?? stored.Provider));
        if (!SearchProviders.NeedsEndpoint(provider))
            return new SearchSettings(provider, string.Empty, allowInsecureHttp);

        bool useStored = (saved || configuredProvider == null)
            && string.Equals(stored.Provider, provider, StringComparison.OrdinalIgnoreCase);
        string? endpointSource = _fixedEndpoint ?? (useStored ? stored.Endpoint : Setting("WebSearch:Endpoint"));
        string endpoint = SearchProviders.NormalizeEndpoint(endpointSource, allowInsecureHttp, provider == SearchProviders.Custom);
        return new SearchSettings(provider, endpoint, allowInsecureHttp);
    }

    public SearchSettings Save(string provider, string? endpoint, bool? allowInsecureHttp = null)
    {
        string normalizedProvider = ValidateProvider(provider);
        if (_fixedProvider != null && !string.Equals(normalizedProvider, _fixedProvider, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Поисковик задан переменной ANYA_WebSearch__Provider.");
        if (_fixedAllowHttp != null && allowInsecureHttp != null && _fixedAllowHttp != allowInsecureHttp)
            throw new InvalidOperationException("Режим HTTP задан переменной ANYA_WebSearch__AllowInsecureHttp.");
        StoredSearch stored = ReadFile();
        bool allowInsecure = allowInsecureHttp ?? CurrentAllowInsecureHttp(stored);
        string normalizedEndpoint = SearchProviders.NeedsEndpoint(normalizedProvider)
            ? SearchProviders.NormalizeEndpoint(endpoint ?? _fixedEndpoint, allowInsecure, normalizedProvider == SearchProviders.Custom)
            : string.Empty;
        if (_fixedEndpoint != null && normalizedEndpoint.Length != 0 &&
            normalizedEndpoint != SearchProviders.NormalizeEndpoint(_fixedEndpoint, allowInsecure, normalizedProvider == SearchProviders.Custom))
            throw new InvalidOperationException("Адрес задан переменной ANYA_WebSearch__Endpoint.");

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
            _provider = SearchProviders.All.Contains(settings.Provider)
                ? (_plugins?.Value.SearchFactory ?? throw new InvalidOperationException("Плагин веб-поиска не установлен."))
                    .Create(settings.Provider, _httpClient, settings.Endpoint, settings.AllowInsecureHttp)
                : Plugin(settings.Provider);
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

    private bool PreferStored(StoredSearch stored) =>
        _preferSavedSearch && !string.IsNullOrWhiteSpace(stored.Provider);

    private bool CurrentAllowInsecureHttp(StoredSearch stored)
    {
        if (_fixedAllowHttp is bool allow) return allow;
        if (PreferStored(stored)) return stored.AllowInsecureHttp;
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
