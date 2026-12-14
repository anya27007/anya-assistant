using System.Xml;
using System.Xml.Linq;
using System.Text.Json;

namespace AnyaAssistant.Plugins.Web.Tools;

public sealed class BingRssProvider(WebFetchTool fetch) : IWebSearchProvider
{
    public async Task<IReadOnlyList<WebSearchResult>> SearchAsync(string query, int maxResults, CancellationToken cancellationToken = default)
    {
        var url = "https://www.bing.com/search?format=rss&q=" + Uri.EscapeDataString(query);
        var body = await fetch.ExecuteAsync(JsonSerializer.Serialize(new { url }), cancellationToken);
        using var reader = XmlReader.Create(new StringReader(body), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1048576
        });
        var feed = XDocument.Load(reader);
        return feed.Descendants("item").Take(maxResults)
            .Select(item => new WebSearchResult(item.Element("title")?.Value ?? "",
                item.Element("link")?.Value ?? "", item.Element("description")?.Value ?? ""))
            .ToArray();
    }
}
