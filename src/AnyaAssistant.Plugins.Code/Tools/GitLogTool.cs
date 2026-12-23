// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Tools;

namespace AnyaAssistant.Plugins.Code.Tools;

public sealed class GitLogTool(string workspaceRoot, IGitService git) : GitToolBase(workspaceRoot, git)
{
    public override string Name => ToolNames.GitLog;
    public override string Description => "Shows recent Git commits from the workspace repository.";
    public override RiskLevel RiskLevel => RiskLevel.Safe;
    public override string ParametersJsonSchema =>
        """{"type":"object","properties":{"count":{"type":"integer","minimum":1,"maximum":100,"default":20,"description":"Number of commits to return."}},"additionalProperties":false}""";

    public override async Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        using var document = ParseArguments(arguments);
        int count = GetInt32(document.RootElement, "count", 20);
        return SerializeResult(await Git.LogAsync(count, cancellationToken));
    }
}
