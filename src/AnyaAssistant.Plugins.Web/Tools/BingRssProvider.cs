using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace AnyaAssistant.Plugins.Web.Tools;

/// <summary>
/// Резервный провайдер поиска через Bing RSS. Endpoint <c>format=rss</c> недокументирован
/// и может вернуть HTML или captcha, поэтому ошибки разбора сообщаются явно с советом
/// настроить SearXNG. Основным провайдером должен быть SearXNG (WebSearch:Endpoint).
/// </summary>
public sealed class BingRssProvider : IWebSearchProvider, ISearchRequestDescriber
{
    private static readonly Uri DefaultEndpoint = new("https://www.bing.com/search");
    private readonly WebFetchTool _fetch;
    private readonly Uri _endpoint;

    public BingRssProvider(WebFetchTool fetch) : this(fetch, null)
    {
    }

    /// <summary>
    /// Позволяет переопределить endpoint (например, для тестов с поддельным HttpClient).
    /// </summary>
    public BingRssProvider(WebFetchTool fetch, Uri? searchEndpoint)
    {
        _fetch = fetch ?? throw new ArgumentNullException(nameof(fetch));
        _endpoint = ValidateEndpoint(searchEndpoint ?? DefaultEndpoint);
    }

    private static Uri ValidateEndpoint(Uri endpoint)
    {
        if (!endpoint.IsAbsoluteUri || endpoint.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException("Адрес Bing должен быть абсолютным HTTPS-адресом.", nameof(endpoint));

        if (!string.IsNullOrEmpty(endpoint.UserInfo))
            throw new ArgumentException("Адрес Bing не должен содержать учётные данные.", nameof(endpoint));

        if (!string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment))
            throw new ArgumentException("Адрес Bing не должен содержать запрос или фрагмент.", nameof(endpoint));

        return endpoint;
    }

    public Uri DescribeRequestUri(string query, int maxResults)
    {
        if (string.IsNullOrWhiteSpace(query))
            throw new ArgumentException("Введите поисковый запрос.", nameof(query));

        return BuildRequestUri(query);
    }

    private Uri BuildRequestUri(string query) =>
        new UriBuilder(_endpoint)
        {
            Query = "format=rss&q=" + Uri.EscapeDataString(query)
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

        var requestUri = BuildRequestUri(query);

        string body;
        try
        {
            body = await _fetch.ExecuteAsync(
                JsonSerializer.Serialize(new { url = requestUri.AbsoluteUri }),
                cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidDataException)
        {
            throw new InvalidOperationException(
                "Не удалось получить результаты поиска Bing. Проверьте подключение к сети или настройте SearXNG через WebSearch:Endpoint.",
                exception);
        }

        EnsureLooksLikeXml(body);

        XDocument feed;
        try
        {
            using var reader = XmlReader.Create(new StringReader(body), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 1_048_576
            });
            feed = XDocument.Load(reader);
        }
        catch (XmlException exception)
        {
            throw new InvalidOperationException(
                "Bing вернул ответ, который не удалось разобрать как RSS/XML (возможно, HTML или проверка captcha). Настройте SearXNG через WebSearch:Endpoint.",
                exception);
        }

        var rootName = feed.Root?.Name.LocalName;
        if (rootName is not ("rss" or "feed"))
        {
            if (rootName is "html" or "head" or "body" or "script" or "title" or "meta")
            {
                throw new InvalidOperationException(
                    "Bing вернул HTML вместо RSS (возможно, проверка captcha). Настройте SearXNG через WebSearch:Endpoint.");
            }

            throw new InvalidOperationException(
                "Bing вернул не RSS-канал. Поиск через Bing RSS недокументирован; настройте SearXNG через WebSearch:Endpoint.");
        }

        var items = rootName == "rss"
            ? feed.Descendants("item")
            : feed.Descendants("entry");

        return items.Take(maxResults)
            .Select(item => new WebSearchResult(
                item.Element("title")?.Value ?? "",
                ReadLink(item),
                item.Element("description")?.Value ?? item.Element("summary")?.Value ?? ""))
            .ToArray();
    }

    private static string ReadLink(XElement item) =>
        item.Element("link")?.Value
        ?? item.Elements("link").Select(link => link.Attribute("href")?.Value).FirstOrDefault(value => value is not null)
        ?? "";

    private static void EnsureLooksLikeXml(string body)
    {
        var trimmed = body.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        if (trimmed.Length == 0 || trimmed[0] != '<')
        {
            throw new InvalidOperationException(
                "Bing вернул не XML, а другой ответ (возможно, HTML или проверка captcha). Настройте SearXNG через WebSearch:Endpoint.");
        }

        if (trimmed.StartsWith("<html", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("<!doctype html", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Bing вернул HTML вместо RSS (возможно, проверка captcha). Настройте SearXNG через WebSearch:Endpoint.");
        }
    }
}
