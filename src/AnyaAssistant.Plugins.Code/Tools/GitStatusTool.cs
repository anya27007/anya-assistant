// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Tools;

namespace AnyaAssistant.Plugins.Code.Tools;

public sealed class GitStatusTool(string workspaceRoot, IGitService git) : GitToolBase(workspaceRoot, git)
{
    public override string Name => ToolNames.GitStatus;
    public override string Description => "Shows the current Git branch and short working tree status in the workspace repository.";
    public override RiskLevel RiskLevel => RiskLevel.Safe;
    public override string ParametersJsonSchema => """{"type":"object","properties":{},"additionalProperties":false}""";

    public override async Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        using var document = ParseArguments(arguments);
        return SerializeResult(await Git.StatusAsync(cancellationToken));
    }
}
