// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Abstractions.Interfaces;

public interface ITerminalService
{
    string ShellName { get; }

    Task<ProcessRunResult> RunAsync(
        string command,
        string workingDirectory,
        TimeSpan timeout,
        CancellationToken cancellationToken = default);
}
