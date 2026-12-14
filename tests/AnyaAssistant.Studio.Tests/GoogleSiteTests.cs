using System.Net;
using System.Web;
using AnyaAssistant.Plugins.Web.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnyaAssistant.Studio.Tests;

[TestClass]
public sealed class GoogleSiteTests
{
    private sealed class Handler(Func<Uri, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var uri = request.RequestUri!;
            Assert.AreEqual("https", uri.Scheme);
            Assert.AreEqual("www.google.com", uri.Host);
            Calls++;
            return Task.FromResult(respond(uri));
        }
    }

    [TestMethod]
    [DataRow("/url?q=https%3A%2F%2Fexample.org%2Fnews%3Fa%3D1%26b%3D2")]
    [DataRow("https://example.org/news?a=1&b=2")]
    public async Task ReadsFirstAddressWithoutFollowingIt(string location)
    {
        var handler = new Handler(uri =>
        {
            Assert.AreEqual("озон & каталог", HttpUtility.ParseQueryString(uri.Query)["q"]);
            return new(HttpStatusCode.Found) { Headers = { Location = new Uri(location, UriKind.RelativeOrAbsolute) } };
        });
        using var google = new GoogleSiteProvider(new HttpClient(handler));
        var results = await google.SearchAsync("озон & каталог", 1);
        Assert.AreEqual("https://example.org/news?a=1&b=2", results.Single().Url);
        Assert.AreEqual(1, handler.Calls);
    }

    [TestMethod]
    public async Task UsesGoogleSuggestionsWhenRedirectIsUnsafe()
    {
        var handler = new Handler(uri => uri.AbsolutePath == "/search"
            ? new(HttpStatusCode.Found) { Headers = { Location = new Uri("https://localhost/") } }
            : new(HttpStatusCode.OK) { Content = new StringContent(
                """["магазин",["магазин","http://unsafe.org","https://first.example.org","https://second.example.org"]]""") });
        using var google = new GoogleSiteProvider(new HttpClient(handler));
        var results = await google.SearchAsync("магазин", 2);
        Assert.AreEqual("https://first.example.org/", results.First().Url);
        Assert.AreEqual(2, handler.Calls);
    }

    [TestMethod]
    public async Task OffersSearchPageIfNoDirectResult()
    {
        var handler = new Handler(_ => new(HttpStatusCode.OK) { Content = new StringContent("<html>") });
        using var google = new GoogleSiteProvider(new HttpClient(handler));
        var url = new Uri((await google.SearchAsync("книги", 5)).Single().Url);
        Assert.AreEqual("www.google.com", url.Host);
        Assert.AreEqual("/search", url.AbsolutePath);
        Assert.AreEqual("книги", HttpUtility.ParseQueryString(url.Query)["q"]);
    }

    [TestMethod]
    public async Task DoesNotTurnCancellationIntoSearch()
    {
        using var google = new GoogleSiteProvider(new HttpClient(new Handler(_ => throw new AssertFailedException())));
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            google.SearchAsync("тест", 1, new CancellationToken(true)));
    }
}
