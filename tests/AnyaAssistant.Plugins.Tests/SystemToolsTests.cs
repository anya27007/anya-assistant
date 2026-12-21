using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Platform.Applications;
using AnyaAssistant.Plugins.System.Tools;
using Xunit;
using System.Text.Json;

namespace AnyaAssistant.Plugins.Tests;

public sealed class SystemToolsTests
{
    [Fact]
    public async Task GetSystemInfo_ReturnsBasicInformation()
    {
        var tool = new GetSystemInfoTool();
        var result = await tool.ExecuteAsync("{}");
        using var json = JsonDocument.Parse(result);
        Assert.True(json.RootElement.TryGetProperty("operatingSystem", out _));
        Assert.Equal(RiskLevel.Safe, tool.RiskLevel);
    }

    [Fact]
    public async Task GetDateTime_ReturnsLocalAndUtcValues()
    {
        var result = await new GetDateTimeTool().ExecuteAsync("{}");
        using var json = JsonDocument.Parse(result);
        Assert.True(json.RootElement.TryGetProperty("local", out _));
        Assert.True(json.RootElement.TryGetProperty("utc", out _));
    }

    [Fact]
    public async Task ListProcesses_RejectsOutOfRangeLimit()
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(
            () => new ListProcessesTool().ExecuteAsync("""{"maxResults":101}"""));
    }

    [Fact]
    public async Task OpenApp_LaunchesApplicationFoundInCatalog()
    {
        var launcher = new FakeApplicationLauncher();
        var path = CreateFakeExecutable();

        try
        {
            var tool = new OpenAppTool(new FakeCatalog(new InstalledApplication("Editor", path, "Test")), launcher);

            var result = await tool.ExecuteAsync("""{"application":"EDITOR"}""");

            Assert.Equal(path, launcher.LaunchedPath);
            using var json = JsonDocument.Parse(result);
            Assert.True(json.RootElement.GetProperty("opened").GetBoolean());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task OpenApp_AcceptsFullPathOutsideCatalog()
    {
        var launcher = new FakeApplicationLauncher();
        var path = CreateFakeExecutable();
        try
        {
            var tool = new OpenAppTool(new FakeCatalog(), launcher);
            await tool.ExecuteAsync(JsonSerializer.Serialize(new { application = path }));
            Assert.Equal(path, launcher.LaunchedPath);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task OpenApp_RejectsUnknownApplication()
    {
        var launcher = new FakeApplicationLauncher();
        var tool = new OpenAppTool(new FakeCatalog(), launcher);

        await Assert.ThrowsAnyAsync<ArgumentException>(
            () => tool.ExecuteAsync("""{"application":"not-allowed"}"""));

        Assert.Null(launcher.LaunchedPath);
    }

    [Fact]
    public async Task OpenApp_RejectsAmbiguousName()
    {
        var launcher = new FakeApplicationLauncher();
        var tool = new OpenAppTool(
            new FakeCatalog(
                new InstalledApplication("Visual Studio 2022", Path.GetFullPath("a.exe"), "Test"),
                new InstalledApplication("Visual Studio Code", Path.GetFullPath("b.exe"), "Test")),
            launcher);

        var exception = await Assert.ThrowsAnyAsync<ArgumentException>(
            () => tool.ExecuteAsync("""{"application":"visual studio"}"""));
        Assert.True(exception.Message.Contains("Visual Studio Code", StringComparison.Ordinal));

        Assert.Null(launcher.LaunchedPath);
    }

    [Fact]
    public async Task OpenApp_ExactAliasMatchWinsOverContainsMatches()
    {
        var launcher = new FakeApplicationLauncher();
        var exactPath = CreateFakeExecutable();
        var otherPath = CreateFakeExecutable();

        try
        {
            var catalog = new ApplicationCatalog(
            [
                new StaticApplicationSource(new Dictionary<string, string>
                {
                    ["Calculator"] = exactPath,
                    ["Calculator Plus"] = otherPath
                })
            ]);
            var tool = new OpenAppTool(catalog, launcher);

            var result = await tool.ExecuteAsync("""{"application":"калькулятор"}""");

            Assert.Equal(exactPath, launcher.LaunchedPath);
            using var json = JsonDocument.Parse(result);
            Assert.True(json.RootElement.GetProperty("opened").GetBoolean());
        }
        finally
        {
            File.Delete(exactPath);
            File.Delete(otherPath);
        }
    }

    [Fact]
    public async Task OpenApp_AmbiguousContainsMatches_StillThrows()
    {
        var launcher = new FakeApplicationLauncher();
        var firstPath = CreateFakeExecutable();
        var secondPath = CreateFakeExecutable();

        try
        {
            var catalog = new ApplicationCatalog(
            [
                new StaticApplicationSource(new Dictionary<string, string>
                {
                    ["Visual Studio 2022"] = firstPath,
                    ["Visual Studio Code"] = secondPath
                })
            ]);
            var tool = new OpenAppTool(catalog, launcher);

            var exception = await Assert.ThrowsAnyAsync<ArgumentException>(
                () => tool.ExecuteAsync("""{"application":"visual studio"}"""));
            Assert.True(exception.Message.Contains("Visual Studio Code", StringComparison.Ordinal));
            Assert.True(exception.Message.Contains("Visual Studio 2022", StringComparison.Ordinal));

            Assert.Null(launcher.LaunchedPath);
        }
        finally
        {
            File.Delete(firstPath);
            File.Delete(secondPath);
        }
    }

    [Fact]
    public async Task OpenApp_LaunchesStoreApplicationByAumid()
    {
        const string aumid = "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App";
        var target = "shell:AppsFolder\\" + aumid;
        var launcher = new FakeApplicationLauncher();
        var tool = new OpenAppTool(
            new FakeCatalog(new InstalledApplication("Calculator", target, "MicrosoftStore")),
            launcher);

        var text = tool.DescribeAction("""{"application":"calculator"}""");

        Assert.True(text.Contains(aumid, StringComparison.Ordinal));
        Assert.Null(launcher.LaunchedPath);

        var result = await tool.ExecuteAsync("""{"application":"calculator"}""");

        Assert.Equal(target, launcher.LaunchedPath);
        using var json = JsonDocument.Parse(result);
        Assert.True(json.RootElement.GetProperty("opened").GetBoolean());
    }

    [Fact]
    public async Task OpenApp_RejectsMalformedStoreTarget()
    {
        var launcher = new FakeApplicationLauncher();
        var tool = new OpenAppTool(
            new FakeCatalog(new InstalledApplication("Bad", "shell:AppsFolder\\..\\evil", "Test")),
            launcher);

        await Assert.ThrowsAnyAsync<ArgumentException>(
            () => tool.ExecuteAsync("""{"application":"bad"}"""));

        Assert.Null(launcher.LaunchedPath);
    }

    [Fact]
    public void ApplicationLaunchTargets_BuildsAndValidatesAumidTargets()
    {
        const string aumid = "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App";
        const string target = "shell:AppsFolder\\" + aumid;

        Assert.Equal(target, ApplicationLaunchTargets.CreateAppsFolderTarget(aumid));
        Assert.Equal(aumid, ApplicationLaunchTargets.GetAumid(target));
        Assert.True(ApplicationLaunchTargets.IsAppsFolderTarget(target));
        Assert.False(ApplicationLaunchTargets.IsAppsFolderTarget(@"C:\Windows\notepad.exe"));
        Assert.False(ApplicationLaunchTargets.IsAppsFolderTarget("shell:AppsFolder\\"));
        Assert.Null(ApplicationLaunchTargets.CreateAppsFolderTarget(@"..\\evil"));
        Assert.Null(ApplicationLaunchTargets.GetAumid(@"shell:AppsFolder\C:\evil.exe"));
    }

    [Fact]
    public async Task OpenApp_RejectsNonExecutableTarget()
    {
        var launcher = new FakeApplicationLauncher();
        var tool = new OpenAppTool(
            new FakeCatalog(new InstalledApplication("Script", Path.GetFullPath("run.bat"), "Test")),
            launcher);

        await Assert.ThrowsAnyAsync<ArgumentException>(
            () => tool.ExecuteAsync("""{"application":"script"}"""));

        Assert.Null(launcher.LaunchedPath);
    }

    [Fact]
    public async Task OpenApp_RejectsExtraArguments()
    {
        var launcher = new FakeApplicationLauncher();
        var expectedPath = CreateFakeExecutable();

        try
        {
            var tool = new OpenAppTool(
                new FakeCatalog(new InstalledApplication("Editor", expectedPath, "Test")),
                launcher);

            await Assert.ThrowsAsync<ArgumentException>(() =>
                tool.ExecuteAsync("""{"application":"editor","path":"C:\\evil.exe"}"""));
            Assert.Null(launcher.LaunchedPath);
        }
        finally
        {
            File.Delete(expectedPath);
        }
    }

    [Fact]
    public void OpenApp_HasCanonicalNameAndRequiresConfirmation()
    {
        var tool = new OpenAppTool(new FakeCatalog());

        Assert.Equal("system.open_app", tool.Name);
        Assert.Equal(RiskLevel.Dangerous, tool.RiskLevel);
    }

    [Fact]
    public void OpenApp_DescribeAction_ShowsNameAndPath_WithoutLaunching()
    {
        var launcher = new FakeApplicationLauncher();
        var path = CreateFakeExecutable();

        try
        {
            var tool = new OpenAppTool(new FakeCatalog(new InstalledApplication("Editor", path, "Test")), launcher);

            var text = tool.DescribeAction("""{"application":"editor"}""");

            Assert.True(text.Contains("Editor", StringComparison.Ordinal));
            Assert.True(text.Contains(path, StringComparison.Ordinal));
            Assert.Null(launcher.LaunchedPath);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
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

            await Assert.ThrowsAnyAsync<InvalidOperationException>(
                () => prepared.ExecuteAsync(CancellationToken.None));

            Assert.Null(launcher.LaunchedPath);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task GetEnvironment_RejectsArbitraryVariableNames()
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(
            () => new GetEnvironmentTool().ExecuteAsync("""{"name":"PATH"}"""));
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
