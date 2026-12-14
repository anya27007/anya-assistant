// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Tools;

namespace AnyaAssistant.Plugins.System.Tools;

public sealed class RunCommandTool(ITerminalService terminal, string workspaceRoot) : SystemToolBase, IConfirmationDescriber
{
    private readonly ITerminalService _terminal = terminal
        ?? throw new ArgumentNullException(nameof(terminal));
    private readonly string _workspaceRoot = string.IsNullOrWhiteSpace(workspaceRoot)
        ? throw new ArgumentException("Не указан корень workspace.", nameof(workspaceRoot))
        : Path.GetFullPath(workspaceRoot);

    public override string Name => ToolNames.RunCommand;
    public override string Description => "Runs a shell command in the workspace directory and returns exit code and output.";
    public override RiskLevel RiskLevel => RiskLevel.Dangerous;
    public override string ParametersJsonSchema =>
        """{"type":"object","properties":{"command":{"type":"string","minLength":1,"maxLength":4096,"description":"Shell command to run."},"timeoutSeconds":{"type":"integer","minimum":1,"maximum":60,"default":30,"description":"Timeout in seconds."}},"required":["command"],"additionalProperties":false}""";

    private (string Command, int Timeout) ParseCommand(string arguments)
    {
        using var document = ParseArguments(arguments);
        var root = document.RootElement;
        if (!root.TryGetProperty("command", out var commandValue) || commandValue.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(commandValue.GetString()))
            throw new ArgumentException("Не указана команда.");
        string command = commandValue.GetString()!;
        if (command.Length > 4096)
            throw new ArgumentException("Команда не должна превышать 4096 символов.");
        int timeoutSeconds = 30;
        if (root.TryGetProperty("timeoutSeconds", out var timeoutValue) &&
            (!timeoutValue.TryGetInt32(out timeoutSeconds) || timeoutSeconds is < 1 or > 60))
            throw new ArgumentException("timeoutSeconds должен быть от 1 до 60.");

        if (command.Any(c => (char.IsControl(c) && c is not ('\n' or '\t' or '\r')) ||
            char.GetUnicodeCategory(c) == global::System.Globalization.UnicodeCategory.Format) ||
            command.Replace("\r\n", "\n", StringComparison.Ordinal).Contains('\r'))
            throw new ArgumentException("Команда содержит скрытые управляющие символы.");
        return (command, timeoutSeconds);
    }

    public string DescribeAction(string arguments)
    {
        var (command, timeoutSeconds) = ParseCommand(arguments);
        return $"Запустить команду в {_terminal.ShellName} с правами текущего пользователя?\n" +
               $"Рабочая папка: {_workspaceRoot}\nТайм-аут: {timeoutSeconds} с\n\n{command}";
    }

    public override async Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        var (command, timeoutSeconds) = ParseCommand(arguments);
        var result = await _terminal.RunAsync(
            command, _workspaceRoot, TimeSpan.FromSeconds(timeoutSeconds), cancellationToken);
        return Serialize(new
        {
            shell = _terminal.ShellName,
            success = result.ExitCode == 0 && !result.TimedOut,
            exitCode = result.ExitCode,
            timedOut = result.TimedOut,
            truncated = result.Truncated,
            stdout = result.StdOut,
            stderr = result.StdErr
        });
    }
}
