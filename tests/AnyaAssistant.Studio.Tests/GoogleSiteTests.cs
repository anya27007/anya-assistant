using System.Net;
using System.Web;
using AnyaAssistant.Plugins.Web.Tools;
using Xunit;

namespace AnyaAssistant.Studio.Tests;

public sealed class GoogleSiteTests
{
    private sealed class Handler(Func<Uri, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var uri = request.RequestUri!;
            Assert.Equal("https", uri.Scheme);
            Assert.Equal("www.google.com", uri.Host);
            Calls++;
            return Task.FromResult(respond(uri));
        }
    }

    [Theory]
    [InlineData("/url?q=https%3A%2F%2Fexample.org%2Fnews%3Fa%3D1%26b%3D2")]
    [InlineData("https://example.org/news?a=1&b=2")]
    public async Task ReadsFirstAddressWithoutFollowingIt(string location)
    {
        var handler = new Handler(uri =>
        {
            Assert.Equal("озон & каталог", HttpUtility.ParseQueryString(uri.Query)["q"]);
            return new(HttpStatusCode.Found) { Headers = { Location = new Uri(location, UriKind.RelativeOrAbsolute) } };
        });
        using var client = new HttpClient(handler);
        var google = new GoogleSiteProvider(client);
        var results = await google.SearchAsync("озон & каталог", 1);
        Assert.Equal("https://example.org/news?a=1&b=2", results.Single().Url);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task ReadsTitlesAndSnippetsFromSearchPage()
    {
        using var client = new HttpClient(new Handler(_ => new(HttpStatusCode.OK)
        {
            Content = new StringContent("""
                <div class="g"><a href="https://example.org/news"><h3>Новости</h3></a><div class="VwiC3b">Текст</div></div>
                <a href="/url?q=https%3A%2F%2Fexample.org%2Fdocs"><h3>Документы</h3></a>
                """)
        }));
        var results = await new GoogleSiteProvider(client).SearchAsync("тест", 5);
        Assert.Equal(2, results.Count);
        Assert.Equal("Новости", results[0].Title);
        Assert.Equal("Текст", results[0].Snippet);
        Assert.Equal("https://example.org/docs", results[1].Url);
    }

    [Fact]
    public async Task UsesGoogleSuggestionsWhenRedirectIsUnsafe()
    {
        var handler = new Handler(uri => uri.AbsolutePath == "/search"
            ? new(HttpStatusCode.Found) { Headers = { Location = new Uri("https://localhost/") } }
            : new(HttpStatusCode.OK) { Content = new StringContent(
                """["магазин",["магазин","http://unsafe.org","https://first.example.org","https://second.example.org"]]""") });
        using var client = new HttpClient(handler);
        var google = new GoogleSiteProvider(client);
        var results = await google.SearchAsync("магазин", 2);
        Assert.Equal("https://first.example.org/", results[0].Url);
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task OffersSearchPageIfNoDirectResult()
    {
        var handler = new Handler(_ => new(HttpStatusCode.OK) { Content = new StringContent("<html>") });
        using var client = new HttpClient(handler);
        var google = new GoogleSiteProvider(client);
        var url = new Uri((await google.SearchAsync("книги", 5)).Single().Url);
        Assert.Equal("www.google.com", url.Host);
        Assert.Equal("/search", url.AbsolutePath);
        Assert.Equal("книги", HttpUtility.ParseQueryString(url.Query)["q"]);
    }

    [Fact]
    public async Task DoesNotTurnCancellationIntoSearch()
    {
        using var client = new HttpClient(new Handler(_ => throw new InvalidOperationException()));
        var google = new GoogleSiteProvider(client);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            google.SearchAsync("тест", 1, new CancellationToken(true)));
    }
}
