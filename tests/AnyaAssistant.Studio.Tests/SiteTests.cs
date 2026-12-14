using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Abstractions.Tools;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Brains.CommandOnly;
using AnyaAssistant.Plugins.Web.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnyaAssistant.Studio.Tests;

[TestClass]
public sealed class SiteTests
{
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
        host == "bad.example.com" ? throw new ArgumentException() : Task.CompletedTask;

    [TestMethod]
    [DataRow("а не открой мне ютуб", "ютуб")]
    [DataRow("Аня, открой сайт новостей", "новостей")]
    [DataRow("открой сайт блокнот", "блокнот")]
    [DataRow("включи музыку пожалуйста", "музыку")]
    public async Task SearchThenOpenOnlyConfirmedFirstPublicResult(string text, string query)
    {
        var provider = new Search();
        var registry = new ToolRegistry();
        var opened = new List<string>();
        registry.Register(new FindSiteTool(provider, "Test") { CheckHost = CheckHost });
        registry.Register(new OpenSiteTool(opened.Add) { CheckHost = CheckHost });
        var agent = new AgentService(new CommandOnlyBrain(new Catalog()), registry, new PermissionService(new RiskClassifier()));
        var prompts = new List<string>();
        await agent.ProcessAsync(LiveChat.Normalize(text), (request, _) =>
        {
            prompts.Add(request.ConfirmationPrompt);
            Assert.IsEmpty(opened);
            return ValueTask.FromResult(new AgentConfirmation(true));
        });
        Assert.AreEqual(query, provider.Query);
        Assert.AreEqual(2, prompts.Count);
        Assert.Contains(query, prompts[0]);
        Assert.AreEqual("https://first.example.org/news", opened.Single());
        Assert.Contains(opened.Single(), prompts[1]);
    }

    [TestMethod]
    [DataRow("открой блокнот", ToolNames.OpenApp)]
    [DataRow("запусти программа", ToolNames.OpenApp)]
    [DataRow("запусти studio.net", ToolNames.OpenApp)]
    [DataRow("открой example.org", ToolNames.OpenSite)]
    [DataRow("открой сайт новый портал", ToolNames.FindSite)]
    public async Task RoutesAppsAndSites(string message, string tool)
    {
        var result = await new CommandOnlyBrain(new Catalog()).ProcessAsync(new BrainRequest { Message = message });
        Assert.AreEqual(tool, result.ToolCalls.Single().ToolName);
    }

    [TestMethod]
    [DataRow("http://example.org")]
    [DataRow("https://localhost/")]
    [DataRow("https://127.0.0.1/")]
    [DataRow("file:///test")]
    [DataRow("https://user@example.org")]
    [DataRow("https://example.org:8080")]
    public void RejectsUnsafeAddresses(string url)
    {
        var tool = new OpenSiteTool(_ => Assert.Fail());
        Assert.Throws<ArgumentException>(() => tool.PrepareAction(JsonSerializer.Serialize(new { url })));
    }

    [TestMethod]
    public async Task DefaultModeDoesNotSilentlySearchOrContactAI()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            using var session = new StudioSession(directory.FullName);
            Assert.AreEqual("CommandOnly", session.Mode);
            var unknown = await session.Ask("расскажи историю", _ => throw new AssertFailedException(), default);
            Assert.Contains("не распознана", unknown.Text);
            var denied = await session.Ask("открой сайт тест и блокнот", _ => Task.FromResult(false), default);
            Assert.Contains("Denied", denied.Actions.Single());
        }
        finally { directory.Delete(true); }
    }
}
