using System.Text.Json;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Plugins.Web.Tools;
using Xunit;

namespace AnyaAssistant.Plugins.Tests;

public sealed class WebToolsTests
{
    [Fact]
    public async Task WebSearch_UsesProviderAndReturnsResults()
    {
        var provider = new FakeSearchProvider();
        var tool = new WebSearchTool(provider);

        var result = await tool.ExecuteAsync("""{"query":"dotnet","maxResults":3}""");

        Assert.Contains("Example result", result);
        Assert.Equal("dotnet", provider.LastQuery);
        Assert.Equal(3, provider.LastMaxResults);
    }

    [Fact]
    public async Task WebSearch_RejectsEmptyQuery()
    {
        var tool = new WebSearchTool(new FakeSearchProvider());

        await Assert.ThrowsAnyAsync<ArgumentException>(() => tool.ExecuteAsync("""{"query":" "}"""));
    }

    [Fact]
    public async Task WebSearch_RejectsOutOfRangeResultCount()
    {
        var tool = new WebSearchTool(new FakeSearchProvider());

        await Assert.ThrowsAnyAsync<ArgumentException>(() => tool.ExecuteAsync("""{"query":"dotnet","maxResults":99}"""));
    }

    [Fact]
    public async Task SearXngProvider_ParsesSearchResponse()
    {
        const string json = """{"results":[{"title":"Example","url":"https://example.com","content":"Snippet"}]}""";
        using var client = new HttpClient(new StubHandler(json));
        var provider = new SearXngSearchProvider(client, new Uri("https://search.example/"));

        var results = await provider.SearchAsync("test", 5);

        Assert.Equal(1, results.Count);
        Assert.Equal("Example", results[0].Title);
        Assert.Equal("https://example.com/", results[0].Url);
    }

    [Fact]
    public async Task WebFetch_RejectsNonHttpsUrl()
    {
        using var client = new HttpClient(new StubHandler("unused"));
        var tool = new WebFetchTool(client);

        await Assert.ThrowsAnyAsync<ArgumentException>(() => tool.ExecuteAsync("""{"url":"http://example.com"}"""));
    }

    [Fact]
    public async Task WebFetch_RejectsLoopbackAddress()
    {
        using var client = new HttpClient(new StubHandler("unused"));
        var tool = new WebFetchTool(client);

        await Assert.ThrowsAnyAsync<ArgumentException>(() => tool.ExecuteAsync("""{"url":"https://127.0.0.1/"}"""));
    }

    [Fact]
    public async Task WebFetch_RejectsResponseFromFollowedRedirect()
    {
        using var client = new HttpClient(new RedirectedHandler());
        var tool = new WebFetchTool(client);

        await Assert.ThrowsAnyAsync<HttpRequestException>(() => tool.ExecuteAsync("""{"url":"https://8.8.8.8/"}"""));
    }
    [Fact]
    public void WebFetch_IPv4MappedPrivateAddress_IsRejected()
    {
        var tool = new WebFetchTool(new HttpClient(new StubHandler("unused")));

        Assert.ThrowsAny<ArgumentException>(() =>
        {
            _ = tool.ExecuteAsync("""{"url":"https://[::ffff:10.0.0.1]/"}""").GetAwaiter().GetResult();
        });
    }
    [Fact]
    public void SafeHttpClientFactory_DisablesTimeoutlessClient()
    {
        using var client = SafeHttpClientFactory.CreateForFetch();

        Assert.True(client.Timeout < TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void SearXng_RejectsCredentialsQueryAndRemotePlainHttp()
    {
        using var client = new HttpClient(new StubHandler("unused"));

        AssertRejected(client, "https://user:pass@search.example/");
        AssertRejected(client, "https://search.example/?x=1");
        AssertRejected(client, "http://search.example/");
    }

    [Fact]
    public void SearXng_AllowsLocalhostHttp_AndExplicitInsecure()
    {
        using var client = new HttpClient(new StubHandler("unused"));

        _ = new SearXngSearchProvider(client, new Uri("http://localhost:8080/"));
        _ = new SearXngSearchProvider(client, new Uri("http://search.example/"), allowInsecureHttp: true);
    }

    [Fact]
    public async Task SearXng_KeepsEndpointPathPrefix()
    {
        var handler = new StubHandler("""{"results":[]}""");
        using var client = new HttpClient(handler);
        var provider = new SearXngSearchProvider(client, new Uri("https://search.example/searx"));

        await provider.SearchAsync("test", 5);

        Assert.Equal("/searx/search", handler.LastUri!.AbsolutePath);
    }

    [Fact]
    public async Task WebFetch_AllowsOnlyPublicAddresses()
    {
        using var client = new HttpClient(new FakeHttpHandler("ok"));
        var tool = new WebFetchTool(client);

        foreach (var (url, isPublic) in PublicAddressCases)
        {
            var arguments = JsonSerializer.Serialize(new { url });

            if (isPublic)
                Assert.Equal("ok", await tool.ExecuteAsync(arguments));
            else
                await Assert.ThrowsAsync<ArgumentException>(() => tool.ExecuteAsync(arguments));
        }
    }

    private static readonly (string Url, bool IsPublic)[] PublicAddressCases =
    [
        // Публичные IPv4, в том числе границы заблокированных диапазонов.
        ("https://8.8.8.8/", true),
        ("https://192.2.0.1/", true),          // регрессия: 192.2.0.0/16 — публичный
        ("https://192.0.1.1/", true),          // 192.0.1.0/24 публичный (не весь 192.0/16)
        ("https://192.0.3.1/", true),
        ("https://100.63.255.255/", true),
        ("https://100.128.0.1/", true),
        ("https://100.128.255.255/", true),
        ("https://169.253.255.255/", true),
        ("https://172.15.255.255/", true),
        ("https://172.32.0.1/", true),
        ("https://192.167.1.1/", true),
        ("https://192.169.1.1/", true),
        ("https://192.88.98.1/", true),
        ("https://198.17.255.255/", true),
        ("https://198.20.0.1/", true),
        ("https://203.0.114.1/", true),
        ("https://192.0.0.0/", false),         // 192.0.0.0/24 — IETF
        ("https://192.0.0.1/", false),
        ("https://192.0.2.0/", false),         // TEST-NET-1
        ("https://192.0.2.1/", false),
        ("https://192.0.2.255/", false),
        ("https://192.88.99.1/", false),       // 6to4 relay anycast
        ("https://192.168.1.1/", false),
        ("https://10.0.0.1/", false),
        ("https://0.0.0.0/", false),
        ("https://0.0.0.1/", false),           // 0.0.0.0/8
        ("https://0.255.255.255/", false),
        ("https://127.0.0.1/", false),
        ("https://127.255.255.254/", false),
        ("https://169.254.0.1/", false),       // link-local
        ("https://169.254.255.255/", false),
        ("https://100.64.0.0/", false),        // CGNAT
        ("https://100.64.0.1/", false),
        ("https://100.127.255.255/", false),
        ("https://172.16.0.0/", false),
        ("https://172.31.255.255/", false),
        ("https://198.18.0.1/", false),        // бенчмарки
        ("https://198.19.255.255/", false),
        ("https://198.51.100.1/", false),      // TEST-NET-2
        ("https://198.51.100.255/", false),
        ("https://203.0.113.1/", false),       // TEST-NET-3
        ("https://203.0.113.255/", false),
        ("https://224.0.0.1/", false),         // multicast
        ("https://239.255.255.255/", false),
        ("https://240.0.0.1/", false),         // зарезервировано
        ("https://255.255.255.254/", false),
        ("https://255.255.255.255/", false),   // broadcast

        // IPv6: глобальный юникаст и спецдиапазоны.
        ("https://[2000::1]/", true),
        ("https://[2001:200::1]/", true),
        ("https://[2001:db7::1]/", true),
        ("https://[2001:db9::1]/", true),
        ("https://[2001:4860:4860::8888]/", true),
        ("https://[2606:4700::1111]/", true),
        ("https://[3fff:1000::1]/", true),
        ("https://[::ffff:192.2.0.1]/", true), // IPv4-mapped публичный
        ("https://[::ffff:8.8.8.8]/", true),
        ("https://[::ffff:10.0.0.1]/", false),
        ("https://[::ffff:127.0.0.1]/", false),
        ("https://[::ffff:192.0.2.1]/", false),
        ("https://[::ffff:224.0.0.1]/", false),
        ("https://[::ffff:255.255.255.255]/", false),
        ("https://[2001:db8::1]/", false),     // документация
        ("https://[2001:db8:ffff::1]/", false),
        ("https://[2001:1ff::1]/", false),     // 2001::/23 — IETF/Teredo
        ("https://[3fff::1]/", false),         // документация RFC 9637
        ("https://[3fff:0fff::1]/", false),
        ("https://[fc00::1]/", false),         // ULA
        ("https://[fd12:3456::1]/", false),
        ("https://[fdff:ffff::1]/", false),
        ("https://[fe80::1]/", false),         // link-local
        ("https://[fec0::1]/", false),         // site-local (устаревший)
        ("https://[ff00::1]/", false),         // multicast
        ("https://[ff02::1]/", false),
        ("https://[::1]/", false),             // loopback
        ("https://[::]/", false),              // unspecified
        ("https://[100::1]/", false),          // discard-only
        ("https://[2002::1]/", false),         // 6to4
        ("https://[2001::1]/", false),         // Teredo
        ("https://[64:ff9b::1]/", false),      // NAT64
    ];

    [Fact]
    public void WebFetch_EffectiveRiskRequiresConfirmationForQuery()
    {
        using var client = new HttpClient(new FakeHttpHandler("unused"));
        var tool = new WebFetchTool(client);

        Assert.Equal(RiskLevel.Moderate, tool.EffectiveRiskFor("""{"url":"https://8.8.8.8/path"}"""));
        Assert.Equal(RiskLevel.Dangerous, tool.EffectiveRiskFor("""{"url":"https://8.8.8.8/path?q=1"}"""));
        Assert.False(tool.RequiresConfirmationForQuery("""{"url":"https://8.8.8.8/path?"}"""));
        Assert.True(tool.RequiresConfirmationForQuery("""{"url":"https://8.8.8.8/path?a=1&b=2"}"""));
    }

    [Fact]
    public async Task WebFetch_PrepareActionShowsFullUrlAndDoesNotFetch()
    {
        var handler = new FakeHttpHandler("page body");
        using var client = new HttpClient(handler);
        var tool = new WebFetchTool(client);
        const string url = "https://8.8.8.8/search?q=hello%20world&token=secret";
        var arguments = JsonSerializer.Serialize(new { url });

        var prepared = tool.PrepareAction(arguments);

        Assert.Contains(url, prepared.Prompt);
        Assert.Equal(prepared.Prompt, tool.DescribeAction(arguments));
        Assert.Equal(0, handler.RequestCount);

        var result = await prepared.ExecuteAsync(CancellationToken.None);

        Assert.Equal("page body", result);
        Assert.Equal(1, handler.RequestCount);
        Assert.Equal(url, handler.LastUri!.AbsoluteUri);
    }

    [Fact]
    public void WebSearch_DescribeActionShowsExactQueryAndProviderUrl()
    {
        var tool = new WebSearchTool(new DescribingSearchProvider());

        var prompt = tool.DescribeAction("""{"query":"  dotnet   web  ","maxResults":2}""");

        Assert.Contains("«dotnet web»", prompt);
        Assert.Contains("https://search.example/search?q=dotnet%20web&format=json", prompt);
    }

    [Fact]
    public async Task WebSearch_DescribeActionUsesExactSearXngRequestWithoutNetwork()
    {
        var handler = new FakeHttpHandler("""{"results":[]}""", "application/json");
        using var client = new HttpClient(handler);
        var provider = new SearXngSearchProvider(client, new Uri("https://search.example/searx/"));
        var tool = new WebSearchTool(provider);
        const string query = "dotnet  веб";
        var arguments = JsonSerializer.Serialize(new { query = "  " + query + "  ", maxResults = 4 });

        var prompt = tool.DescribeAction(arguments);

        const string expectedUrl = "https://search.example/searx/search?q=dotnet%20%D0%B2%D0%B5%D0%B1&format=json";
        Assert.Contains("«dotnet веб»", prompt);
        Assert.Contains(expectedUrl, prompt);
        Assert.Equal(0, handler.RequestCount);

        await tool.ExecuteAsync(arguments);

        Assert.Equal(new Uri(expectedUrl), handler.LastUri);
    }

    [Fact]
    public async Task BingProvider_DescribeRequestUriMatchesRequestAndDoesNotFetch()
    {
        var handler = new FakeHttpHandler(
            """<?xml version="1.0"?><rss><channel><item><title>T</title><link>https://example.com/a</link></item></channel></rss>""",
            "application/rss+xml");
        using var client = new HttpClient(handler);
        var provider = new BingRssProvider(new WebFetchTool(client), new Uri("https://8.8.8.8/search"));

        var described = provider.DescribeRequestUri("dotnet web", 5);

        Assert.Contains("q=dotnet%20web", described.Query);
        Assert.Equal(0, handler.RequestCount);

        await provider.SearchAsync("dotnet web", 5);

        Assert.Equal(described, handler.LastUri);
    }

    [Fact]
    public async Task BingProvider_WrapsFetchErrorsWithSearXngHint()
    {
        using var client = new HttpClient(new StatusHandler(global::System.Net.HttpStatusCode.ServiceUnavailable));
        var provider = new BingRssProvider(new WebFetchTool(client), new Uri("https://8.8.8.8/search"));

        var exception = await Assert.ThrowsAnyAsync<InvalidOperationException>(() => provider.SearchAsync("dotnet", 5));
        Assert.Contains("Bing", exception.Message);
        Assert.Contains("SearXNG", exception.Message);
        Assert.NotNull(exception.InnerException);
    }
    [Fact]
    public async Task BingProvider_RejectsHtmlAfterCommentWithCaptchaHint()
    {
        var handler = new FakeHttpHandler(
            "<!-- captcha --><html><body>Проверка captcha</body></html>",
            "application/rss+xml");
        using var client = new HttpClient(handler);
        var provider = new BingRssProvider(new WebFetchTool(client), new Uri("https://8.8.8.8/search"));

        var exception = await Assert.ThrowsAnyAsync<InvalidOperationException>(() => provider.SearchAsync("dotnet", 5));
        Assert.Contains("HTML", exception.Message);
        Assert.Contains("captcha", exception.Message);
        Assert.Contains("SearXNG", exception.Message);
    }
    [Fact]
    public async Task WebSearch_WrapsHttpProviderErrorsInRussian()
    {
        var tool = new WebSearchTool(new ThrowingSearchProvider(new HttpRequestException("raw network detail")));

        var exception = await Assert.ThrowsAnyAsync<InvalidOperationException>(() => tool.ExecuteAsync("""{"query":"dotnet"}"""));
        Assert.Contains("Не удалось выполнить поиск", exception.Message);
        Assert.Contains("SearXNG", exception.Message);
        Assert.False(exception.Message.Contains("raw network detail"));
        Assert.IsAssignableFrom<HttpRequestException>(exception.InnerException);
    }
    [Fact]
    public async Task WebSearch_WrapsNonXmlProviderErrorsInRussian()
    {
        var tool = new WebSearchTool(new ThrowingSearchProvider(new InvalidOperationException("raw provider detail")));

        var exception = await Assert.ThrowsAnyAsync<InvalidOperationException>(() => tool.ExecuteAsync("""{"query":"dotnet"}"""));
        Assert.Contains("Не удалось выполнить поиск", exception.Message);
        Assert.False(exception.Message.Contains("raw provider detail"));
        Assert.IsAssignableFrom<InvalidOperationException>(exception.InnerException);
    }
    [Fact]
    public async Task SearXngProvider_RejectsInvalidJsonInRussian()
    {
        using var client = new HttpClient(new FakeHttpHandler("not json", "application/json"));
        var provider = new SearXngSearchProvider(client, new Uri("https://search.example/"));

        var exception = await Assert.ThrowsAnyAsync<InvalidDataException>(() => provider.SearchAsync("dotnet", 5));
        Assert.Contains("SearXNG", exception.Message);
        Assert.Contains("JSON", exception.Message);
    }
    [Fact]
    public async Task WebSearch_NormalizesQueryBeforeCallingProvider()
    {
        var provider = new DescribingSearchProvider();
        var tool = new WebSearchTool(provider);

        await tool.ExecuteAsync("""{"query":"  dotnet   web  "}""");

        Assert.Equal("dotnet web", provider.LastQuery);
    }

    [Fact]
    public async Task WebSearch_CapsResultsToRequestedCount()
    {
        var tool = new WebSearchTool(new ManyResultsProvider());

        var json = await tool.ExecuteAsync("""{"query":"dotnet","maxResults":1}""");

        Assert.Contains("One", json);
        Assert.False(json.Contains("Two"));
    }

    [Fact]
    public async Task WebSearch_RejectsControlCharacters()
    {
        var tool = new WebSearchTool(new FakeSearchProvider());

        await Assert.ThrowsAsync<ArgumentException>(
            () => tool.ExecuteAsync("""{"query":"a\u0007b"}"""));
    }

    [Fact]
    public async Task WebSearch_WrapsXmlProviderErrorsInRussian()
    {
        var tool = new WebSearchTool(new ThrowingSearchProvider(new global::System.Xml.XmlException("raw xml detail")));

        var exception = await Assert.ThrowsAnyAsync<InvalidOperationException>(() => tool.ExecuteAsync("""{"query":"dotnet"}"""));
        Assert.Contains("Не удалось выполнить поиск", exception.Message);
        Assert.False(exception.Message.Contains("raw xml detail"));
    }
    [Fact]
    public async Task BingProvider_ParsesRssAndSendsEncodedQuery()
    {
        const string rss =
            """<?xml version="1.0"?><rss><channel><item><title>T</title><link>https://example.com/a</link><description>D</description></item></channel></rss>""";
        var handler = new FakeHttpHandler(rss, "application/rss+xml");
        using var client = new HttpClient(handler);
        var provider = new BingRssProvider(new WebFetchTool(client), new Uri("https://8.8.8.8/search"));

        var results = await provider.SearchAsync("dotnet web", 5);

        Assert.Equal(1, results.Count);
        Assert.Equal("T", results[0].Title);
        Assert.Contains("format=rss", handler.LastUri!.Query);
        Assert.Contains("q=dotnet%20web", handler.LastUri.Query);
    }

    [Theory]
    [InlineData("Just text", "text/plain")]
    [InlineData("<html><body>Проверка captcha</body></html>", "text/html")]
    [InlineData("<rss><channel><item>", "application/rss+xml")]
    public async Task BingProvider_RejectsNonXmlResponsesWithRussianHint(string body, string mediaType)
    {
        var handler = new FakeHttpHandler(body, mediaType);
        using var client = new HttpClient(handler);
        var provider = new BingRssProvider(new WebFetchTool(client), new Uri("https://8.8.8.8/search"));

        var exception = await Assert.ThrowsAnyAsync<InvalidOperationException>(() => provider.SearchAsync("dotnet", 5));
        Assert.Contains("SearXNG", exception.Message);
    }

    [Fact]
    public async Task BingProvider_RejectsNonRssXmlRoot()
    {
        var handler = new FakeHttpHandler("<?xml version=\"1.0\"?><html></html>", "application/xml");
        using var client = new HttpClient(handler);
        var provider = new BingRssProvider(new WebFetchTool(client), new Uri("https://8.8.8.8/search"));

        var exception = await Assert.ThrowsAnyAsync<InvalidOperationException>(() => provider.SearchAsync("dotnet", 5));
        Assert.Contains("RSS", exception.Message);
    }

    [Fact]
    public async Task SearXngProvider_ReportsHttpErrorsInRussian()
    {
        using var client = new HttpClient(new StatusHandler(global::System.Net.HttpStatusCode.ServiceUnavailable));
        var provider = new SearXngSearchProvider(client, new Uri("https://search.example/"));

        var exception = await Assert.ThrowsAnyAsync<InvalidOperationException>(() => provider.SearchAsync("dotnet", 5));
        Assert.Contains("SearXNG", exception.Message);
    }

    private static void AssertRejected(HttpClient client, string endpoint)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
        {
            _ = new SearXngSearchProvider(client, new Uri(endpoint));
        });
    }

    private sealed class RedirectedHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            // Имитация клиента, который сам прошёл редирект: адрес ответа другой.
            var response = new HttpResponseMessage(global::System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("secret", global::System.Text.Encoding.UTF8, "text/plain"),
                RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://example.com/other")
            };
            return Task.FromResult(response);
        }
    }

    private sealed class FakeSearchProvider : IWebSearchProvider
    {
        public string? LastQuery { get; private set; }
        public int LastMaxResults { get; private set; }

        public Task<IReadOnlyList<WebSearchResult>> SearchAsync(
            string query,
            int maxResults,
            CancellationToken cancellationToken = default)
        {
            LastQuery = query;
            LastMaxResults = maxResults;
            IReadOnlyList<WebSearchResult> results =
                [new WebSearchResult("Example result", "https://example.com/", "A test result.")];
            return Task.FromResult(results);
        }
    }

    private sealed class StubHandler(string responseBody) : HttpMessageHandler
    {
        public Uri? LastUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            LastUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(global::System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(
                    responseBody,
                    global::System.Text.Encoding.UTF8,
                    "application/json")
            });
        }
    }

    private sealed class FakeHttpHandler(string responseBody, string mediaType = "text/plain") : HttpMessageHandler
    {
        public Uri? LastUri { get; private set; }
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            LastUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(global::System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(
                    responseBody,
                    global::System.Text.Encoding.UTF8,
                    mediaType)
            });
        }
    }

    private sealed class StatusHandler(global::System.Net.HttpStatusCode statusCode) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(statusCode)
            {
                Content = new StringContent("unavailable", global::System.Text.Encoding.UTF8, "text/plain")
            });
    }

    private sealed class DescribingSearchProvider : IWebSearchProvider, ISearchRequestDescriber
    {
        public string? LastQuery { get; private set; }

        public Uri DescribeRequestUri(string query, int maxResults) =>
            new($"https://search.example/search?q={Uri.EscapeDataString(query)}&format=json");

        public Task<IReadOnlyList<WebSearchResult>> SearchAsync(
            string query,
            int maxResults,
            CancellationToken cancellationToken = default)
        {
            LastQuery = query;
            IReadOnlyList<WebSearchResult> results =
                [new WebSearchResult("Example result", "https://example.com/", "A test result.")];
            return Task.FromResult(results);
        }
    }

    private sealed class ManyResultsProvider : IWebSearchProvider
    {
        public Task<IReadOnlyList<WebSearchResult>> SearchAsync(
            string query,
            int maxResults,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<WebSearchResult> results =
            [
                new WebSearchResult("One", "https://example.com/1", "1"),
                new WebSearchResult("Two", "https://example.com/2", "2"),
                new WebSearchResult("Three", "https://example.com/3", "3"),
            ];
            return Task.FromResult(results);
        }
    }

    private sealed class ThrowingSearchProvider(Exception exception) : IWebSearchProvider
    {
        public Task<IReadOnlyList<WebSearchResult>> SearchAsync(
            string query,
            int maxResults,
            CancellationToken cancellationToken = default) =>
            Task.FromException<IReadOnlyList<WebSearchResult>>(exception);
    }
}
