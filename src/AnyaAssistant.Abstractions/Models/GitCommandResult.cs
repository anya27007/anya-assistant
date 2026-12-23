// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Abstractions.Models;

public sealed record GitCommandResult(int ExitCode, string StdOut, string StdErr)
{
    public bool Success => ExitCode == 0;
}
