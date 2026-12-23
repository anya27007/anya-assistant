using System.Text.Json;
using System.Web;
using AngleSharp.Html.Parser;

namespace AnyaAssistant.Plugins.Web.Tools;

/// <summary>Получает адреса от Google, не переходя на найденные сайты.</summary>
public sealed class GoogleSiteProvider : IWebSearchProvider, ISearchRequestDescriber
{
    private readonly HttpClient _client;
    public GoogleSiteProvider(HttpClient client) => _client = client;

    public Uri DescribeRequestUri(string query, int maxResults) =>
        new($"https://www.google.com/search?hl=ru&q={Uri.EscapeDataString(query.Trim())}&num={maxResults}");

    public async Task<IReadOnlyList<WebSearchResult>> SearchAsync(string query, int maxResults,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        if (maxResults is < 1 or > 10) throw new ArgumentOutOfRangeException(nameof(maxResults));
        var encoded = Uri.EscapeDataString(query.Trim());
        var search = $"https://www.google.com/search?hl=ru&q={encoded}";
        var results = new List<WebSearchResult>();

        void Add(string? value, string? title = null, string? snippet = null)
        {
            if (value == null || results.Count >= maxResults || !OpenSiteTool.TryAddress(value, out var site)) return;
            if (site.Host is "consent.google.com" or "accounts.google.com" ||
                (site.Host is "google.com" or "www.google.com" && site.AbsolutePath is "/url" or "/search" or "/sorry" or "/sorry/index"))
                return;
            if (!results.Any(r => r.Url == site.AbsoluteUri))
                results.Add(new(string.IsNullOrWhiteSpace(title) ? site.IdnHost : title.Trim(), site.AbsoluteUri, snippet?.Trim() ?? ""));
        }

        async Task TryGoogleAsync(Func<CancellationToken, Task> request)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(6));
            try { await request(deadline.Token); }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { }
            catch (HttpRequestException) { }
            cancellationToken.ThrowIfCancellationRequested();
        }

        await TryGoogleAsync(async token =>
        {
            using (var response = await _client.GetAsync(DescribeRequestUri(query, maxResults), HttpCompletionOption.ResponseHeadersRead, token))
            {
                if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
                {
                    var target = new Uri(new Uri(search), location);
                    if (target.Host == "www.google.com" && target.AbsolutePath == "/url")
                    {
                        var args = HttpUtility.ParseQueryString(target.Query);
                        Add(args["q"] ?? args["url"]);
                    }
                    else Add(target.AbsoluteUri);
                }
                else if (response.IsSuccessStatusCode)
                {
                    await response.Content.LoadIntoBufferAsync(2_097_152, token);
                    using var page = new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync(token));
                    foreach (var link in page.QuerySelectorAll("a[href]"))
                    {
                        if (results.Count >= maxResults) break;
                        var href = link.GetAttribute("href");
                        if (!Uri.TryCreate(new Uri(search), href, out var target)) continue;
                        var redirect = target.Host == "www.google.com" && target.AbsolutePath == "/url";
                        var heading = link.QuerySelector("h3") ?? link.Closest("h3");
                        if (!redirect && heading == null) continue;
                        var args = HttpUtility.ParseQueryString(target.Query);
                        var snippet = link.Closest(".g, .MjjYud, .Gx5Zad")?.QuerySelector(".VwiC3b, .aCOpRe, .BNeawe.s3v9rd")?.TextContent;
                        Add(redirect ? args["q"] ?? args["url"] : target.AbsoluteUri,
                            heading?.TextContent ?? link.TextContent, snippet);
                    }
                }
            }
        });

        // Иногда Google отдаёт страницу вместо адреса. Используем только URL из подсказок.
        if (results.Count == 0) await TryGoogleAsync(async token =>
        {
            using var response = await _client.GetAsync(
                $"https://www.google.com/complete/search?client=chrome&hl=ru&gl=ru&q={encoded}",
                HttpCompletionOption.ResponseHeadersRead, token);
            if (response.IsSuccessStatusCode)
            {
                await response.Content.LoadIntoBufferAsync(131072, token);
                var json = await response.Content.ReadAsStringAsync(token);
                try
                {
                    using var doc = JsonDocument.Parse(json);
                    var root = doc.RootElement;
                    if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 1 &&
                        root[1].ValueKind == JsonValueKind.Array)
                        foreach (var item in root[1].EnumerateArray())
                            if (item.ValueKind == JsonValueKind.String) Add(item.GetString());
                }
                catch (JsonException) { /* Вместо подсказок Google может вернуть HTML. */ }
            }
        });

        // Если адрес определить нельзя, пользователь сам выберет сайт на странице поиска.
        if (results.Count == 0) results.Add(new("Открыть поиск Google", search, ""));
        return results;
    }
}
