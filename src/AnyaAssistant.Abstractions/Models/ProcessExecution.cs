// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Abstractions.Models;

public sealed record ProcessRunRequest
{
    public required string FileName { get; init; }

    public IReadOnlyList<string> Arguments { get; init; } = [];

    public required string WorkingDirectory { get; init; }

    public IReadOnlyDictionary<string, string>? Environment { get; init; }

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

    public int MaxOutputChars { get; init; } = 200_000;
}

public sealed record ProcessRunResult(
    int ExitCode,
    string StdOut,
    string StdErr,
    bool TimedOut,
    bool Truncated);
