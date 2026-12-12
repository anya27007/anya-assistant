using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Abstractions.Models;

public sealed class PermissionResult
{
    public required PermissionDecision Decision { get; init; }

    public required string Reason { get; init; }
}
