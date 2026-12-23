// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Plugins.Code.Git;

/// <summary>Работа с Git CLI в корне workspace через безопасный запуск процессов без shell.</summary>
public sealed class GitClient : IGitService
{
    private readonly IProcessRunner _processRunner;
    private readonly string _workspaceRoot;

    public GitClient(string workspaceRoot, IProcessRunner processRunner)
    {
        if (string.IsNullOrWhiteSpace(workspaceRoot))
            throw new ArgumentException("Не указан корень workspace.", nameof(workspaceRoot));
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _workspaceRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(workspaceRoot));
        if (!Directory.Exists(_workspaceRoot))
            throw new DirectoryNotFoundException("Каталог workspace не существует.");
    }

    public Task<GitCommandResult> StatusAsync(CancellationToken cancellationToken = default) =>
        RunInRepositoryAsync(["status", "--short", "--branch"], cancellationToken);

    public Task<GitCommandResult> LogAsync(int count, CancellationToken cancellationToken = default)
    {
        if (count is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(count), "Количество записей log должно быть от 1 до 100.");
        return RunInRepositoryAsync(
        [
            "log",
            "-n", count.ToString(CultureInfo.InvariantCulture),
            "--no-color",
            "--date=short",
            "--pretty=format:%h%x09%an%x09%ad%x09%s"
        ], cancellationToken);
    }

    public Task<GitCommandResult> DiffAsync(bool staged, string? path, CancellationToken cancellationToken = default)
    {
        List<string> arguments = ["diff", "--no-color", "--no-ext-diff"];
        if (staged) arguments.Add("--staged");
        if (!string.IsNullOrWhiteSpace(path))
        {
            if (Path.IsPathRooted(path))
                throw new ArgumentException("Путь для diff должен быть относительным.", nameof(path));
            string normalized = path.Replace('\\', '/');
            if (normalized.Split('/', StringSplitOptions.RemoveEmptyEntries).Contains("..", StringComparer.Ordinal))
                throw new ArgumentException("Путь для diff не должен выходить за пределы workspace.", nameof(path));
            arguments.Add("--");
            arguments.Add(normalized);
        }
        return RunInRepositoryAsync(arguments, cancellationToken);
    }

    public Task<GitCommandResult> BranchesAsync(CancellationToken cancellationToken = default) =>
        RunInRepositoryAsync(["branch", "--list", "--no-color", "--format=%(refname:short)%09%(HEAD)"], cancellationToken);

    public async Task<GitCommandResult> CreateBranchAsync(string name, CancellationToken cancellationToken = default)
    {
        var check = await ValidateBranchAsync(name, cancellationToken);
        if (!check.Success) return check;
        return await RunInRepositoryAsync(["switch", "-c", name], cancellationToken);
    }

    public async Task<GitCommandResult> SwitchBranchAsync(string name, CancellationToken cancellationToken = default)
    {
        var check = await ValidateBranchAsync(name, cancellationToken);
        if (!check.Success) return check;
        return await RunInRepositoryAsync(["switch", name], cancellationToken);
    }

    public Task<GitCommandResult> CommitAsync(string message, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(message))
            throw new ArgumentException("Сообщение коммита не может быть пустым.", nameof(message));
        if (message.Length > 2000)
            throw new ArgumentException("Сообщение коммита не должно превышать 2000 символов.", nameof(message));
        if (message.Contains('\0'))
            throw new ArgumentException("Недопустимый символ в сообщении коммита.", nameof(message));
        return RunInRepositoryAsync(["commit", "-m", message], cancellationToken);
    }

    private async Task<GitCommandResult> ValidateBranchAsync(string name, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || name[0] == '-' || name.Any(char.IsControl))
            return new GitCommandResult(128, string.Empty, "Недопустимое имя ветки.");
        var repository = await CheckRepositoryAsync(cancellationToken);
        if (repository is not null) return repository;
        return await RunRawAsync(["check-ref-format", "--branch", name], cancellationToken);
    }

    private async Task<GitCommandResult> RunInRepositoryAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var repository = await CheckRepositoryAsync(cancellationToken);
        return repository ?? await RunRawAsync(arguments, cancellationToken);
    }

    private async Task<GitCommandResult?> CheckRepositoryAsync(CancellationToken cancellationToken)
    {
        var top = await RunRawAsync(["rev-parse", "--show-toplevel"], cancellationToken);
        if (!top.Success)
            return new GitCommandResult(
                top.ExitCode,
                top.StdOut,
                top.StdErr.Length == 0 ? "Workspace не является Git-репозиторием." : top.StdErr);

        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(top.StdOut.Trim()));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!root.Equals(_workspaceRoot, comparison))
            return new GitCommandResult(128, string.Empty, "Workspace должен совпадать с корнем Git-репозитория.");
        return null;
    }

    private async Task<GitCommandResult> RunRawAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        List<string> commandArguments =
        [
            "-c", "core.quotepath=false",
            "-c", "color.ui=false"
        ];
        commandArguments.AddRange(arguments);
        ProcessRunResult result = await _processRunner.RunAsync(new ProcessRunRequest
        {
            FileName = "git",
            Arguments = commandArguments,
            WorkingDirectory = _workspaceRoot,
            Environment = new Dictionary<string, string>
            {
                ["GIT_TERMINAL_PROMPT"] = "0",
                ["GIT_PAGER"] = "cat",
                ["GIT_OPTIONAL_LOCKS"] = "0"
            }
        }, cancellationToken);
        string stdout = result.Truncated ? result.StdOut + "\n[вывод обрезан]" : result.StdOut;
        string stderr = result.TimedOut && result.StdErr.Length == 0
            ? "Команда Git превысила таймаут."
            : result.StdErr;
        return new GitCommandResult(result.ExitCode, stdout, stderr);
    }
}
