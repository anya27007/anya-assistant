using System.Text.Json;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Abstractions.Tools;
using AnyaAssistant.Brains.CommandOnly;
using Xunit;

namespace AnyaAssistant.Brains.Tests;

public sealed class CommandOnlyBrainTests
{
    private readonly CommandOnlyBrain _brain = new(loadRegistry: () => new CommandRegistry(new Dictionary<string, string[]>
    {
        ["Открой Discord"] = ["open discord"],
        ["Запусти калькулятор"] = ["запусти калькулятор"],
        ["Открой Some Random App"] = ["open Some Random App"],
        ["Открой сайт https://example.org/Docs/AbC?q=XY"] = ["открой сайт https://example.org/Docs/AbC?q=XY"]
    }));

    [Theory]
    [InlineData("открой блокнот")]
    [InlineData("сколько времени")]
    [InlineData("открой сайт example.org")]
    public async Task UnregisteredKeywordsDoNotInvokeTools(string message)
    {
        var response = await _brain.ProcessAsync(new BrainRequest { Message = message });
        Assert.Empty(response.ToolCalls);
    }

    [Fact]
    public async Task OpenSitePreservesUrlCase()
    {
        const string url = "https://example.org/Docs/AbC?q=XY";
        var response = await _brain.ProcessAsync(new BrainRequest { Message = $"Открой сайт {url}" });
        var call = Assert.Single(response.ToolCalls);
        Assert.Equal(ToolNames.OpenSite, call.ToolName);
        using var args = JsonDocument.Parse(call.Arguments);
        Assert.Equal(url, args.RootElement.GetProperty("url").GetString());
    }

    [Fact]
    public async Task ProcessAsync_WhenDiscordIsRequested_ReturnsOpenApplicationToolCall()
    {
        var response = await _brain.ProcessAsync(new BrainRequest
        {
            Message = "Открой Discord"
        });

        Assert.Equal(1, response.ToolCalls.Count);
        Assert.Equal(ToolNames.OpenApp, response.ToolCalls[0].ToolName);
        Assert.Equal("system.open_app", response.ToolCalls[0].ToolName);

        using var arguments = JsonDocument.Parse(response.ToolCalls[0].Arguments);
        Assert.Equal(
            "discord",
            arguments.RootElement.GetProperty("application").GetString());
    }

    [Fact]
    public async Task ProcessAsync_WhenCalculatorIsRequested_ReturnsOpenApplicationToolCall()
    {
        var response = await _brain.ProcessAsync(new BrainRequest
        {
            Message = "Запусти калькулятор"
        });

        Assert.Equal(1, response.ToolCalls.Count);

        using var arguments = JsonDocument.Parse(response.ToolCalls[0].Arguments);
        Assert.Equal(
            "калькулятор",
            arguments.RootElement.GetProperty("application").GetString());
    }

    [Fact]
    public async Task HelpCanBeRegisteredAsAnOrdinaryPhrase()
    {
        var request = new BrainRequest { Message = "помощь" };
        Assert.Empty((await _brain.ProcessAsync(request)).ToolCalls);

        var registry = new CommandRegistry(new Dictionary<string, string[]> { ["помощь"] = ["время"] });
        var response = await new CommandOnlyBrain(loadRegistry: () => registry).ProcessAsync(request);
        Assert.Equal(ToolNames.GetDateTime, Assert.Single(response.ToolCalls).ToolName);
    }

    [Fact]
    public async Task RegisteredPhraseTakesPrecedenceAndRunsActionsInOrder()
    {
        var registry = new CommandRegistry(new Dictionary<string, string[]>
        {
            ["открой дискорд"] = ["open discord", "open INCY VPN"]
        });
        var brain = new CommandOnlyBrain(loadRegistry: () => registry);
        var request = new BrainRequest { Message = "  Открой   Дискорд! " };

        var first = Assert.Single((await brain.ProcessAsync(request)).ToolCalls);
        Assert.Equal(ToolNames.OpenApp, first.ToolName);
        using var firstArgs = JsonDocument.Parse(first.Arguments);
        Assert.Equal("discord", firstArgs.RootElement.GetProperty("application").GetString());

        var success = new ToolResultInfo { ToolName = ToolNames.OpenApp, Status = "Executed" };
        var second = Assert.Single((await brain.ProcessAsync(new BrainRequest
        {
            Message = request.Message,
            ToolResults = [success]
        })).ToolCalls);
        Assert.Equal(ToolNames.OpenApp, second.ToolName);
        using var secondArgs = JsonDocument.Parse(second.Arguments);
        Assert.Equal("incy vpn", secondArgs.RootElement.GetProperty("application").GetString());

        var done = await brain.ProcessAsync(new BrainRequest
        {
            Message = request.Message,
            ToolResults = [success, success]
        });
        Assert.Empty(done.ToolCalls);

        var denied = await brain.ProcessAsync(new BrainRequest
        {
            Message = request.Message,
            ToolResults = [new ToolResultInfo { ToolName = ToolNames.OpenApp, Status = "Denied" }]
        });
        Assert.Empty(denied.ToolCalls);
        Assert.Contains("отменена", denied.Text);
    }

    [Fact]
    public async Task RegisteredFindSiteCanReturnAnAddressWithoutOpeningIt()
    {
        using var args = JsonDocument.Parse("""{"query":"пример"}""");
        using var empty = JsonDocument.Parse("{}");
        var registry = new CommandRegistry(new Dictionary<string, CommandAction[]>
        {
            ["найди адрес и время"] =
            [
                new(ToolNames.FindSite, args.RootElement),
                new(ToolNames.GetDateTime, empty.RootElement)
            ]
        });
        var brain = new CommandOnlyBrain(loadRegistry: () => registry);
        var response = await brain.ProcessAsync(new BrainRequest
        {
            Message = "найди адрес и время",
            ToolResults = [new ToolResultInfo
            {
                ToolName = ToolNames.FindSite, Status = "Executed", Content = "https://example.org"
            }]
        });
        Assert.Equal(ToolNames.GetDateTime, Assert.Single(response.ToolCalls).ToolName);
    }

    [Fact]
    public async Task ProcessAsync_WhenCommandIsUnknown_DoesNotReturnToolCalls()
    {
        var response = await _brain.ProcessAsync(new BrainRequest
        {
            Message = "удали все файлы"
        });

        Assert.Equal(0, response.ToolCalls.Count);
        Assert.False(string.IsNullOrWhiteSpace(response.Text));
    }

    [Fact]
    public async Task ProcessAsync_WhenMessageIsEmpty_DoesNotReturnToolCalls()
    {
        var response = await _brain.ProcessAsync(new BrainRequest
        {
            Message = " "
        });

        Assert.Equal(0, response.ToolCalls.Count);
        Assert.False(string.IsNullOrWhiteSpace(response.Text));
    }

    [Fact]
    public async Task ProcessAsync_AcceptsAnyApplicationName_WithoutBuiltInCatalog()
    {
        var response = await _brain.ProcessAsync(new BrainRequest
        {
            Message = "Открой Some Random App"
        });

        Assert.Equal(1, response.ToolCalls.Count);

        using var arguments = JsonDocument.Parse(response.ToolCalls[0].Arguments);
        Assert.Equal(
            "some random app",
            arguments.RootElement.GetProperty("application").GetString());
    }

    [Fact]
    public async Task ProcessAsync_WhenToolResultIsPresent_ReturnsFinalTextWithoutToolCalls()
    {
        var response = await _brain.ProcessAsync(new BrainRequest
        {
            Message = "Открой Discord",
            ToolResults =
            [
                new ToolResultInfo { ToolName = ToolNames.OpenApp, Status = "Executed", Content = "{}" }
            ]
        });

        Assert.Equal(0, response.ToolCalls.Count);
        Assert.False(string.IsNullOrWhiteSpace(response.Text));
    }

    [Fact]
    public async Task ProcessAsync_WhenToolFailed_ReportsReason()
    {
        var response = await _brain.ProcessAsync(new BrainRequest
        {
            Message = "Открой Discord",
            ToolResults =
            [
                new ToolResultInfo { ToolName = ToolNames.OpenApp, Status = "Failed", Content = "not found" }
            ]
        });

        Assert.Equal(0, response.ToolCalls.Count);
        Assert.True(response.Text.Contains("not found", StringComparison.Ordinal));
    }
}
