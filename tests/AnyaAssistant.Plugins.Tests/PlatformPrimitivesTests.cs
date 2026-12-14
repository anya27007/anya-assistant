// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Platform.Files;
using AnyaAssistant.Platform.Process;
using AnyaAssistant.Platform.Terminal;
using AnyaAssistant.Plugins.Code.Tools;
using AnyaAssistant.Plugins.System.Tools;
using Xunit;

namespace AnyaAssistant.Plugins.Tests;

public sealed class PlatformPrimitivesTests : IDisposable
{
    private readonly string _workspace = Path.Combine(
        Path.GetTempPath(), "AnyaPlatformTests", Guid.NewGuid().ToString("N"));

    public PlatformPrimitivesTests()
    {
        Directory.CreateDirectory(_workspace);
    }

    public void Dispose()
    {
        if (!Directory.Exists(_workspace)) return;
        foreach (string file in Directory.EnumerateFiles(_workspace, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_workspace, recursive: true);
    }

    [Fact]
    public async Task ProcessRunnerCapturesOutputWithoutShell()
    {
        var runner = new ProcessRunner();
        bool windows = OperatingSystem.IsWindows();
        var request = new ProcessRunRequest
        {
            FileName = windows ? "cmd.exe" : "/bin/sh",
            Arguments = windows ? ["/d", "/s", "/c", "echo anya-runner"] : ["-c", "echo anya-runner"],
            WorkingDirectory = _workspace
        };

        var result = await runner.RunAsync(request);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("anya-runner", result.StdOut);
        Assert.False(result.TimedOut);
    }

    [Fact]
    public async Task ProcessRunnerStopsProcessOnTimeout()
    {
        var runner = new ProcessRunner();
        bool windows = OperatingSystem.IsWindows();
        var request = new ProcessRunRequest
        {
            FileName = windows ? "cmd.exe" : "/bin/sh",
            Arguments = windows
                ? ["/d", "/s", "/c", "ping -n 10 127.0.0.1 >nul"]
                : ["-c", "sleep 5"],
            WorkingDirectory = _workspace,
            Timeout = TimeSpan.FromMilliseconds(200)
        };

        var result = await runner.RunAsync(request);

        Assert.True(result.TimedOut);
    }

    [Fact]
    public async Task TerminalRunsCommandInWorkspace()
    {
        var terminal = new PlatformTerminal(new ProcessRunner());
        var result = await terminal.RunAsync("echo anya-terminal", _workspace, TimeSpan.FromSeconds(10));

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("anya-terminal", result.StdOut);
        Assert.False(string.IsNullOrWhiteSpace(terminal.ShellName));
    }

    [Fact]
    public void ConfirmationShowsEntireTerminalCommandAndRejectsHiddenControls()
    {
        var tool = new RunCommandTool(new PlatformTerminal(new ProcessRunner()), _workspace);
        string command = "echo " + new string('a', 700) + " конец";
        var prompt = tool.DescribeAction(JsonSerializer.Serialize(new { command }));
        Assert.EndsWith(command, prompt);
        Assert.Contains(_workspace, prompt);
        Assert.Throws<ArgumentException>(() => tool.DescribeAction("""{"command":"echo \u202etest"}"""));
    }

    [Fact]
    public async Task RunCommandToolRequiresConfirmationRiskAndReturnsJson()
    {
        var tool = new RunCommandTool(new PlatformTerminal(new ProcessRunner()), _workspace);
        Assert.Equal(RiskLevel.Dangerous, tool.RiskLevel);

        string json = await tool.ExecuteAsync("""{"command":"echo anya-tool","timeoutSeconds":10}""");
        using var document = JsonDocument.Parse(json);
        Assert.True(document.RootElement.GetProperty("success").GetBoolean());
        Assert.Contains("anya-tool", document.RootElement.GetProperty("stdout").GetString());
        Assert.Equal("system.run_command", tool.Name);
    }

    [Fact]
    public async Task DeleteFileToolMovesWorkspaceFileToTrashWithPrompt()
    {
        string path = Path.Combine(_workspace, "remove-me.txt");
        await File.WriteAllTextAsync(path, "bye");
        var tool = new DeleteFileTool(_workspace, new PlatformFileSystem());

        Assert.Equal(RiskLevel.Dangerous, tool.RiskLevel);
        Assert.Contains("remove-me.txt", tool.DescribeAction("""{"path":"remove-me.txt"}"""));
        await tool.ExecuteAsync("""{"path":"remove-me.txt"}""");

        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task DeleteFileToolRejectsOutsideWorkspaceAndWorkspaceRoot()
    {
        var tool = new DeleteFileTool(_workspace, new PlatformFileSystem());

        await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(
            () => tool.ExecuteAsync("""{"path":"../outside.txt"}"""));
        await Assert.ThrowsAnyAsync<ArgumentException>(
            () => tool.ExecuteAsync("""{"path":"."}"""));
    }
}
