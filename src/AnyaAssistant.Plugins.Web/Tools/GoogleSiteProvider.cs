using System.Text.Json;
using System.Web;

namespace AnyaAssistant.Plugins.Web.Tools;

/// <summary>Получает адреса от Google, не переходя на найденные сайты.</summary>
public sealed class GoogleSiteProvider : IWebSearchProvider, IDisposable
{
    private readonly HttpClient _client;
    public GoogleSiteProvider() : this(new HttpClient(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    })) { }
    internal GoogleSiteProvider(HttpClient client) => _client = client;

    public async Task<IReadOnlyList<WebSearchResult>> SearchAsync(string query, int maxResults,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        if (maxResults is < 1 or > 10) throw new ArgumentOutOfRangeException(nameof(maxResults));
        var encoded = Uri.EscapeDataString(query.Trim());
        var search = $"https://www.google.com/search?hl=ru&q={encoded}";
        var results = new List<WebSearchResult>();

        void Add(string? value)
        {
            if (value == null || results.Count >= maxResults || !OpenSiteTool.TryAddress(value, out var site)) return;
            if (site.Host is "consent.google.com" or "accounts.google.com" ||
                (site.Host is "google.com" or "www.google.com" && site.AbsolutePath is "/url" or "/search" or "/sorry" or "/sorry/index"))
                return;
            if (!results.Any(r => r.Url == site.AbsoluteUri))
                results.Add(new(site.IdnHost, site.AbsoluteUri, ""));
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
            // «Мне повезёт» возвращает первый результат в Location. Клиент не следует редиректам.
            using (var response = await _client.GetAsync($"https://www.google.com/search?btnI=1&hl=ru&q={encoded}", HttpCompletionOption.ResponseHeadersRead, token))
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
        if (results.Count < maxResults) results.Add(new("Google", search, ""));
        return results;
    }

    public void Dispose() => _client.Dispose();
}
