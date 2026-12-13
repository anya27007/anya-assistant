using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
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
        Assert.AreEqual(RiskLevel.Safe, tool.RiskLevel);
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
    public async Task OpenApp_LaunchesApplicationFoundInCatalog()
    {
        var launcher = new FakeApplicationLauncher();
        var path = CreateFakeExecutable();

        try
        {
            var tool = new OpenAppTool(new FakeCatalog(new InstalledApplication("Editor", path, "Test")), launcher);

            var result = await tool.ExecuteAsync("""{"application":"EDITOR"}""");

            Assert.AreEqual(path, launcher.LaunchedPath);
            using var json = JsonDocument.Parse(result);
            Assert.IsTrue(json.RootElement.GetProperty("opened").GetBoolean());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public async Task OpenApp_RejectsUnknownApplication()
    {
        var launcher = new FakeApplicationLauncher();
        var tool = new OpenAppTool(new FakeCatalog(), launcher);

        try
        {
            await tool.ExecuteAsync("""{"application":"not-allowed"}""");
            Assert.Fail("Expected an ArgumentException.");
        }
        catch (ArgumentException) { }

        Assert.IsNull(launcher.LaunchedPath);
    }

    [TestMethod]
    public async Task OpenApp_RejectsAmbiguousName()
    {
        var launcher = new FakeApplicationLauncher();
        var tool = new OpenAppTool(
            new FakeCatalog(
                new InstalledApplication("Visual Studio 2022", Path.GetFullPath("a.exe"), "Test"),
                new InstalledApplication("Visual Studio Code", Path.GetFullPath("b.exe"), "Test")),
            launcher);

        try
        {
            await tool.ExecuteAsync("""{"application":"visual studio"}""");
            Assert.Fail("Expected an ArgumentException.");
        }
        catch (ArgumentException exception)
        {
            Assert.IsTrue(exception.Message.Contains("Visual Studio Code", StringComparison.Ordinal));
        }

        Assert.IsNull(launcher.LaunchedPath);
    }

    [TestMethod]
    public async Task OpenApp_RejectsNonExecutableTarget()
    {
        var launcher = new FakeApplicationLauncher();
        var tool = new OpenAppTool(
            new FakeCatalog(new InstalledApplication("Script", Path.GetFullPath("run.bat"), "Test")),
            launcher);

        try
        {
            await tool.ExecuteAsync("""{"application":"script"}""");
            Assert.Fail("Expected an ArgumentException.");
        }
        catch (ArgumentException) { }

        Assert.IsNull(launcher.LaunchedPath);
    }

    [TestMethod]
    public async Task OpenApp_RejectsExtraArguments()
    {
        var launcher = new FakeApplicationLauncher();
        var expectedPath = CreateFakeExecutable();

        try
        {
            var tool = new OpenAppTool(
                new FakeCatalog(new InstalledApplication("Editor", expectedPath, "Test")),
                launcher);

            // Схема не принимает параметров, кроме application; путь из аргументов не используется.
            await tool.ExecuteAsync("""{"application":"editor","path":"C:\\evil.exe"}""");

            Assert.AreEqual(expectedPath, launcher.LaunchedPath);
        }
        finally
        {
            File.Delete(expectedPath);
        }
    }

    [TestMethod]
    public void OpenApp_HasCanonicalNameAndRequiresConfirmation()
    {
        var tool = new OpenAppTool(new FakeCatalog());

        Assert.AreEqual("system.open_app", tool.Name);
        Assert.AreEqual(RiskLevel.Dangerous, tool.RiskLevel);
    }

    [TestMethod]
    public void OpenApp_DescribeAction_ShowsNameAndPath_WithoutLaunching()
    {
        var launcher = new FakeApplicationLauncher();
        var path = CreateFakeExecutable();

        try
        {
            var tool = new OpenAppTool(new FakeCatalog(new InstalledApplication("Editor", path, "Test")), launcher);

            var text = tool.DescribeAction("""{"application":"editor"}""");

            Assert.IsTrue(text.Contains("Editor", StringComparison.Ordinal));
            Assert.IsTrue(text.Contains(path, StringComparison.Ordinal));
            Assert.IsNull(launcher.LaunchedPath);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public async Task OpenApp_PreparedConfirmationRejectsChangedExecutable()
    {
        var launcher = new FakeApplicationLauncher();
        var path = CreateFakeExecutable();

        try
        {
            var tool = new OpenAppTool(
                new FakeCatalog(new InstalledApplication("Editor", path, "Test")),
                launcher);
            var prepared = tool.PrepareAction("""{"application":"editor"}""");

            File.WriteAllText(path, "changed executable contents with a different size");

            try
            {
                await prepared.ExecuteAsync(CancellationToken.None);
                Assert.Fail("Expected an InvalidOperationException.");
            }
            catch (InvalidOperationException)
            {
                // Ожидаемо: подготовленное подтверждение не должно запускать изменённый файл.
            }

            Assert.IsNull(launcher.LaunchedPath);
        }
        finally
        {
            File.Delete(path);
        }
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

    private static string CreateFakeExecutable()
    {
        var path = Path.Combine(Path.GetTempPath(), $"anya-test-{Guid.NewGuid():N}.exe");
        File.WriteAllText(path, "test executable placeholder");
        return path;
    }

    private sealed class FakeCatalog(params InstalledApplication[] applications) : IApplicationCatalog
    {
        public IReadOnlyList<InstalledApplication> Find(string query, int maxResults = 5) =>
            applications
                .Where(app => app.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                .Take(maxResults)
                .ToArray();
    }

    private sealed class FakeApplicationLauncher : IApplicationLauncher
    {
        public string? LaunchedPath { get; private set; }
        public void Launch(string executablePath) => LaunchedPath = executablePath;
    }
}
