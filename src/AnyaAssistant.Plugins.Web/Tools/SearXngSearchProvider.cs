using System.Text.Json;

namespace AnyaAssistant.Plugins.Web.Tools;

public sealed class SearXngSearchProvider : IWebSearchProvider
{
    private readonly HttpClient _httpClient;
    private readonly Uri _searchEndpoint;

    public SearXngSearchProvider(HttpClient httpClient, Uri searchEndpoint)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _searchEndpoint = searchEndpoint ?? throw new ArgumentNullException(nameof(searchEndpoint));

        if (!_searchEndpoint.IsAbsoluteUri ||
            (_searchEndpoint.Scheme != Uri.UriSchemeHttps && _searchEndpoint.Scheme != Uri.UriSchemeHttp))
        {
            throw new ArgumentException("The SearXNG endpoint must be an absolute HTTP or HTTPS URI.", nameof(searchEndpoint));
        }
    }

    public async Task<IReadOnlyList<WebSearchResult>> SearchAsync(
        string query,
        int maxResults,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
            throw new ArgumentException("Search query cannot be empty.", nameof(query));
        if (maxResults is < 1 or > 10)
            throw new ArgumentOutOfRangeException(nameof(maxResults));

        var builder = new UriBuilder(new Uri(_searchEndpoint, "search"))
        {
            Query = $"q={Uri.EscapeDataString(query)}&format=json"
        };

        using var response = await _httpClient.GetAsync(builder.Uri, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        if (!document.RootElement.TryGetProperty("results", out var results) ||
            results.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("The search provider returned an unexpected response.");
        }

        var output = new List<WebSearchResult>();
        foreach (var item in results.EnumerateArray())
        {
            if (output.Count >= maxResults)
                break;

            var title = ReadString(item, "title");
            var url = ReadString(item, "url");
            var snippet = ReadString(item, "content");

            if (Uri.TryCreate(url, UriKind.Absolute, out var resultUri) &&
                (resultUri.Scheme == Uri.UriSchemeHttps || resultUri.Scheme == Uri.UriSchemeHttp))
            {
                output.Add(new WebSearchResult(title, resultUri.ToString(), snippet));
            }
        }

        return output;
    }

    private static string ReadString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
