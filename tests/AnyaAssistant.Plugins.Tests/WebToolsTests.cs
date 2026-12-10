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
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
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
