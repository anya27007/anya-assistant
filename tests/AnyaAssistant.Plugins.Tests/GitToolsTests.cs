// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Text.Json;
using AnyaAssistant.Platform.Process;
using AnyaAssistant.Plugins.Code.Git;
using AnyaAssistant.Plugins.Code.Tools;
using Xunit;

namespace AnyaAssistant.Plugins.Tests;

public sealed class GitToolsTests : IDisposable
{
    private readonly string _workspace;

    public GitToolsTests()
    {
        _workspace = Path.Combine(Path.GetTempPath(), "AnyaGitToolsTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_workspace);
        RunGit("init", "-q");
        RunGit("config", "user.email", "test@example.invalid");
        RunGit("config", "user.name", "Anya Tests");
        File.WriteAllText(Path.Combine(_workspace, "readme.txt"), "first\n");
        RunGit("add", "readme.txt");
        RunGit("commit", "-q", "-m", "initial");
    }

    public void Dispose()
    {
        if (!Directory.Exists(_workspace)) return;
        foreach (string file in Directory.EnumerateFiles(_workspace, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_workspace, recursive: true);
    }

    [Fact]
    public async Task ReadOnlyGitToolsReturnStatusLogAndDiff()
    {
        var git = new GitClient(_workspace, new ProcessRunner());
        File.AppendAllText(Path.Combine(_workspace, "readme.txt"), "second\n");

        var status = Parse(await new GitStatusTool(_workspace, git).ExecuteAsync("{}"));
        Assert.True(status.GetProperty("success").GetBoolean());
        Assert.Contains("readme.txt", status.GetProperty("stdout").GetString());

        var log = Parse(await new GitLogTool(_workspace, git).ExecuteAsync("""{"count":5}"""));
        Assert.True(log.GetProperty("success").GetBoolean());
        Assert.Contains("initial", log.GetProperty("stdout").GetString());

        var diff = Parse(await new GitDiffTool(_workspace, git).ExecuteAsync("""{"path":"readme.txt"}"""));
        Assert.True(diff.GetProperty("success").GetBoolean());
        Assert.Contains("+second", diff.GetProperty("stdout").GetString());
    }

    [Fact]
    public async Task BranchAndCommitToolsAreDangerousAndWorkInRepository()
    {
        var git = new GitClient(_workspace, new ProcessRunner());
        var branch = new GitBranchTool(_workspace, git);
        var commit = new GitCommitTool(_workspace, git);

        Assert.Equal(AnyaAssistant.Abstractions.Enums.RiskLevel.Dangerous, branch.RiskLevel);
        Assert.Equal(AnyaAssistant.Abstractions.Enums.RiskLevel.Dangerous, commit.RiskLevel);

        var created = Parse(await branch.ExecuteAsync("""{"action":"create","name":"feature/test"}"""));
        Assert.True(created.GetProperty("success").GetBoolean());

        File.AppendAllText(Path.Combine(_workspace, "readme.txt"), "third\n");
        RunGit("add", "readme.txt");
        var committed = Parse(await commit.ExecuteAsync("""{"message":"add third line"}"""));
        Assert.True(committed.GetProperty("success").GetBoolean());

        var log = Parse(await new GitLogTool(_workspace, git).ExecuteAsync("{}"));
        Assert.Contains("add third line", log.GetProperty("stdout").GetString());
    }

    [Fact]
    public async Task RejectsPathOutsideRepositoryAndInvalidBranchName()
    {
        var git = new GitClient(_workspace, new ProcessRunner());
        var invalid = Parse(await new GitBranchTool(_workspace, git).ExecuteAsync("""{"action":"create","name":"-bad"}"""));
        Assert.False(invalid.GetProperty("success").GetBoolean());

        var nested = Path.Combine(_workspace, "nested");
        Directory.CreateDirectory(nested);
        var nestedResult = await new GitClient(nested, new ProcessRunner()).StatusAsync();
        Assert.False(nestedResult.Success);
        Assert.Contains("корнем", nestedResult.StdErr);
    }

    private void RunGit(params string[] arguments)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = _workspace,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Git not found.");
        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, error);
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
