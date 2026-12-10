using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Plugins.System.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text.Json;

namespace AnyaAssistant.Plugins.Tests;

[TestClass]
public sealed class SystemToolsTests
{
    [TestMethod]
    public async Task GetSystemInfo_ReturnsBasicInformation()
    {
        var tool = new GetSystemInfoTool();
        var result = await tool.ExecuteAsync("{}");
        using var json = JsonDocument.Parse(result);
        Assert.IsTrue(json.RootElement.TryGetProperty("operatingSystem", out _));
        Assert.AreEqual(RiskLevel.Low, tool.RiskLevel);
    }

    [TestMethod]
    public async Task GetDateTime_ReturnsLocalAndUtcValues()
    {
        var result = await new GetDateTimeTool().ExecuteAsync("{}");
        using var json = JsonDocument.Parse(result);
        Assert.IsTrue(json.RootElement.TryGetProperty("local", out _));
        Assert.IsTrue(json.RootElement.TryGetProperty("utc", out _));
    }

    [TestMethod]
    public async Task ListProcesses_RejectsOutOfRangeLimit()
    {
        try
        {
            await new ListProcessesTool().ExecuteAsync("""{"maxResults":101}""");
            Assert.Fail("Expected an ArgumentException.");
        }
        catch (ArgumentException) { }
    }

    [TestMethod]
    public async Task OpenApp_UsesOnlyConfiguredApplicationAlias()
    {
        var launcher = new FakeApplicationLauncher();
        var path = Path.GetFullPath("editor.exe");
        var tool = new OpenAppTool(new Dictionary<string, string> { ["editor"] = path }, launcher);
        var result = await tool.ExecuteAsync("""{"application":"EDITOR"}""");
        Assert.AreEqual(path, launcher.LaunchedPath);
        using var json = JsonDocument.Parse(result);
        Assert.IsTrue(json.RootElement.GetProperty("opened").GetBoolean());
    }

    [TestMethod]
    public async Task OpenApp_RejectsUnknownAlias()
    {
        var launcher = new FakeApplicationLauncher();
        var tool = new OpenAppTool(new Dictionary<string, string> { ["editor"] = Path.GetFullPath("editor.exe") }, launcher);
        try
        {
            await tool.ExecuteAsync("""{"application":"not-allowed"}""");
            Assert.Fail("Expected an ArgumentException.");
        }
        catch (ArgumentException) { }
        Assert.IsNull(launcher.LaunchedPath);
    }

    [TestMethod]
    public async Task GetEnvironment_RejectsArbitraryVariableNames()
    {
        try
        {
            await new GetEnvironmentTool().ExecuteAsync("""{"name":"PATH"}""");
            Assert.Fail("Expected an ArgumentException.");
        }
        catch (ArgumentException) { }
    }

    private sealed class FakeApplicationLauncher : IApplicationLauncher
    {
        public string? LaunchedPath { get; private set; }
        public void Launch(string executablePath) => LaunchedPath = executablePath;
    }
}
