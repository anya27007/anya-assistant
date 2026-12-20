using System.Text.Json;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Abstractions.Tools;
using AnyaAssistant.Brains.CommandOnly;
using Xunit;

namespace AnyaAssistant.Brains.Tests;

public sealed class CommandOnlyBrainTests
{
    private readonly CommandOnlyBrain _brain = new();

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
    public async Task ProcessAsync_WhenHelpIsRequested_ReturnsHelpText()
    {
        var response = await _brain.ProcessAsync(new BrainRequest
        {
            Message = "помощь"
        });

        Assert.True(response.Text.Contains("доступны команды", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(0, response.ToolCalls.Count);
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
