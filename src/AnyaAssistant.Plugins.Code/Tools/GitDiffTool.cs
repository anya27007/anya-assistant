// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Tools;

namespace AnyaAssistant.Plugins.Code.Tools;

public sealed class GitDiffTool(string workspaceRoot, IGitService git) : GitToolBase(workspaceRoot, git)
{
    public override string Name => ToolNames.GitDiff;
    public override string Description => "Shows Git diff for the workspace or a specific workspace-relative file.";
    public override RiskLevel RiskLevel => RiskLevel.Safe;
    public override string ParametersJsonSchema =>
        """{"type":"object","properties":{"staged":{"type":"boolean","default":false,"description":"Show staged changes."},"path":{"type":"string","description":"Optional workspace-relative file path."}},"additionalProperties":false}""";

    public override async Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        using var document = ParseArguments(arguments);
        bool staged = GetBoolean(document.RootElement, "staged");
        string relative = GetString(document.RootElement, "path", string.Empty);
        if (!string.IsNullOrWhiteSpace(relative)) ResolvePath(relative);
        return SerializeResult(
            await Git.DiffAsync(staged, string.IsNullOrWhiteSpace(relative) ? null : relative, cancellationToken));
    }
}
