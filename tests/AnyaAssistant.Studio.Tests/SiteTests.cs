using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Abstractions.Tools;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Brains.CommandOnly;
using AnyaAssistant.Plugins.Web.Tools;
using AnyaAssistant.Runtime;
using Xunit;

namespace AnyaAssistant.Studio.Tests;

public sealed class SiteTests : IDisposable
{
    public SiteTests() => TestIsolation.ClearAnyaEnvironment();

    public void Dispose() => TestIsolation.ClearAnyaEnvironment();

    private sealed class Search : IWebSearchProvider
    {
        public string? Query { get; private set; }
        public Task<IReadOnlyList<WebSearchResult>> SearchAsync(string query, int maxResults, CancellationToken cancellationToken)
        {
            Query = query;
            return Task.FromResult<IReadOnlyList<WebSearchResult>>([
                new("", "http://example.com", ""),
                new("", "https://bad.example.com", ""),
                new("", "https://first.example.org/news", ""),
                new("", "https://second.example.org", "")]);
        }
    }

    private sealed class Catalog : IApplicationCatalog
    {
        public IReadOnlyList<InstalledApplication> Find(string query, int maxResults) =>
            query == "блокнот" ? [new("Блокнот", "test.exe", "test")] : [];
    }

    private static Task CheckHost(string host, CancellationToken token) =>
        host == "bad.example.com" ? throw new ArgumentException("Недопустимый хост.") : Task.CompletedTask;

    [Theory]
    [InlineData("а не открой мне ютуб", "ютуб")]
    [InlineData("Аня, открой сайт новостей", "новостей")]
    [InlineData("открой сайт блокнот", "блокнот")]
    [InlineData("включи музыку пожалуйста", "музыку")]
    public async Task SearchThenOpenOnlyConfirmedFirstPublicResult(string text, string query)
    {
        var provider = new Search();
        var registry = new ToolRegistry();
        var opened = new List<string>();
        registry.Register(new FindSiteTool(provider, "Test") { CheckHost = CheckHost });
        registry.Register(new OpenSiteTool(opened.Add));
        var commands = new CommandRegistry(new Dictionary<string, string[]> { [LiveChat.Normalize(text)] = [$"открой сайт {query}"] });
        var agent = new AgentService(new CommandOnlyBrain(loadRegistry: () => commands), registry, new PermissionService(new RiskClassifier()));
        var prompts = new List<string>();
        await agent.ProcessAsync(LiveChat.Normalize(text), (request, _) =>
        {
            prompts.Add(request.ConfirmationPrompt);
            Assert.Empty(opened);
            return ValueTask.FromResult(new AgentConfirmation(true));
        });
        Assert.Equal(query, provider.Query);
        Assert.Equal(2, prompts.Count);
        Assert.Contains(query, prompts[0]);
        Assert.Equal("https://first.example.org/news", opened.Single());
        Assert.Contains(opened.Single(), prompts[1]);
    }

    [Theory]
    [InlineData("открой блокнот", ToolNames.OpenApp)]
    [InlineData("запусти программа", ToolNames.OpenApp)]
    [InlineData("запусти studio.net", ToolNames.OpenApp)]
    [InlineData("открой example.org", ToolNames.OpenSite)]
    [InlineData("открой сайт новый портал", ToolNames.FindSite)]
    public async Task RoutesAppsAndSites(string message, string tool)
    {
        var registry = new CommandRegistry(new Dictionary<string, string[]> { [message] = [message] });
        var result = await new CommandOnlyBrain(loadRegistry: () => registry).ProcessAsync(new BrainRequest { Message = message });
        Assert.Equal(tool, result.ToolCalls.Single().ToolName);
    }

    [Fact]
    public async Task BrowserResolvesConfirmedDomain()
    {
        var opened = new List<string>();
        var tool = new OpenSiteTool(opened.Add);
        const string url = "https://browser-only.invalid/Docs?a=B";
        var action = tool.PrepareAction(JsonSerializer.Serialize(new { url }));
        Assert.Empty(opened);
        await action.ExecuteAsync(default);
        Assert.Equal(url, Assert.Single(opened));
    }

    [Theory]
    [InlineData("https://router.home.arpa")]
    [InlineData("https://router.local")]
    [InlineData("https://192.168.1.1")]
    [InlineData("http://example.org")]
    [InlineData("https://localhost/")]
    [InlineData("https://127.0.0.1/")]
    [InlineData("file:///test")]
    [InlineData("https://user@example.org")]
    [InlineData("https://example.org:8080")]
    public void RejectsUnsafeAddresses(string url)
    {
        var tool = new OpenSiteTool(_ => throw new Xunit.Sdk.XunitException("OpenSite should not be constructed"));
        Assert.Throws<ArgumentException>(() => tool.PrepareAction(JsonSerializer.Serialize(new { url })));
    }

    [Fact]
    public async Task DefaultModeDoesNotSilentlySearchOrContactAI()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            using var session = new StudioSession(directory.FullName, catalog: new Catalog());
            Assert.Equal("CommandOnly", session.Mode);
            var unknown = await session.Ask("расскажи историю", _ => throw new Xunit.Sdk.XunitException("Confirmation must not be requested"), default);
            Assert.Contains("не распознана", unknown.Text);
            session.Commands.Add("открой сайт тест и блокнот", ["открой сайт тест", "запусти блокнот"]);
            var denied = await session.Ask("открой сайт тест и блокнот", _ => Task.FromResult(false), default);
            Assert.Contains("Denied", denied.Actions.Single());
        }
        finally { directory.Delete(true); }
    }
}
