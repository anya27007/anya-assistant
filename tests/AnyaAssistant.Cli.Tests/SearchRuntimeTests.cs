// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net;
using System.Text;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Plugins.Web.Tools;
using AnyaAssistant.Runtime;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace AnyaAssistant.Cli.Tests;

public sealed class SearchRuntimeTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();

    public void Dispose() => _temp.Delete(true);

    [Fact]
    public void DefaultProviderIsExplicitBingAndOldEndpointConfigDoesNotSwitch()
    {
        var config = Configuration(new Dictionary<string, string?>
        {
            ["WebSearch:Endpoint"] = "https://legacy.example/"
        });
        var runtime = Create(config);

        SearchSettings settings = runtime.Load();

        Assert.Equal(SearchProviders.Bing, settings.Provider);
        Assert.Equal(string.Empty, settings.Endpoint);
        Assert.Contains("bing.com/search", runtime.DescribeRequestUri("hello", 5).AbsoluteUri);
    }

    [Fact]
    public async Task SaveSwitchesProviderDynamicallyAndRoutesSearchRequests()
    {
        var handler = new JsonHandler();
        var runtime = Create(Configuration(new Dictionary<string, string?>()), handler);

        Assert.Contains("bing.com/search", runtime.DescribeRequestUri("hello", 5).AbsoluteUri);

        var saved = runtime.Save(SearchProviders.SearXng, "https://searx.example");
        Assert.Equal(SearchProviders.SearXng, saved.Provider);
        Assert.Equal("https://searx.example/", saved.Endpoint);
        Assert.Contains("searx.example/search?q=hello&format=json", runtime.DescribeRequestUri("hello", 5).AbsoluteUri);
        Assert.Contains("searx.example", File.ReadAllText(Path.Combine(_temp.FullName, "search.json")));

        IReadOnlyList<WebSearchResult> results = await runtime.SearchAsync("hello", 1);
        Assert.Single(results);
        Assert.Equal("Title", results[0].Title);
        Assert.Equal(1, handler.Requests);

        runtime.Save(SearchProviders.Bing, null);
        Assert.Contains("bing.com/search", runtime.DescribeRequestUri("hello", 5).AbsoluteUri);
    }

    [Fact]
    public void ConfigProviderOverridesStoredSelection()
    {
        var runtime = Create(Configuration(new Dictionary<string, string?>()));
        runtime.Save(SearchProviders.SearXng, "https://stored.example/");

        var configured = Create(Configuration(new Dictionary<string, string?>
        {
            ["WebSearch:Provider"] = "bing"
        }));
        Assert.Equal(SearchProviders.Bing, configured.Load().Provider);
    }

    [Fact]
    public void RejectsUnknownProviderAndUnsafeEndpoints()
    {
        var runtime = Create(Configuration(new Dictionary<string, string?>()));

        Assert.Throws<InvalidOperationException>(() => runtime.Save("google", null));
        Assert.Throws<InvalidOperationException>(() => runtime.Save(SearchProviders.SearXng, null));
        Assert.Throws<ArgumentException>(() => runtime.Save(SearchProviders.SearXng, "http://search.example/"));
        Assert.Throws<ArgumentException>(() => runtime.Save(SearchProviders.SearXng, "https://user:pass@search.example/"));
        Assert.Throws<ArgumentException>(() => runtime.Save(SearchProviders.SearXng, "https://search.example/?q=1"));

        var local = runtime.Save(SearchProviders.SearXng, "http://localhost:8080");
        Assert.Equal("http://localhost:8080/", local.Endpoint);
    }

    private SearchRuntime Create(IConfiguration configuration, HttpMessageHandler? handler = null)
    {
        var client = new HttpClient(handler ?? new JsonHandler());
        var fetch = new WebFetchTool(new HttpClient(handler ?? new JsonHandler()));
        return new SearchRuntime(_temp.FullName, configuration, client, fetch);
    }

    private static IConfiguration Configuration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private sealed class JsonHandler : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"results":[{"title":"Title","url":"https://example.com/","content":"Snippet"}]}""",
                    Encoding.UTF8,
                    "application/json")
            });
        }
    }
}
