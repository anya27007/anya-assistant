using System.Net.Http;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace AnyaAssistant.Plugins.Web.Tools;

/// <summary>
/// Резервный провайдер поиска через Bing RSS. Использует обычный HttpClient, потому что
/// поисковый запрос идёт на фиксированный HTTPS-эндпоинт Bing, а не на произвольный URL.
/// </summary>
public sealed class BingRssProvider : IWebSearchProvider, ISearchRequestDescriber
{
    private static readonly Uri DefaultEndpoint = new("https://www.bing.com/search");
    private const int MaxResponseBytes = 1_048_576;
    private readonly HttpClient _httpClient;
    private readonly Uri _endpoint;

    public BingRssProvider(HttpClient httpClient) : this(httpClient, null)
    {
    }

    public BingRssProvider(HttpClient httpClient, Uri? searchEndpoint)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _endpoint = ValidateEndpoint(searchEndpoint ?? DefaultEndpoint);
    }

    private static Uri ValidateEndpoint(Uri endpoint)
    {
        if (!endpoint.IsAbsoluteUri || endpoint.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException("Адрес Bing должен быть абсолютным HTTPS-адресом.", nameof(endpoint));

        if (!string.IsNullOrEmpty(endpoint.UserInfo))
            throw new ArgumentException("Адрес Bing не должен содержать учётные данные.", nameof(endpoint));

        if (!string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment))
            throw new ArgumentException("Адрес Bing не должен содержать параметры или фрагмент.", nameof(endpoint));

        return endpoint;
    }

    public Uri DescribeRequestUri(string query, int maxResults)
    {
        if (string.IsNullOrWhiteSpace(query))
            throw new ArgumentException("Пустой поисковый запрос.", nameof(query));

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
            throw new ArgumentException("Пустой поисковый запрос.", nameof(query));
        if (maxResults is < 1 or > 10)
            throw new ArgumentOutOfRangeException(nameof(maxResults));

        var requestUri = BuildRequestUri(query);

        string body;
        try
        {
            body = await FetchAsync(requestUri, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidDataException ||
            (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new InvalidOperationException(
                "Не удалось получить результаты поиска Bing. Проверьте подключение к сети или выберите SearXNG в настройках поиска.",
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
                MaxCharactersInDocument = MaxResponseBytes
            });
            feed = XDocument.Load(reader);
        }
        catch (XmlException exception)
        {
            throw new InvalidOperationException(
                "Bing вернул ответ, который не удалось разобрать как RSS/XML (возможно, HTML или проверка captcha). Попробуйте SearXNG в настройках поиска.",
                exception);
        }

        var rootName = feed.Root?.Name.LocalName;
        if (rootName is not ("rss" or "feed"))
        {
            if (rootName is "html" or "head" or "body" or "script" or "title" or "meta")
            {
                throw new InvalidOperationException(
                    "Bing вернул HTML вместо RSS (возможно, проверка captcha). Попробуйте SearXNG в настройках поиска.");
            }

            throw new InvalidOperationException(
                "Bing вернул не RSS-документ. Поиск через Bing RSS нестабилен; попробуйте SearXNG в настройках поиска.");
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

    private async Task<string> FetchAsync(Uri requestUri, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        request.Headers.TryAddWithoutValidation(
            "Accept", "application/rss+xml, application/xml, text/xml, text/html;q=0.8, */*;q=0.1");
        request.Headers.TryAddWithoutValidation("User-Agent", "AnyaAssistant/0.5");

        using var response = await _httpClient.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        if ((int)response.StatusCode is >= 300 and < 400)
            throw new HttpRequestException("Сервер вернул перенаправление вместо RSS.");

        var finalUri = response.RequestMessage?.RequestUri;
        if (finalUri is not null && finalUri != requestUri)
            throw new HttpRequestException("Запрос HTTP был перенаправлен. Перенаправления запрещены.");

        response.EnsureSuccessStatusCode();

        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType is not null &&
            !mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase) &&
            mediaType != "application/json" &&
            mediaType != "application/xml" &&
            mediaType != "application/rss+xml" &&
            mediaType != "application/xhtml+xml")
        {
            throw new InvalidDataException("Получен ответ, не являющийся текстовым документом.");
        }

        if (response.Content.Headers.ContentLength is > MaxResponseBytes)
            throw new InvalidDataException("Ответ сервера больше 1 МиБ.");

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        while (true)
        {
            int read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0) break;
            if (buffer.Length + read > MaxResponseBytes)
                throw new InvalidDataException("Ответ сервера больше 1 МиБ.");
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        string? charset = response.Content.Headers.ContentType?.CharSet;
        Encoding encoding = Encoding.UTF8;
        if (!string.IsNullOrWhiteSpace(charset))
        {
            try { encoding = Encoding.GetEncoding(charset.Trim('"')); }
            catch (ArgumentException) { encoding = Encoding.UTF8; }
        }
        return encoding.GetString(buffer.ToArray());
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
                "Bing вернул не XML, а обычный текст (возможно, HTML или проверка captcha). Попробуйте SearXNG в настройках поиска.");
        }

        if (trimmed.StartsWith("<html", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("<!doctype html", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Bing вернул HTML вместо RSS (возможно, проверка captcha). Попробуйте SearXNG в настройках поиска.");
        }
    }
}
