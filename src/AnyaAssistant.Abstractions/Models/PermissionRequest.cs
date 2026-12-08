namespace AnyaAssistant.Abstractions.Models;

public sealed class PermissionRequest
{
    public required string ToolName { get; init; }

    public required Enums.RiskLevel RiskLevel { get; init; }
}
