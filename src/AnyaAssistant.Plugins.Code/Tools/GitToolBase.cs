// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Plugins.Code.Tools;

public abstract class GitToolBase : CodeToolBase
{
    protected GitToolBase(string workspaceRoot, IGitService git) : base(workspaceRoot)
    {
        ArgumentNullException.ThrowIfNull(git);
        Git = git;
    }

    protected IGitService Git { get; }

    protected static string SerializeResult(GitCommandResult result) =>
        JsonSerializer.Serialize(new
        {
            success = result.Success,
            exitCode = result.ExitCode,
            stdout = result.StdOut,
            stderr = result.StdErr
        });
}
