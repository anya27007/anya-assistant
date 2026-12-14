// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Chat;
using AnyaAssistant.Cli.Commands;
using AnyaAssistant.Cli.Hosting;
using Xunit;

namespace AnyaAssistant.Cli.Tests.Commands;

public sealed class SearchCommandTests
{
    [Fact]
    public async Task StatusPrintsProviderEndpointAndAvailableProviders()
    {
        var search = new FakeSearch
        {
            Settings = new SearchSettings(SearchProviders.SearXng, "https://searx.example/", false)
        };
        var command = new SearchCommand(search);
        var output = new StringWriter();
        var error = new StringWriter();

        int code = await command.ExecuteAsync(Context(output, error), CancellationToken.None);

        Assert.Equal(0, code);
        Assert.Contains("searxng", output.ToString());
        Assert.Contains("https://searx.example/", output.ToString());
        Assert.Contains("bing", output.ToString());
        Assert.Equal(string.Empty, error.ToString());
        Assert.NotNull(command.JsonResult);
    }

    [Fact]
    public async Task UseSavesProviderAndEndpoint()
    {
        var search = new FakeSearch();
        var command = new SearchCommand(search);
        var output = new StringWriter();

        int code = await command.ExecuteAsync(
            Context(output, new StringWriter(), "use", "searxng", "https://searx.example"),
            CancellationToken.None);

        Assert.Equal(0, code);
        Assert.Equal("searxng", search.LastProvider);
        Assert.Equal("https://searx.example", search.LastEndpoint);
        Assert.Contains("https://searx.example/", output.ToString());
    }

    [Fact]
    public async Task UseBingRejectsEndpointAndBadSyntax()
    {
        var search = new FakeSearch();
        var command = new SearchCommand(search);
        var error = new StringWriter();

        int code = await command.ExecuteAsync(
            Context(new StringWriter(), error, "use", "bing", "https://extra.example"),
            CancellationToken.None);

        Assert.Equal(2, code);
        Assert.Contains("Использование", error.ToString());
        Assert.Null(search.LastProvider);
    }

    [Fact]
    public async Task RuntimeErrorIsReported()
    {
        var search = new FakeSearch { Failure = new InvalidOperationException("Неизвестный провайдер") };
        var command = new SearchCommand(search);
        var error = new StringWriter();

        int code = await command.ExecuteAsync(
            Context(new StringWriter(), error, "use", "nope"),
            CancellationToken.None);

        Assert.Equal(1, code);
        Assert.Contains("Неизвестный провайдер", error.ToString());
    }

    private static CliCommandContext Context(TextWriter output, TextWriter error, params string[] args)
        => new(output, error, Services: null!, args);

    private sealed class FakeSearch : ISearchRuntime
    {
        public SearchSettings Settings { get; set; } = new(SearchProviders.Bing, "", false);
        public string? LastProvider { get; private set; }
        public string? LastEndpoint { get; private set; }
        public Exception? Failure { get; set; }
        public IReadOnlyList<string> AvailableProviders => SearchProviders.All;

        public SearchSettings Load()
        {
            if (Failure != null) throw Failure;
            return Settings;
        }

        public SearchSettings Save(string provider, string? endpoint, bool? allowInsecureHttp = null)
        {
            if (Failure != null) throw Failure;
            string normalized = SearchProviders.NormalizeProvider(provider);
            string resolved = normalized == SearchProviders.SearXng
                ? SearchProviders.NormalizeEndpoint(endpoint, allowInsecureHttp ?? Settings.AllowInsecureHttp)
                : string.Empty;
            LastProvider = normalized;
            LastEndpoint = endpoint;
            Settings = new SearchSettings(normalized, resolved, allowInsecureHttp ?? Settings.AllowInsecureHttp);
            return Settings;
        }
    }
}
