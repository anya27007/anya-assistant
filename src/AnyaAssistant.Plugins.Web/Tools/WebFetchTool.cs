using AngleSharp.Dom;
using System.Net;
using System.Net.Sockets;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Plugins.Web.Tools;

public sealed class WebFetchTool : WebToolBase, IPreparedConfirmation, IRiskEvaluator
{
    private const int MaxResponseBytes = 1_048_576;
    private readonly HttpClient _httpClient;

    /// <summary>
    /// Создаёт инструмент с безопасным HttpClient (без редиректов, с проверкой адреса при подключении).
    /// </summary>
    public WebFetchTool() : this(SafeHttpClientFactory.CreateForFetch())
    {
    }

    /// <summary>
    /// Принимает готовый клиент. Для продакшена используйте <see cref="SafeHttpClientFactory.CreateForFetch"/>.
    /// Если клиент сам следует редиректам, инструмент это обнаружит и отклонит ответ.
    /// </summary>
    public WebFetchTool(HttpClient httpClient)
        : base(
            AnyaAssistant.Abstractions.Tools.ToolNames.WebFetch,
            "Fetch a public HTTPS page and return its text content (maximum 1 MiB).",
            RiskLevel.Moderate,
            """{"type":"object","properties":{"url":{"type":"string","maxLength":2048}},"required":["url"],"additionalProperties":false}""")
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    /// <summary>
    /// Риск конкретного вызова: URL с непустым query string уходит на удалённый узел
    /// вместе с параметрами, поэтому требует подтверждения. Без query — Moderate (авто).
    /// Интеграция должна передавать это значение в PermissionService вместо <see cref="WebToolBase.RiskLevel"/>.
    /// </summary>
    public RiskLevel EffectiveRiskFor(string arguments) =>
        RequiresConfirmationForQuery(arguments) ? RiskLevel.Dangerous : RiskLevel.Moderate;

    /// <summary>True, если в URL есть непустая строка запроса.</summary>
    public bool RequiresConfirmationForQuery(string arguments)
    {
        using var document = ParseArguments(arguments);
        var uri = ParseTargetUri(GetRequiredString(document.RootElement, "url", 2048));
        return !string.IsNullOrEmpty(uri.Query.TrimStart('?'));
    }

    public string DescribeAction(string arguments) => PrepareAction(arguments).Prompt;

    public PreparedConfirmationAction PrepareAction(string arguments)
    {
        using var document = ParseArguments(arguments);
        var uri = ParseTargetUri(GetRequiredString(document.RootElement, "url", 2048));
        var url = uri.AbsoluteUri;
        var hasQuery = !string.IsNullOrEmpty(uri.Query.TrimStart('?'));

        // Только описание: никаких DNS-запросов и HTTP-вызовов на этом шаге.
        // Показываем полный URL вместе со строкой запроса, чтобы пользователь видел,
        // какие именно параметры покинут устройство.
        return new PreparedConfirmationAction(
            hasQuery
                ? $"Загрузить страницу из интернета?\nПолный адрес: {url}\n\nЗапрос уйдёт на этот адрес вместе с параметрами строки запроса."
                : $"Загрузить страницу из интернета?\nПолный адрес: {url}",
            cancellationToken => FetchAsync(uri, cancellationToken));
    }

    public override Task<string> ExecuteAsync(
        string arguments,
        CancellationToken cancellationToken = default) =>
        PrepareAction(arguments).ExecuteAsync(cancellationToken);

    private static Uri ParseTargetUri(string rawUrl)
    {
        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            uri.Port != 443)
        {
            throw new ArgumentException("Разрешены только общедоступные HTTPS-адреса со стандартным портом.");
        }

        return uri;
    }

    private async Task<string> FetchAsync(Uri uri, CancellationToken cancellationToken)
    {
        await EnsurePublicHostAsync(uri.IdnHost, cancellationToken);

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if ((int)response.StatusCode is >= 300 and < 400)
            throw new HttpRequestException("Инструмент не переходит по перенаправлениям.");

        // Клиент мог пройти редирект сам. Тогда адрес ответа не совпадает с запрошенным.
        var finalUri = response.RequestMessage?.RequestUri;
        if (finalUri is not null && finalUri != uri)
            throw new HttpRequestException("Клиент HTTP перешёл по перенаправлению. Отключите автоматические перенаправления.");

        response.EnsureSuccessStatusCode();

        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType is not null &&
            !mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase) &&
            mediaType != "application/json" &&
            mediaType != "application/xml" &&
            mediaType != "application/rss+xml" &&
            mediaType != "application/xhtml+xml")
        {
            throw new InvalidDataException("Текстовый формат ответа не поддерживается.");
        }

        if (response.Content.Headers.ContentLength is > MaxResponseBytes)
            throw new InvalidDataException("Размер ответа превышает 1 МиБ.");

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];

        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0)
                break;

            if (buffer.Length + read > MaxResponseBytes)
                throw new InvalidDataException("Размер ответа превышает 1 МиБ.");

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        var charset = response.Content.Headers.ContentType?.CharSet;
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        var encoding = TryGetEncoding(charset);
        var body = encoding.GetString(buffer.ToArray());
        if (mediaType?.ToLowerInvariant() is not ("text/html" or "application/xhtml+xml")) return body;
        using var page = new AngleSharp.Html.Parser.HtmlParser().ParseDocument(body);
        foreach (var node in page.QuerySelectorAll("script,style,noscript,template,iframe,svg,[hidden]"))
            node.Remove();
        foreach (var node in page.QuerySelectorAll("p,br,li,div,h1,h2,h3,tr"))
            node.After(page.CreateTextNode(" "));
        return System.Text.RegularExpressions.Regex.Replace(page.Body?.TextContent ?? "", @"\s+", " ").Trim();
    }

    internal static async Task EnsurePublicHostAsync(string host, CancellationToken cancellationToken)
    {
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Локальные и внутренние имена узлов запрещены.");
        }

        if (IPAddress.TryParse(host, out var literal))
        {
            if (!PublicAddressPolicy.IsPublic(literal))
                throw new ArgumentException("Частные и зарезервированные адреса запрещены.");
            return;
        }

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
        }
        catch (SocketException exception)
        {
            throw new HttpRequestException("Не удалось определить адрес узла.", exception);
        }

        if (addresses.Length == 0 || addresses.Any(address => !PublicAddressPolicy.IsPublic(address)))
            throw new ArgumentException("Имя узла указывает на частный или зарезервированный адрес.");
    }

    private static System.Text.Encoding TryGetEncoding(string? charset)
    {
        if (string.IsNullOrWhiteSpace(charset))
            return System.Text.Encoding.UTF8;

        try
        {
            return System.Text.Encoding.GetEncoding(charset.Trim('"'));
        }
        catch (ArgumentException)
        {
            return System.Text.Encoding.UTF8;
        }
    }
}
