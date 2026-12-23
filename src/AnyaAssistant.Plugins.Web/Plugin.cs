// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Plugins.Web.Tools;

namespace AnyaAssistant.Plugins.Web;

public sealed class Plugin(PluginContext context) : IAnyaPlugin, ISearchProviderFactory
{
    public IReadOnlyCollection<ITool> CreateTools() =>
    [
        new OpenSiteTool(), new WebFetchTool(), new WebSearchTool(context.Search),
        new FindSiteTool(context.Search, context.SearchName)
    ];

    public IWebSearchProvider Create(string provider, HttpClient client, string endpoint, bool allowInsecureHttp) =>
        provider switch
        {
            "google" => new GoogleSiteProvider(client),
            "duckduckgo" => new DuckDuckGoProvider(client),
            "bing" => new BingRssProvider(client),
            "custom" => new SearXngSearchProvider(client, new Uri(endpoint), allowInsecureHttp, exactEndpoint: true),
            "searxng" => new SearXngSearchProvider(client, new Uri(endpoint), allowInsecureHttp),
            _ => throw new ArgumentException("Unknown search provider.", nameof(provider))
        };
}
