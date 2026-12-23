using System.Web;
using AngleSharp.Html.Parser;

namespace AnyaAssistant.Plugins.Web.Tools;

public sealed class DuckDuckGoProvider(HttpClient client) : IWebSearchProvider, ISearchRequestDescriber
{
    public Uri DescribeRequestUri(string query, int maxResults)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        if (maxResults is < 1 or > 10) throw new ArgumentOutOfRangeException(nameof(maxResults));
        return new Uri($"https://html.duckduckgo.com/html/?q={Uri.EscapeDataString(query.Trim())}");
    }

    public async Task<IReadOnlyList<WebSearchResult>> SearchAsync(string query, int maxResults,
        CancellationToken cancellationToken = default)
    {
        var uri = DescribeRequestUri(query, maxResults);
        using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(2_097_152, cancellationToken);
        using var page = new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync(cancellationToken));
        var results = new List<WebSearchResult>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in page.QuerySelectorAll(".result:not(.result--ad)"))
        {
            var link = row.QuerySelector("a.result__a[href]");
            if (link == null || !Uri.TryCreate(uri, link.GetAttribute("href"), out var target)) continue;
            var url = target.Host is "duckduckgo.com" or "html.duckduckgo.com" && target.AbsolutePath == "/l/"
                ? HttpUtility.ParseQueryString(target.Query)["uddg"]
                : target.AbsoluteUri;
            if (url == null || !OpenSiteTool.TryAddress(url, out var address) || !seen.Add(address.AbsoluteUri))
                continue;

            var snippet = row.QuerySelector(".result__snippet")?.TextContent.Trim() ?? "";
            results.Add(new WebSearchResult(link.TextContent.Trim(), address.AbsoluteUri, snippet));
            if (results.Count == maxResults) break;
        }

        if (results.Count == 0 && page.QuerySelector(".no-results, .result--no-result") == null)
            throw new InvalidDataException("DuckDuckGo не вернул страницу результатов.");
        return results;
    }
}
