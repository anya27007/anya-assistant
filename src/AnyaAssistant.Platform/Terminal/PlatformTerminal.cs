// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Platform.Terminal;

/// <summary>Выполняет shell-команду в каталоге проекта: cmd.exe в Windows, /bin/sh в Linux.</summary>
public sealed class PlatformTerminal(IProcessRunner processRunner) : ITerminalService
{
    private readonly IProcessRunner _processRunner = processRunner
        ?? throw new ArgumentNullException(nameof(processRunner));

    public string ShellName
    {
        get
        {
            if (OperatingSystem.IsWindows())
            {
                string? commandProcessor = Environment.GetEnvironmentVariable("ComSpec");
                return string.IsNullOrWhiteSpace(commandProcessor) ? "cmd.exe" : commandProcessor;
            }
            return File.Exists("/bin/sh") ? "/bin/sh" : "/bin/bash";
        }
    }

    public Task<ProcessRunResult> RunAsync(
        string command,
        string workingDirectory,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(command))
            throw new ArgumentException("Команда не может быть пустой.", nameof(command));
        if (command.Length > 4096)
            throw new ArgumentException("Команда не должна превышать 4096 символов.", nameof(command));
        if (string.IsNullOrWhiteSpace(workingDirectory) || !Directory.Exists(workingDirectory))
            throw new DirectoryNotFoundException("Рабочий каталог терминала не существует.");
        if (timeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(timeout), "Таймаут команды должен быть положительным.");

        string shell = ShellName;
        IReadOnlyList<string> arguments;
        if (OperatingSystem.IsWindows())
        {
            arguments = ["/d", "/s", "/c", command];
        }
        else if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            arguments = ["-c", command];
        }
        else
        {
            throw new PlatformNotSupportedException("Терминал поддерживается только в Windows и Linux.");
        }

        return _processRunner.RunAsync(new ProcessRunRequest
        {
            FileName = shell,
            Arguments = arguments,
            WorkingDirectory = workingDirectory,
            Environment = new Dictionary<string, string>
            {
                ["GIT_TERMINAL_PROMPT"] = "0"
            },
            Timeout = timeout
        }, cancellationToken);
    }
}
