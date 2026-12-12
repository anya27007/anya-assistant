using System.Net;
using System.Net.Sockets;
using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Plugins.Web.Tools;

public sealed class WebFetchTool : WebToolBase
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
            "web.fetch",
            "Fetch a public HTTPS page and return its text content (maximum 1 MiB).",
            RiskLevel.Dangerous,
            """{"type":"object","properties":{"url":{"type":"string","maxLength":2048}},"required":["url"],"additionalProperties":false}""")
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    public override async Task<string> ExecuteAsync(
        string arguments,
        CancellationToken cancellationToken = default)
    {
        using var document = ParseArguments(arguments);
        var rawUrl = GetRequiredString(document.RootElement, "url", 2048);

        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            uri.Port != 443)
        {
            throw new ArgumentException("Only public HTTPS URLs on the standard port are allowed.");
        }

        await EnsurePublicHostAsync(uri.Host, cancellationToken);

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if ((int)response.StatusCode is >= 300 and < 400)
            throw new HttpRequestException("Redirect responses are not followed by this tool.");

        // Клиент мог пройти редирект сам. Тогда адрес ответа не совпадает с запрошенным.
        var finalUri = response.RequestMessage?.RequestUri;
        if (finalUri is not null && finalUri != uri)
            throw new HttpRequestException("The HttpClient followed a redirect. Automatic redirects must be disabled.");

        response.EnsureSuccessStatusCode();

        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType is not null &&
            !mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase) &&
            mediaType != "application/json" &&
            mediaType != "application/xml" &&
            mediaType != "application/xhtml+xml")
        {
            throw new InvalidDataException("The response is not a supported text content type.");
        }

        if (response.Content.Headers.ContentLength is > MaxResponseBytes)
            throw new InvalidDataException("The response exceeds the 1 MiB limit.");

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];

        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0)
                break;

            if (buffer.Length + read > MaxResponseBytes)
                throw new InvalidDataException("The response exceeds the 1 MiB limit.");

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        var charset = response.Content.Headers.ContentType?.CharSet;
        var encoding = TryGetEncoding(charset);
        return encoding.GetString(buffer.ToArray());
    }

    private static async Task EnsurePublicHostAsync(string host, CancellationToken cancellationToken)
    {
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Local and internal hostnames are not allowed.");
        }

        if (IPAddress.TryParse(host, out var literal))
        {
            if (!PublicAddressPolicy.IsPublic(literal))
                throw new ArgumentException("Private or reserved IP addresses are not allowed.");
            return;
        }

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
        }
        catch (SocketException exception)
        {
            throw new HttpRequestException("The host could not be resolved.", exception);
        }

        if (addresses.Length == 0 || addresses.Any(address => !PublicAddressPolicy.IsPublic(address)))
            throw new ArgumentException("The host resolves to a private or reserved IP address.");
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
