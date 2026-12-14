// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Tools;

namespace AnyaAssistant.Plugins.Code.Tools;

public sealed class GitCommitTool(string workspaceRoot, IGitService git) : GitToolBase(workspaceRoot, git)
{
    public override string Name => ToolNames.GitCommit;
    public override string Description => "Creates a Git commit from already staged changes in the workspace repository.";
    public override RiskLevel RiskLevel => RiskLevel.Dangerous;
    public override string ParametersJsonSchema =>
        """{"type":"object","properties":{"message":{"type":"string","minLength":1,"maxLength":2000,"description":"Commit message."}},"required":["message"],"additionalProperties":false}""";

    public override async Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        using var document = ParseArguments(arguments);
        string message = GetString(document.RootElement, "message");
        return SerializeResult(await Git.CommitAsync(message, cancellationToken));
    }
}
