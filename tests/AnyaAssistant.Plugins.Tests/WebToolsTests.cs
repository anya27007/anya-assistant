using AnyaAssistant.Plugins.Web.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnyaAssistant.Plugins.Tests;

[TestClass]
public sealed class WebToolsTests
{
    [TestMethod]
    public async Task WebSearch_UsesProviderAndReturnsResults()
    {
        var provider = new FakeSearchProvider();
        var tool = new WebSearchTool(provider);

        var result = await tool.ExecuteAsync("""{"query":"dotnet","maxResults":3}""");

        StringAssert.Contains(result, "Example result");
        Assert.AreEqual("dotnet", provider.LastQuery);
        Assert.AreEqual(3, provider.LastMaxResults);
    }

    [TestMethod]
    public async Task WebSearch_RejectsEmptyQuery()
    {
        var tool = new WebSearchTool(new FakeSearchProvider());

        try
        {
            await tool.ExecuteAsync("""{"query":" "}""");
            Assert.Fail("Expected ArgumentException was not thrown.");
        }
        catch (ArgumentException)
        {
        }
    }

    [TestMethod]
    public async Task WebSearch_RejectsOutOfRangeResultCount()
    {
        var tool = new WebSearchTool(new FakeSearchProvider());

        try
        {
            await tool.ExecuteAsync("""{"query":"dotnet","maxResults":99}""");
            Assert.Fail("Expected ArgumentException was not thrown.");
        }
        catch (ArgumentException)
        {
        }
    }

    [TestMethod]
    public async Task SearXngProvider_ParsesSearchResponse()
    {
        const string json = """{"results":[{"title":"Example","url":"https://example.com","content":"Snippet"}]}""";
        using var client = new HttpClient(new StubHandler(json));
        var provider = new SearXngSearchProvider(client, new Uri("https://search.example/"));

        var results = await provider.SearchAsync("test", 5);

        Assert.AreEqual(1, results.Count);
        Assert.AreEqual("Example", results[0].Title);
        Assert.AreEqual("https://example.com/", results[0].Url);
    }

    [TestMethod]
    public async Task WebFetch_RejectsNonHttpsUrl()
    {
        using var client = new HttpClient(new StubHandler("unused"));
        var tool = new WebFetchTool(client);

        try
        {
            await tool.ExecuteAsync("""{"url":"http://example.com"}""");
            Assert.Fail("Expected ArgumentException was not thrown.");
        }
        catch (ArgumentException)
        {
        }
    }

    [TestMethod]
    public async Task WebFetch_RejectsLoopbackAddress()
    {
        using var client = new HttpClient(new StubHandler("unused"));
        var tool = new WebFetchTool(client);

        try
        {
            await tool.ExecuteAsync("""{"url":"https://127.0.0.1/"}""");
            Assert.Fail("Expected ArgumentException was not thrown.");
        }
        catch (ArgumentException)
        {
        }
    }

    [TestMethod]
    public async Task WebFetch_RejectsResponseFromFollowedRedirect()
    {
        using var client = new HttpClient(new RedirectedHandler());
        var tool = new WebFetchTool(client);

        try
        {
            await tool.ExecuteAsync("""{"url":"https://8.8.8.8/"}""");
            Assert.Fail("Expected HttpRequestException.");
        }
        catch (HttpRequestException) { }
    }

    [TestMethod]
    public void WebFetch_IPv4MappedPrivateAddress_IsRejected()
    {
        var tool = new WebFetchTool(new HttpClient(new StubHandler("unused")));

        try
        {
            tool.ExecuteAsync("""{"url":"https://[::ffff:10.0.0.1]/"}""").GetAwaiter().GetResult();
            Assert.Fail("Expected ArgumentException.");
        }
        catch (ArgumentException) { }
    }

    [TestMethod]
    public void SafeHttpClientFactory_DisablesTimeoutlessClient()
    {
        using var client = SafeHttpClientFactory.CreateForFetch();

        Assert.IsTrue(client.Timeout < TimeSpan.FromMinutes(1));
    }

    [TestMethod]
    public void SearXng_RejectsCredentialsQueryAndRemotePlainHttp()
    {
        using var client = new HttpClient(new StubHandler("unused"));

        AssertRejected(client, "https://user:pass@search.example/");
        AssertRejected(client, "https://search.example/?x=1");
        AssertRejected(client, "http://search.example/");
    }

    [TestMethod]
    public void SearXng_AllowsLocalhostHttp_AndExplicitInsecure()
    {
        using var client = new HttpClient(new StubHandler("unused"));

        _ = new SearXngSearchProvider(client, new Uri("http://localhost:8080/"));
        _ = new SearXngSearchProvider(client, new Uri("http://search.example/"), allowInsecureHttp: true);
    }

    [TestMethod]
    public async Task SearXng_KeepsEndpointPathPrefix()
    {
        var handler = new StubHandler("""{"results":[]}""");
        using var client = new HttpClient(handler);
        var provider = new SearXngSearchProvider(client, new Uri("https://search.example/searx"));

        await provider.SearchAsync("test", 5);

        Assert.AreEqual("/searx/search", handler.LastUri!.AbsolutePath);
    }

    private static void AssertRejected(HttpClient client, string endpoint)
    {
        try
        {
            _ = new SearXngSearchProvider(client, new Uri(endpoint));
            Assert.Fail("Expected ArgumentException for " + endpoint);
        }
        catch (ArgumentException) { }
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
}
