using System.Text.Json;

namespace AnyaAssistant.Plugins.Web.Tools;

public sealed class SearXngSearchProvider : IWebSearchProvider, ISearchRequestDescriber
{
    private readonly HttpClient _httpClient;
    private readonly Uri _searchEndpoint;
    private readonly bool _exactEndpoint;

    /// <summary>
    /// Endpoint — доверенная конфигурация хоста. Модель и пользовательский ввод его менять не могут.
    /// HTTP допускается только для localhost или при allowInsecureHttp = true.
    /// </summary>
    public SearXngSearchProvider(HttpClient httpClient, Uri searchEndpoint, bool allowInsecureHttp = false, bool exactEndpoint = false)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        ArgumentNullException.ThrowIfNull(searchEndpoint);

        var validated = ValidateEndpoint(searchEndpoint, allowInsecureHttp);
        _exactEndpoint = exactEndpoint;
        _searchEndpoint = exactEndpoint ? searchEndpoint : new Uri(validated, "search");
    }

    private static Uri ValidateEndpoint(Uri endpoint, bool allowInsecureHttp)
    {
        if (!endpoint.IsAbsoluteUri ||
            (endpoint.Scheme != Uri.UriSchemeHttps && endpoint.Scheme != Uri.UriSchemeHttp))
        {
            throw new ArgumentException("Укажите абсолютный HTTP- или HTTPS-адрес SearXNG.", nameof(endpoint));
        }

        if (!string.IsNullOrEmpty(endpoint.UserInfo))
        {
            throw new ArgumentException("Адрес SearXNG не должен содержать учётные данные.", nameof(endpoint));
        }

        if (!string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment))
        {
            throw new ArgumentException("Адрес SearXNG не должен содержать запрос или фрагмент.", nameof(endpoint));
        }

        if (endpoint.Scheme == Uri.UriSchemeHttp && !allowInsecureHttp && !endpoint.IsLoopback)
        {
            throw new ArgumentException(
                "Plain HTTP is allowed only for localhost. Use HTTPS or set allowInsecureHttp explicitly.",
                nameof(endpoint));
        }

        // Без завершающего «/» относительный путь «search» заменит последний сегмент адреса.
        var path = endpoint.AbsolutePath.EndsWith('/') ? endpoint.AbsolutePath : endpoint.AbsolutePath + "/";

        return new UriBuilder(endpoint) { Path = path }.Uri;
    }

    public Uri DescribeRequestUri(string query, int maxResults)
    {
        if (string.IsNullOrWhiteSpace(query))
            throw new ArgumentException("Введите поисковый запрос.", nameof(query));

        return BuildRequestUri(query, maxResults);
    }

    private Uri BuildRequestUri(string query, int maxResults) =>
        new UriBuilder(_searchEndpoint)
        {
            Query = $"q={Uri.EscapeDataString(query)}&" + (_exactEndpoint ? $"limit={maxResults}" : "format=json")
        }.Uri;

    public async Task<IReadOnlyList<WebSearchResult>> SearchAsync(
        string query,
        int maxResults,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
            throw new ArgumentException("Введите поисковый запрос.", nameof(query));
        if (maxResults is < 1 or > 10)
            throw new ArgumentOutOfRangeException(nameof(maxResults));

        var requestUri = BuildRequestUri(query, maxResults);

        using var response = await _httpClient.GetAsync(requestUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Поисковый сервис SearXNG ответил с ошибкой {(int)response.StatusCode}. Проверьте адрес WebSearch:Endpoint.");
        }

        await response.Content.LoadIntoBufferAsync(1_048_576, cancellationToken);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                "Поисковый сервис SearXNG вернул некорректный JSON. Проверьте настройки WebSearch:Endpoint.",
                exception);
        }

        using (document)
        {
            var results = document.RootElement;
            if (results.ValueKind == JsonValueKind.Object)
                results = results.TryGetProperty("results", out var items) ? items : default;
            if (results.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException("Поисковый сервис вернул неожиданный ответ.");
            }

            var output = new List<WebSearchResult>();
            foreach (var item in results.EnumerateArray())
            {
                if (output.Count >= maxResults)
                    break;

                if (item.ValueKind != JsonValueKind.Object) continue;
                var title = ReadString(item, "title");
                var url = ReadString(item, "url");
                var snippet = ReadString(item, "content");
                if (snippet.Length == 0) snippet = ReadString(item, "snippet");

                if (Uri.TryCreate(url, UriKind.Absolute, out var resultUri) &&
                    (resultUri.Scheme == Uri.UriSchemeHttps || resultUri.Scheme == Uri.UriSchemeHttp))
                {
                    output.Add(new WebSearchResult(title, resultUri.ToString(), snippet));
                }
            }

            return output;
        }
    }

    private static string ReadString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
