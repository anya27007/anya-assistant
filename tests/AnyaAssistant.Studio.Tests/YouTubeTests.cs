using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Abstractions.Tools;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Brains.CommandOnly;
using AnyaAssistant.Plugins.System.Tools;
using AnyaAssistant.Studio;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnyaAssistant.Studio.Tests;

[TestClass]
public sealed class YouTubeTests
{
    [TestMethod]
    [DataRow("Открой Ютуб")]
    [DataRow("а не открой мне ютуб")]
    [DataRow("Аня, включи ютьюб!")]
    [DataRow("открой ю туб")]
    [DataRow("запусти YouTube")]
    [DataRow("открой сайт youtube.com")]
    public async Task StudioAsksForSiteConfirmationWithoutOllama(string input)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var studio = new StudioSession(folder.FullName);
            var prompts = new List<string>();
            var reply = await studio.Ask(input, prompt =>
            {
                prompts.Add(prompt);
                return Task.FromResult(false);
            }, default);
            Assert.Contains("https://www.youtube.com/", prompts.Single());
            Assert.Contains("system.open_youtube", reply.Actions.Single());
            Assert.Contains("отменена", reply.Text);
        }
        finally { folder.Delete(true); }
    }

    [TestMethod]
    public async Task OnlyApprovedHomePageCanLaunch()
    {
        var urls = new List<string>();
        var tool = new OpenYouTubeTool(urls.Add);
        var tools = new ToolRegistry();
        tools.Register(tool);
        var agent = new AgentService(new CommandOnlyBrain(), tools, new PermissionService(new RiskClassifier()));
        var result = await agent.ProcessAsync("открой ютуб", (_, _) =>
        {
            Assert.IsEmpty(urls);
            return ValueTask.FromResult(new AgentConfirmation(true));
        });
        Assert.AreEqual("https://www.youtube.com/", urls.Single());
        Assert.Contains("YouTube", result.BrainText);
        await Assert.ThrowsAsync<ArgumentException>(() => tool.ExecuteAsync("""{"url":"https://example.org"}"""));
        Assert.HasCount(1, urls);
    }

    [TestMethod]
    public async Task CompoundRequestContinuesWithOrdinaryApplication()
    {
        var reply = await new CommandOnlyBrain().ProcessAsync(new BrainRequest
        {
            Message = "открой ютуб и блокнот",
            ToolResults = [new ToolResultInfo { ToolName = ToolNames.OpenYouTube, Status = "Executed" }]
        });
        Assert.AreEqual(ToolNames.OpenApp, reply.ToolCalls.Single().ToolName);
    }
}
