using System.Text.Json;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Abstractions.Tools;
using AnyaAssistant.Brains.CommandOnly;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnyaAssistant.Brains.Tests;

[TestClass]
public sealed class CommandOnlyBrainTests
{
    private readonly CommandOnlyBrain _brain = new();

    [TestMethod]
    public async Task ProcessAsync_WhenDiscordIsRequested_ReturnsOpenApplicationToolCall()
    {
        var response = await _brain.ProcessAsync(new BrainRequest
        {
            Message = "Открой Discord"
        });

        Assert.AreEqual(1, response.ToolCalls.Count);
        Assert.AreEqual(ToolNames.OpenApp, response.ToolCalls[0].ToolName);
        Assert.AreEqual("system.open_app", response.ToolCalls[0].ToolName);

        using var arguments = JsonDocument.Parse(response.ToolCalls[0].Arguments);
        Assert.AreEqual(
            "discord",
            arguments.RootElement.GetProperty("application").GetString());
    }

    [TestMethod]
    public async Task ProcessAsync_WhenCalculatorIsRequested_ReturnsOpenApplicationToolCall()
    {
        var response = await _brain.ProcessAsync(new BrainRequest
        {
            Message = "Запусти калькулятор"
        });

        Assert.AreEqual(1, response.ToolCalls.Count);

        using var arguments = JsonDocument.Parse(response.ToolCalls[0].Arguments);
        Assert.AreEqual(
            "калькулятор",
            arguments.RootElement.GetProperty("application").GetString());
    }

    [TestMethod]
    public async Task ProcessAsync_WhenHelpIsRequested_ReturnsHelpText()
    {
        var response = await _brain.ProcessAsync(new BrainRequest
        {
            Message = "помощь"
        });

        Assert.IsTrue(response.Text.Contains("доступны команды", StringComparison.OrdinalIgnoreCase));
        Assert.AreEqual(0, response.ToolCalls.Count);
    }

    [TestMethod]
    public async Task ProcessAsync_WhenCommandIsUnknown_DoesNotReturnToolCalls()
    {
        var response = await _brain.ProcessAsync(new BrainRequest
        {
            Message = "удали все файлы"
        });

        Assert.AreEqual(0, response.ToolCalls.Count);
        Assert.IsFalse(string.IsNullOrWhiteSpace(response.Text));
    }

    [TestMethod]
    public async Task ProcessAsync_WhenMessageIsEmpty_DoesNotReturnToolCalls()
    {
        var response = await _brain.ProcessAsync(new BrainRequest
        {
            Message = " "
        });

        Assert.AreEqual(0, response.ToolCalls.Count);
        Assert.IsFalse(string.IsNullOrWhiteSpace(response.Text));
    }

    [TestMethod]
    public async Task ProcessAsync_AcceptsAnyApplicationName_WithoutBuiltInCatalog()
    {
        var response = await _brain.ProcessAsync(new BrainRequest
        {
            Message = "Открой Some Random App"
        });

        Assert.AreEqual(1, response.ToolCalls.Count);

        using var arguments = JsonDocument.Parse(response.ToolCalls[0].Arguments);
        Assert.AreEqual(
            "some random app",
            arguments.RootElement.GetProperty("application").GetString());
    }

    [TestMethod]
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

        Assert.AreEqual(0, response.ToolCalls.Count);
        Assert.IsFalse(string.IsNullOrWhiteSpace(response.Text));
    }

    [TestMethod]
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

        Assert.AreEqual(0, response.ToolCalls.Count);
        Assert.IsTrue(response.Text.Contains("not found", StringComparison.Ordinal));
    }
}
