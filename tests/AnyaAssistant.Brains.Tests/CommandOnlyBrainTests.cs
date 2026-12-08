using System.Text.Json;
using AnyaAssistant.Abstractions.Models;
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
        Assert.AreEqual("OpenApplication", response.ToolCalls[0].ToolName);

        using var arguments = JsonDocument.Parse(response.ToolCalls[0].Arguments);
        Assert.AreEqual(
            "Discord",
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
            "Calculator",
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
}
