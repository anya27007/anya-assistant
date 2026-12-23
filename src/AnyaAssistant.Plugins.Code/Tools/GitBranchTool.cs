// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Tools;

namespace AnyaAssistant.Plugins.Code.Tools;

public sealed class GitBranchTool(string workspaceRoot, IGitService git) : GitToolBase(workspaceRoot, git)
{
    public override string Name => ToolNames.GitBranch;
    public override string Description => "Lists branches or creates/switches a branch in the workspace repository.";
    public override RiskLevel RiskLevel => RiskLevel.Dangerous;
    public override string ParametersJsonSchema =>
        """{"type":"object","properties":{"action":{"type":"string","enum":["list","create","switch"],"default":"list"},"name":{"type":"string","minLength":1,"maxLength":128,"description":"Branch name for create/switch."}},"additionalProperties":false}""";

    public override async Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        using var document = ParseArguments(arguments);
        string action = GetString(document.RootElement, "action", "list");
        string name = GetString(document.RootElement, "name", string.Empty);
        return action switch
        {
            "list" => SerializeResult(await Git.BranchesAsync(cancellationToken)),
            "create" when !string.IsNullOrWhiteSpace(name) =>
                SerializeResult(await Git.CreateBranchAsync(name, cancellationToken)),
            "switch" when !string.IsNullOrWhiteSpace(name) =>
                SerializeResult(await Git.SwitchBranchAsync(name, cancellationToken)),
            "create" or "switch" => throw new ArgumentException("Для create/switch требуется имя ветки."),
            _ => throw new ArgumentException("action должен быть list, create или switch.")
        };
    }
}
