using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Brains.CommandOnly;
using AnyaAssistant.Platform.Applications;
using AnyaAssistant.Plugins.System.Tools;

namespace AnyaAssistant.Cli.Tests;
public sealed class TextCommandTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();
    private readonly RecordingLauncher _launcher = new();
    private readonly AgentService _agent;

    public TextCommandTests()
    {
        var apps = new Dictionary<string, string>();
        foreach (var name in new[] { "ChatGPT", "Calculator", "Фото и видео" })
        {
            var path = Path.Combine(_directory.FullName, name + ".exe");
            File.WriteAllText(path, string.Empty);
            apps.Add(name, path);
        }

        var catalog = new ApplicationCatalog([new StaticApplicationSource(apps)]);
        var registry = new ToolRegistry();
        registry.Register(new OpenAppTool(catalog, _launcher));
        registry.Register(new GetDateTimeTool());
        var commands = new CommandRegistry(new Dictionary<string, string[]>
        {
            ["Открой мне чаджбд и ещё калькулятор, запусти «Фото и видео» и покажи время!"] =
                ["open чаджбд", "open калькулятор", "запусти «Фото и видео»", "время"],
            ["запусти чат гпт и калькулятор и покажи время"] = ["open чат гпт", "open калькулятор", "время"],
            ["открой неизвестное и калькулятор"] = ["open неизвестное", "open калькулятор"],
            ["Launch ChatGPT and Calculator"] = ["open ChatGPT", "open Calculator"]
        });
        _agent = new AgentService(new CommandOnlyBrain(loadRegistry: () => commands), registry, new PermissionService(new RiskClassifier()));
    }

    [Fact]
    public async Task EachLaunchRequiresItsOwnDecision()
    {
        var prompts = new List<string>();
        var result = await _agent.ProcessAsync(
            "Открой мне чаджбд и ещё калькулятор, запусти «Фото и видео» и покажи время!",
            (pending, _) =>
            {
                Assert.Equal (prompts.Count, _launcher.Paths.Count);
                prompts.Add(pending.ConfirmationPrompt);
                return ValueTask.FromResult(new AgentConfirmation(true));
            });

        Assert.False (result.IterationLimitReached);
        Assert.Equal (4, result.ToolCalls.Count);
        Assert.True (result.ToolCalls.All(call => call.Status == ToolCallStatus.Executed));
        Assert.Equal (3, prompts.Count);
        Assert.Contains("ChatGPT", prompts[0]);
        Assert.Contains("Calculator", prompts[1]);
        Assert.Contains("Фото и видео", prompts[2]);
        Assert.Equal (new[] { "ChatGPT.exe", "Calculator.exe", "Фото и видео.exe" },
            _launcher.Paths.Select(path => Path.GetFileName(path)).ToArray());
        Assert.Contains("Местное время", result.BrainText);
    }

    [Fact]
    public async Task DenialStopsRemainingCommands()
    {
        var result = await _agent.ProcessAsync("запусти чат гпт и калькулятор и покажи время",
            (_, _) => ValueTask.FromResult(new AgentConfirmation(_launcher.Paths.Count == 0)));

        Assert.Single (_launcher.Paths);
        Assert.Equal (2, result.ToolCalls.Count);
        Assert.Equal (ToolCallStatus.Denied, result.ToolCalls[1].Status);
    }

    [Fact]
    public async Task MissingApplicationStopsBeforeNextLaunch()
    {
        var result = await _agent.ProcessAsync("открой неизвестное и калькулятор");
        Assert.Equal (ToolCallStatus.Failed, result.ToolCalls.Single().Status);
        Assert.Empty (_launcher.Paths);
    }

    [Fact]
    public async Task WithoutHandlerOnlyFirstConfirmationIsRequested()
    {
        var result = await _agent.ProcessAsync("Launch ChatGPT and Calculator");
        Assert.Equal (ToolCallStatus.PendingConfirmation, result.ToolCalls.Single().Status);
        Assert.Empty (_launcher.Paths);
    }

    [Theory]
    [InlineData("открой мне чаджбд и ещё чё то")]
    [InlineData("открой чатгпт и")]
    [InlineData("открой чатгпт, и ещё")]
    [InlineData("открой чатгпт и еще че то")]
    [InlineData("открой чатгпт и запусти")]
    [InlineData("открой «Фото и видео")]
    [InlineData("открой a, b, c, d, e")]
    [InlineData("открой чатгпт и покажи время и калькулятор")]
    public async Task IncompleteOrExcessiveCommandsRequestClarification(string message)
    {
        var response = await new CommandOnlyBrain().ProcessAsync(new BrainRequest { Message = message });
        Assert.Empty (response.ToolCalls);
        Assert.Contains("Уточни", response.Text);
    }

    public void Dispose() => _directory.Delete(recursive: true);

    private sealed class RecordingLauncher : IApplicationLauncher
    {
        public List<string> Paths { get; } = [];
        public void Launch(string executablePath) => Paths.Add(executablePath);
    }
}
